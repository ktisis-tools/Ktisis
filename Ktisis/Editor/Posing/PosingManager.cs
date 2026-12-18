using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;

using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;

using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using FFXIVClientStructs.Havok.Animation.Rig;

using Ktisis.Actions.Types;
using Ktisis.Common.Extensions;
using Ktisis.Common.Utility;
using Ktisis.Data.Files;
using Ktisis.Editor.Context.Types;
using Ktisis.Editor.Expressions.Types;
using Ktisis.Editor.Posing.Attachment;
using Ktisis.Editor.Posing.AutoSave;
using Ktisis.Editor.Posing.Data;
using Ktisis.Editor.Posing.Ik;
using Ktisis.Editor.Posing.Types;
using Ktisis.Interop.Hooking;
using Ktisis.Scene.Entities.Game;
using Ktisis.Scene.Entities.Skeleton;

namespace Ktisis.Editor.Posing;

public class PosingManager : IPosingManager {
	private readonly IEditorContext _context;
	private readonly HookScope _scope;
	private readonly IFramework _framework;

	public bool IsValid => this._context.IsValid;

	public PoseMemento? StashedPose { get; set; } = null;
	public DateTime? StashedAt { get; set; } = null;
	public string? StashedFrom { get; set; } = null;
	
	public IAttachManager Attachments { get; }
	public IExpressionManager Expressions { get; }

	private readonly PoseAutoSave AutoSave;

	public PosingManager(
		IEditorContext context,
		HookScope scope,
		IFramework framework,
		IAttachManager attach,
		IExpressionManager expressions,
		PoseAutoSave autoSave
	) {
		this._context = context;
		this._scope = scope;
		this._framework = framework;
		this.Attachments = attach;
		this.Expressions = expressions;
		this.AutoSave = autoSave;
	}
	
	// Initialization
	
	public bool IsSolvingIk { get; set; }
	public bool IsIkEnabled { get; set; }
	
	private PosingModule? PoseModule { get; set; }
	private IkModule? IkModule { get; set; }

	public void Initialize() {
		try {
			this.PoseModule = this._scope.Create<PosingModule>(this);
			this.PoseModule.Initialize();
			
			this.IkModule = this._scope.Create<IkModule>(this);
			this.IkModule.Initialize();
			
			this.Expressions.Initialize();
			
			this.AutoSave.Initialize(this._context.Config);
			
			this.Subscribe();
		} catch (Exception err) {
			Ktisis.Log.Error($"Failed to initialize posing manager:\n{err}");
		}
	}
	
	// Events

	private unsafe void Subscribe() {
		this.PoseModule!.OnSkeletonInit += this.OnSkeletonInit;
		this.PoseModule!.OnDisconnect += this.OnDisconnect;
		this._context.Characters.OnDisableDraw += this.OnDisableDraw;
		this._context.Plugin.Config.OnSaved += this.AutoSave.Configure;
	}

	private unsafe void OnSkeletonInit(IGameObject gameObject, Skeleton* skeleton, ushort partialId) {
		this.RestorePoseFor(gameObject.ObjectIndex, skeleton, partialId);
	}

	private void OnDisconnect() {
		if (!this._context.Config.AutoSave.Enabled || !this._context.Config.AutoSave.OnDisconnect) return;
		Ktisis.Log.Verbose("Disconnected, triggering pose save.");
		this.AutoSave.Save();
	}

	private unsafe void OnDisableDraw(IGameObject gameObject, DrawObject* drawObject) {
		Ktisis.Log.Verbose($"Preserving state for {gameObject.Name} ({gameObject.ObjectIndex})");
		
		var skeleton = gameObject.GetSkeleton();
		if (skeleton == null) return;

		this.Attachments.Invalidate(skeleton);
		this.PreservePoseFor(gameObject.ObjectIndex, skeleton);
	}
	
	// Module wrappers

	public bool IsEnabled => this.PoseModule?.IsEnabled ?? false;

	public void SetEnabled(bool enable) {
		if (enable && !this.IsValid) return;

		if (!enable) {
			if (this._context.Config.AutoSave is { Enabled: true, OnDisable: true }) {
				Ktisis.Log.Verbose("Posing disabled, triggering pose save.");
				try {
					this.AutoSave.Save();
				} catch (Exception err) {
					Ktisis.Log.Error(err.ToString());
				}
			}
			
			this.Expressions.ResetBlendStates();
		}

		this.PoseModule?.SetEnabled(enable);
	}

	public Task SyncFaceModelSpace(ActorEntity actor) {
		return this._framework.RunOnTick(async () => {
			if (actor.Pose is not { } pose) return;
			// set up memento state
			var converter = new EntityPoseConverter(pose);
			var initial = converter.Save();

			// await a face sync 2x to proc all changes
			await this._framework.RunOnTick(() => this.PoseModule?.SyncFaceModelSpace(actor));
			await this._framework.RunOnTick(() => this.PoseModule?.SyncFaceModelSpace(actor));

			// finalize memento
			var final = converter.Save();
			this._context.Actions.History.Add(new PoseMemento(converter) {
				Modes = PoseMode.All,
				Transforms = PoseTransforms.Position | PoseTransforms.Rotation,
				Bones = null,
				Initial = initial,
				Final = final
			});
		});
	}

	public IIkController CreateIkController() => this.IkModule!.CreateController();
	
	// Skeleton state

	private readonly Dictionary<ushort, PoseState> _savedPoses = new();

	private unsafe void PreservePoseFor(ushort objectIndex, Skeleton* skeleton) {
		var pose = new PoseContainer();
		pose.Store(skeleton);
		this._savedPoses[objectIndex] = new PoseState {
			Pose = pose
		};
	}

	private unsafe void RestorePoseFor(ushort objectIndex, Skeleton* skeleton, ushort partialId) {
		if (!this._savedPoses.TryGetValue(objectIndex, out var state)) return;
		state.Pose.ApplyToPartial(skeleton, partialId, PoseTransforms.Rotation | PoseTransforms.PositionRoot);
	}

	private record PoseState {
		public required PoseContainer Pose;
	}
	
	// Pose loading & saving
	
	public Task ApplyReferencePose(EntityPose pose) {
		return this._framework.RunOnFrameworkThread(() => {
			var converter = new EntityPoseConverter(pose);
			var initial = converter.Save();
			converter.LoadReferencePose();
			var final = converter.Save();
			this._context.Actions.History.Add(new PoseMemento(converter) {
				Modes = PoseMode.All,
				Transforms = PoseTransforms.Position | PoseTransforms.Rotation,
				Bones = null,
				Initial = initial,
				Final = final
			});
		});
	}
	public unsafe Task ResetSelectedBones(EntityPose pose,
		PoseTransforms transforms = PoseTransforms.Rotation
		) {
		return this._framework.RunOnFrameworkThread(() => {
			var converter = new EntityPoseConverter(pose);
			var initial = converter.Save();
			this.IsSolvingIk = true;
			converter.ResetBones();
			this.IsSolvingIk = false;
			var final = converter.Save();

			List<IMemento> mementos = [
				new PoseMemento(converter) {
					Modes = PoseMode.All,
					Transforms = PoseTransforms.Position | PoseTransforms.Rotation | PoseTransforms.Scale,
					Bones = null,
					Initial = initial,
					Final = final
				}
			];
		});
	}

	
	private IEnumerable<PartialBoneInfo> GetBoneSelectionFrom(IEnumerable<SkeletonNode> nodes, bool all = true) {
		foreach (var node in nodes) {
			switch (node) {
				case BoneNode bone:
					yield return bone.Info;
					continue;
				case SkeletonGroup group:
					foreach (var bone in this.GetBoneSelectionFrom(all ? group.GetAllBones() : group.GetIndividualBones()))
						yield return bone;
					continue;
				default:
					continue;
			}
		}
	}

	public Task ApplyPartialReferencePose(EntityPose pose, int partialIndex) {
		return this._framework.RunOnFrameworkThread(() => {
			var converter = new EntityPoseConverter(pose);
			var initial = converter.Save();
			converter.LoadReferencePose(partialIndex);
			var final = converter.Save();

			List<IMemento> mementos = [
				new PoseMemento(converter) {
					Modes = PoseMode.All,
					Transforms = PoseTransforms.Position | PoseTransforms.Rotation,
					Bones = null,
					Initial = initial,
					Final = final
				}
			];
			// handle expression blend updates if we're refposing a face skeleton
			if (partialIndex == 1)
				mementos.AddRange(pose.Expressions.ResetBlendWeights());
			this._context.Actions.History.Add(new MultipleMemento(mementos));
		});
	}

	public Task ApplyPoseFile(
		EntityPose pose,
		PoseFile file,
		PoseMode modes = PoseMode.All,
		PoseTransforms transforms = PoseTransforms.Rotation,
		bool selectedBones = false,
		bool includeDescendants = false,
		bool anchorGroups = false,
		bool excludeEars = false
	) {
		return this._framework.RunOnFrameworkThread(() => {
			if (file.Bones == null) return;

			var converter = new EntityPoseConverter(pose);
			var initial = converter.Save();
			var container = file.Bones;

			var mementos = new List<IMemento>();

			if (excludeEars)
				container = converter.FilterExcludeBones(container, PoseUtil.EarBones);

			if (pose.HasDTFace() != file.HasDTFace()) {
				container = converter.FilterExcludeBones(container, ["j_kao"]);
				if (modes.HasFlag(PoseMode.Face))
					modes ^= PoseMode.Face;
			}

			if (selectedBones) {
				converter.LoadSelectedBones(container, transforms, modes, includeDescendants);
				container = converter.Save(container);
			} else {
				converter.Load(container, modes, transforms);
			}

			mementos.Add(new PoseMemento(converter) {
				Modes = modes,
				Transforms = transforms,
				Bones = selectedBones ? converter.GetSelectedBones(true, includeDescendants).ToList() : null,
				Initial = selectedBones ? converter.FilterSelectedBones(initial, true, includeDescendants) : initial,
				Final = selectedBones ? converter.FilterSelectedBones(container, true, includeDescendants) : container
			});

			if (selectedBones && anchorGroups && transforms.HasFlag(PoseTransforms.Position)) {
				var restored = converter.GetSelectedBones(false, includeDescendants).ToList();
				converter.LoadBones(initial, restored, PoseTransforms.Position, modes);

				mementos.Add(new PoseMemento(converter) {
					Modes = modes,
					Transforms = PoseTransforms.Position,
					Bones = restored,
					Initial = converter.FilterSelectedBones(container, false, includeDescendants),
					Final = converter.FilterSelectedBones(initial, false, includeDescendants)
				});
			}

			// reset face blends if face mode was used for the pose import
			// TODO: handle child-selected face bone changes?
			if (modes.HasFlag(PoseMode.Face))
				mementos.AddRange(pose.Expressions.ResetBlendWeights());
			this._context.Actions.History.Add(new MultipleMemento(mementos));
		});
	}

	public Task<PoseFile> SavePoseFile(EntityPose pose) => this._framework.RunOnFrameworkThread(
		() => new EntityPoseConverter(pose).SaveFile()
	);

	public Task StashPose(EntityPose pose) {
		// todo: modes/transforms choices? could skip face or positions to allow better luck when transferring cross-races/genders
		return this._framework.RunOnFrameworkThread(() => {
			var modes = PoseMode.All;
			var transforms = PoseTransforms.Position | PoseTransforms.Rotation;

			var converter = new EntityPoseConverter(pose);
			var container = converter.Save();
			this.StashedPose = new PoseMemento(converter) {
				Modes = modes,
				Transforms = transforms,
				Bones = null,
				Initial = container, // todo: does initial state matter for the stash save?
				Final = container
			};
			this.StashedAt = DateTime.Now;
			this.StashedFrom = pose.Parent.Name;
		});
	}

	public Task ApplyStashedPose(EntityPose pose) {
		return this._framework.RunOnFrameworkThread(() => {
			if (this.StashedPose == null) return;

			var converter = new EntityPoseConverter(pose);
			var initial = converter.Save();
			converter.Load(this.StashedPose.Final, this.StashedPose.Modes, this.StashedPose.Transforms);

			this._context.Actions.History.Add(new PoseMemento(converter) {
				Modes = this.StashedPose.Modes,
				Transforms = this.StashedPose.Transforms,
				Bones = this.StashedPose.Bones,
				Initial = initial,
				Final = this.StashedPose.Final,
			});

			// TODO: more graceful stash storage
			// this.StashedPose = null;
		});
	}

	public Task ApplyFlipPose(EntityPose pose) {
		return this._framework.RunOnFrameworkThread(() => {
			var converter = new EntityPoseConverter(pose);
			var initial = converter.Save();
			converter.FlipPose();
			var final = converter.Save();
			this._context.Actions.History.Add(new PoseMemento(converter) {
				Modes = PoseMode.All,
				Transforms = PoseTransforms.Position | PoseTransforms.Rotation,
				Bones = null,
				Initial = initial,
				Final = final
			});
		});
	}

	// Disposal

	public void Dispose() {
		try {
			this.StashedPose = null;

			this.PoseModule?.Dispose();
			this.PoseModule = null;
			
			this.IkModule?.Dispose();
			this.IkModule = null;
			
			this.Attachments.Dispose();
			
			this._context.Plugin.Config.OnSaved -= this.AutoSave.Configure;
			this.AutoSave.Dispose();
		} catch (Exception err) {
			Ktisis.Log.Error($"Failed to dispose posing manager:\n{err}");
		}
		GC.SuppressFinalize(this);
	}
}

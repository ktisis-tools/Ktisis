using System.Linq;

using Ktisis.Data.Config.Bones;
using Ktisis.Scene.Decor;
using Ktisis.Scene.Types;

namespace Ktisis.Scene.Entities.Skeleton;

public class BoneNodeGroup : SkeletonGroup, IAttachTarget {
	public BoneCategory? Category { get; set; }

	public BoneNodeGroup(
		ISceneManager scene,
		EntityPose pose
	) : base(scene) {
		this.Type = EntityType.BoneGroup;
		this.Pose = pose;
	}

	public bool IsStale() => !this.IsValid || this.GetChildren().Count == 0 || this.IsDisabledNsfw() || IsDisabledPhysics();

	private bool IsDisabledNsfw() => this.Category is { IsNsfw: true } && !this.Scene.Context.Config.Categories.ShowNsfwBones;
	
	private bool IsDisabledPhysics() => this.Category is { IsPhysics: true } && !this.Scene.Context.Config.Categories.ShowPhysicsBones;
	// Attach
	
	public bool TryAcceptAttach(IAttachable child) {
		var target = this.GetIndividualBones()
			.Where(bone => bone.Info.PartialIndex == 0)
			.MinBy(bone => bone.Info.BoneIndex);
		return target?.TryAcceptAttach(child) ?? false;
	}
}

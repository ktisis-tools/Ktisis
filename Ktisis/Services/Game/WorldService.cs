using System;
using System.Collections.Generic;
using System.Linq;

using Dalamud.Plugin.Services;

using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using FFXIVClientStructs.FFXIV.Client.System.Resource;
using FFXIVClientStructs.FFXIV.Client.System.Resource.Handle;

using Ktisis.Core.Attributes;
using Ktisis.Data.Config.Gobos;
using Ktisis.Scene.Entities.World;
using Ktisis.Structs.Objects;

using Object = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.Object;

namespace Ktisis.Services.Game;

[Singleton]
public class WorldService : IDisposable {
	private readonly GPoseService _gpose;
	private readonly ITextureProvider _tex;
	private bool _init;

	public readonly List<WorldObject> Objects = [];
	public readonly List<WorldObject> Lights = [];

	public WorldService(
		GPoseService gpose,
		ITextureProvider tex
	) {
		this._gpose = gpose;
		this._tex = tex;
		this._gpose.StateChanged += this.OnGPoseEvent;
	}

	private void OnGPoseEvent(object sender, bool active) {
		this.Clean();
		if (active) this.BuildWorld();
	}

	public unsafe Object* BuildObject(string modelPath) {
		var objectPtr = BgObject.Create(modelPath, "ktisis", null);
		return (Object*)objectPtr;
	}

	public void Refresh() {
		this.Clean();
		this.BuildWorld();
	}

	private void BuildWorld() {
		Ktisis.Log.Debug($"starting worldobject fetch...");
		var worldObjects = this.RecurseWorld().ToList();
		this.Objects.AddRange(worldObjects.Where(obj => obj.ObjectType is ObjectType.BgObject));
		this.Lights.AddRange(worldObjects.Where(light => light.ObjectType is ObjectType.Light));
		Ktisis.Log.Debug($"finished!\n{this.Objects.Count} bgobjects found\n{this.Lights.Count} lights found");
		this._init = true;
	}

	private IEnumerable<WorldObject> RecurseWorld() {
		var worldObj = this.GetWorld();
		if (worldObj == null) yield break;
		// yield return worldObj.Value; - don't include World root

		foreach (var sibling in worldObj.Value.GetSiblings()) {
			yield return sibling;
			foreach (var child in this.RecurseChildren(sibling))
				yield return child;
		}

		foreach (var child in this.RecurseChildren(worldObj.Value))
			yield return child;
	}

	private IEnumerable<WorldObject> RecurseChildren(WorldObject worldObj) {
		foreach (var child in worldObj.GetChildren()) {
			yield return child;
			foreach (var reChild in this.RecurseChildren(child))
				yield return reChild;
		}
	}
	
	public unsafe void UpdateSceneLightTexture(LightEntity self, string? path) {
		if (path == null)
			return;
		var f = this._tex.GetFromFile(path);
		var wrap = f.GetWrapOrDefault();
		if (wrap == null)
			return;
		if(self.Gobo != null)
			self.RemoveGobo();
		if (self.CustomGobo != null) {
			self.GetObject()->RenderLight->Texture = null;
			self.CustomGobo.TextureEntry.Dispose();
		}
		var rent = f.RentAsync().Result;
		self.CustomGobo = new CustomGoboEntry() { Path = path, TextureEntry = rent };
		var kernel = this._tex.ConvertToKernelTexture(rent);
		self.GetObject()->RenderLight->Texture = (void*)kernel;

	}

	private unsafe WorldObject? GetWorld() {
		var world = World.Instance();
		if (world == null) return null;
		return new WorldObject(&world->Object);
	}

	private unsafe void Clean() {
		if (!this._init) return;
		foreach (var o in this.Objects) 
			if(o.ObjectType == ObjectType.BgObject)
				((BgObject*)o.Address)->UpdateMaterials();
		
		this.Objects.Clear();
		this._init = false;
	}

	public void Dispose() {
		this.Clean();
		this._gpose.StateChanged -= this.OnGPoseEvent;
	}
}

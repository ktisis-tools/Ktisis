using System;

using Dalamud.Configuration;

using Ktisis.Data.Config.Actions;
using Ktisis.Data.Config.Entity;
using Ktisis.Data.Config.Sections;
using Ktisis.Scene.Entities;
using Ktisis.Scene.Entities.Skeleton;

namespace Ktisis.Data.Config;

[Serializable]
public class Configuration : IPluginConfiguration {
	public const int CurrentVersion = 13;
	public int Version { get; set; } = CurrentVersion;

	public CategoryConfig Categories = new();
	public EditorConfig Editor = new();
	public FileConfig File = new();
	public GizmoConfig Gizmo = new();
	public InputConfig Keybinds = new();
	public LocaleConfig Locale = new();
	public OverlayConfig Overlay = new();
	public AutoSaveConfig AutoSave = new();
	public PresetConfig Presets = new();
	public PoseViewConfig PoseView = new();
	public OffsetConfig Offsets = new();

	public EntityDisplay GetEntityDisplay(SceneEntity entity) {
		var display = this.Editor.GetDisplayForType(entity.Type);
		return entity switch {
			BoneNodeGroup { Category: { IsMask: false } category } => display with { Color = category.GroupColor },
			BoneNode { Parent: BoneNodeGroup { Category: {IsMask: true, ParentCategory: not null} category }} => display with { Color = this.Categories.GetByName(category.ParentCategory)!.LinkedColors ? this.Categories.GetByName(category.ParentCategory)!.GroupColor : this.Categories.GetByName(category.ParentCategory)!.BoneColor },
			BoneNode { Parent: BoneNodeGroup { Category: { } category } } => display with { Color = category.LinkedColors ? category.GroupColor : category.BoneColor },
			_ => display
		};
	}
}

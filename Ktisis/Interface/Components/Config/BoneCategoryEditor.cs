using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

using Ktisis.Core.Attributes;
using Ktisis.Data.Config;
using Ktisis.Data.Config.Bones;
using Ktisis.Data.Config.Sections;
using Ktisis.Localization;
using Ktisis.Scene.Types;

namespace Ktisis.Interface.Components.Config;

[Transient]
public class BoneCategoryEditor {
	private readonly ConfigManager _cfg;
	private readonly LocaleManager _locale;

	private CategoryConfig Config => this._cfg.File.Categories;
	
	public BoneCategoryEditor(
		ConfigManager cfg,
		LocaleManager locale
	) {
		this._cfg = cfg;
		this._locale = locale;
	}
	
	// Setup

	private readonly Dictionary<string, List<BoneCategory>> CategoryMap = new();

	public void Setup() {
		this.Selected = null;
		this.BuildCategoryMap();
	}

	private void BuildCategoryMap() {
		this.CategoryMap.Clear();
		for (var i = -1; i < this.Config.CategoryList.Count; i++) {
			var parent = i >= 0 ? this.Config.CategoryList[i].Name : null;
			var categories = this.Config.CategoryList
				.Where(cat => cat.ParentCategory == parent && !cat.IsMask)
				.ToList();
			if (categories.Count > 0)
				this.CategoryMap.Add(parent ?? string.Empty, categories);
		}
	}
	
	// Draw
	
	public void Draw() {
		ImGui.SetCursorPosX(600);		//hack to make this work in toolbar
		ImGui.Dummy(Vector2.Zero);
		
		using var pad = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, Vector2.Zero);
		using var frame = ImRaii.Child("##BoneCategoriesFrame", ImGui.GetContentRegionAvail() - (this._cfg.File.Editor.UseToolbar?new Vector2(0, 2): Vector2.Zero), true);
		if (!frame.Success) return;
		
		using var tablePad = ImRaii.PushStyle(ImGuiStyleVar.CellPadding, new Vector2(10, 10));
		using var table = ImRaii.Table("##BoneCategoriesTable", 2, ImGuiTableFlags.Resizable);
		if (!table.Success) return;
		ImGui.TableSetupColumn("CategoryList");
		ImGui.TableSetupColumn("CategoryInfo");

		ImGui.TableNextRow();
		this.DrawCategoryList();
		this.DrawCategoryInfo();

		var style = ImGui.GetStyle();
		var dummy = ImGui.GetContentRegionAvail() with { X = 0.0f };
		dummy.Y -= style.ItemSpacing.Y + style.CellPadding.Y;
		ImGui.Dummy(dummy);
	}
	
	// Category list

	private void DrawCategoryList() {
		ImGui.TableNextColumn();

		using var _ = ImRaii.PushStyle(ImGuiStyleVar.IndentSpacing, UiBuilder.DefaultFontSizePx * ImGuiHelpers.GlobalScale);
		this.DrawCategoryList(string.Empty);
	}
	
	private void DrawCategoryList(string key) {
		if (this.CategoryMap.TryGetValue(key, out var categories))
			categories.ForEach(this.DrawListCategory);
	}

	private void DrawListCategory(BoneCategory category) {
		if (category.IsNsfw && !this.Config.ShowNsfwBones) return;
		
		using var node = this.DrawCategoryNode(category);
		if (ImGui.IsItemClicked()) {
			if (ImGui.GetItemRectMin().X + ImGui.GetTreeNodeToLabelSpacing() < ImGui.GetMousePos().X)
				this.Selected = this.Selected != category ? category : null;
		}
		if (node.Success) this.DrawCategoryList(category.Name);
	}

	private ImRaii.TreeNodeDisposable DrawCategoryNode(BoneCategory category) {
		using var _ = ImRaii.PushColor(ImGuiCol.Text, category.GroupColor);

		var flags = ImGuiTreeNodeFlags.OpenOnArrow | ImGuiTreeNodeFlags.SpanAvailWidth;
		if (this.Selected == category)
			flags |= ImGuiTreeNodeFlags.Selected;
		if (!this.CategoryMap.ContainsKey(category.Name))
			flags |= ImGuiTreeNodeFlags.Leaf;
		
		return ImRaii.TreeNode(
			this._locale.GetCategoryName(category),
			flags
		);
	}
	
	// Category info

	private BoneCategory? Selected;

	private void DrawCategoryInfo() {
		ImGui.TableNextColumn();
		if (this.Selected == null) return;

		ImGui.Spacing();
		ImGui.Text(this._locale.Translate("config.categories.editor.color_header"));
		ImGui.Spacing();

		this.DrawCategoryColors(this.Selected);
	}
	
	// Colors
	
	private bool ColorSub;

	private void DrawCategoryColors(BoneCategory category) {
		this.DrawSwitches(category);
		ImGui.Spacing();

		var changed = false;
		if (category.LinkedColors) {
			changed = DrawColorEdit(this._locale.Translate("config.categories.editor.group_color"), ref category.GroupColor);
		} else {
			changed |= DrawColorEdit(this._locale.Translate("config.categories.editor.group_color"), ref category.GroupColor);
			changed |= DrawColorEdit(this._locale.Translate("config.categories.editor.bone_color"), ref category.BoneColor);
		}

		if (changed && this.ColorSub)
			this.SetColors(category, category);
	}

	private void SetColors(BoneCategory parent, BoneCategory child) {
		if (parent != child)
			child.GroupColor = parent.GroupColor;
		
		child.LinkedColors |= parent.LinkedColors;
		if (!child.LinkedColors)
			child.BoneColor = parent.BoneColor;
		
		if (this.CategoryMap.TryGetValue(child.Name, out var categories))
			categories.ForEach(cat => this.SetColors(parent, cat));
	}

	private void DrawSwitches(BoneCategory category) {
		if (ImGui.Checkbox(this._locale.Translate("config.categories.editor.subcategories"), ref this.ColorSub))
			if (this.ColorSub)
				this.SetColors(category, category); // update child colors as soon as subcategories is turned on
		ImGui.Checkbox(this._locale.Translate("config.categories.editor.link_colors"), ref category.LinkedColors);
	}

	private static bool DrawColorEdit(string label, ref uint color) {
		var colorVec = ImGui.ColorConvertU32ToFloat4(color);
		var result = ImGui.ColorEdit4(label, ref colorVec);
		if (result) color = ImGui.ColorConvertFloat4ToU32(colorVec);
		return result;
	}
}

using System;
using System.Linq;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;

using Ktisis.Editor.Context;
using Ktisis.Editor.Context.Types;
using Ktisis.Interface.Components.Workspace;
using Ktisis.Interface.Types;

namespace Ktisis.Interface.Windows.ToolbarModules;

public class Workspace : WorkspaceWindow  {

	private IEditorContext _editorContext;
	
	public Workspace(
		IEditorContext ctx
	) : base(ctx) {
		this._editorContext = ctx;
	}
	
	
	public override void Draw() {
		var style = ImGui.GetStyle();
		
		// Context buttons
		float treeHeight = 0;
		this._cameras.Draw();
		if (this._editorContext.Config.Editor is { UseToolbar: true, ToolbarResizable: false }) {
			
			var botHeight = (UiBuilder.DefaultFontSizePx + (style.ItemSpacing.Y + style.ItemInnerSpacing.Y) * 2) * ImGuiHelpers.GlobalScale;
			treeHeight = ((ImGui.GetTextLineHeightWithSpacing() + 5) * (Math.Max(10, this._editorContext.Scene.Children.Count()) + 5)) - botHeight; 
			var viewportSize = ImGui.GetIO().DisplaySize;
			var calculatedEnd = ImGui.GetCursorScreenPos().Y + treeHeight + botHeight + ImGui.GetStyle().WindowPadding.Y;

			if (calculatedEnd > viewportSize.Y) {
				treeHeight = Math.Clamp(treeHeight - (calculatedEnd - viewportSize.Y), ImGui.GetTextLineHeightWithSpacing() * 5, float.MaxValue); //reduce to stay on screen.
			}

			this._workspace.DrawCompact();
		} else {
			var botHeight = (UiBuilder.DefaultFontSizePx + (style.ItemSpacing.Y + style.ItemInnerSpacing.Y) * 2) * ImGuiHelpers.GlobalScale;
			if (this._editorContext.ShowWorldObjects)
				botHeight *= 2; // draw another row at the bottom if we're showing the overlay range+filters buttons

			treeHeight = Math.Max(ImGui.GetContentRegionAvail().Y, ImGui.GetTextLineHeightWithSpacing()*10) - botHeight;
		}

		this._sceneTree.Draw(treeHeight);

		ImGui.Spacing();
		
		this.DrawSceneTreeButtons();
	}
}

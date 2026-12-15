using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;

namespace Ktisis.Data.Config.Gobos;

public record CustomGoboEntry {
	public string Path = "";
	public required IDalamudTextureWrap TextureEntry;
}

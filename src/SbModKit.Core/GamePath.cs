namespace SbModKit.Core;

/// <summary>
/// Conversões entre o caminho de pacote do jogo (<c>/Game/Local/Data/EffectTable</c>) e o caminho
/// de arquivo usado por retoc/repak (<c>SB/Content/Local/Data/EffectTable.uasset</c>).
/// </summary>
public static class GamePath
{
    /// <summary>Nome do projeto Unreal do jogo; é a pasta raiz dentro dos containers.</summary>
    public const string ProjectName = "SB";

    private const string MountPrefix = "../../../";

    private static readonly string[] AssetExtensions =
        [".uasset", ".umap", ".uexp", ".ubulk", ".uptnl", ".m.ubulk"];

    /// <summary>Remove o prefixo de montagem e normaliza as barras.</summary>
    public static string NormalizeFilePath(string path)
    {
        var normalized = path.Replace('\\', '/');
        while (normalized.StartsWith("../", StringComparison.Ordinal)) normalized = normalized[3..];
        return normalized.TrimStart('/');
    }

    /// <summary>
    /// <c>../../../SB/Content/A/B.uasset</c> → <c>/Game/A/B</c>. Arquivos que não são assets
    /// (por exemplo, um ini) voltam com a extensão, só com as barras normalizadas.
    /// </summary>
    public static string FromFilePath(string path)
    {
        var file = NormalizeFilePath(path);
        var extension = AssetExtensions
            .Where(e => file.EndsWith(e, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(e => e.Length)
            .FirstOrDefault();
        if (extension is null) return "/" + file;

        file = file[..^extension.Length];
        if (TryStrip(file, ProjectName + "/Content/", out var rest)) return "/Game/" + rest;
        if (TryStrip(file, "Engine/Content/", out rest)) return "/Engine/" + rest;

        // Plugins: SB/Plugins/[Categoria/]Nome/Content/X → /Nome/X
        var content = file.IndexOf("/Content/", StringComparison.OrdinalIgnoreCase);
        if (content > 0 && file.Contains("Plugins/", StringComparison.OrdinalIgnoreCase))
        {
            var plugin = file[..content];
            return "/" + plugin[(plugin.LastIndexOf('/') + 1)..] + "/" + file[(content + "/Content/".Length)..];
        }
        return "/" + file;
    }

    /// <summary><c>/Game/A/B</c> → <c>SB/Content/A/B.uasset</c>.</summary>
    public static string ToFilePath(string gamePath, string extension = ".uasset")
    {
        if (TryStrip(gamePath, "/Game/", out var rest)) return $"{ProjectName}/Content/{rest}{extension}";
        if (TryStrip(gamePath, "/Engine/", out rest)) return $"Engine/Content/{rest}{extension}";
        throw new ArgumentException($"Não sei converter \"{gamePath}\" para caminho de arquivo.", nameof(gamePath));
    }

    public static bool IsAssetFile(string path) =>
        AssetExtensions.Any(e => path.EndsWith(e, StringComparison.OrdinalIgnoreCase));

    /// <summary>Último componente: <c>/Game/Local/Data/EffectTable</c> → <c>EffectTable</c>.</summary>
    public static string ShortName(string gamePath) => gamePath[(gamePath.LastIndexOf('/') + 1)..];

    private static bool TryStrip(string value, string prefix, out string rest)
    {
        if (value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            rest = value[prefix.Length..];
            return true;
        }
        rest = "";
        return false;
    }

    internal static string StripMount(string path) =>
        path.StartsWith(MountPrefix, StringComparison.Ordinal) ? path[MountPrefix.Length..] : path;
}

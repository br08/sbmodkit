namespace SbModKit.Core;

/// <summary>
/// Conversões entre o caminho de pacote do jogo (<c>/Game/Local/Data/EffectTable</c>) e o caminho
/// de arquivo usado por retoc/repak (<c>SB/Content/Local/Data/EffectTable.uasset</c>).
/// </summary>
public static class GamePath
{
    /// <summary>Nome do projeto Unreal do jogo; é a pasta raiz dentro dos containers.</summary>
    public const string ProjectName = "SB";

    /// <summary>Onde ficam todas as DataTables do jogo.</summary>
    public const string TablesFolder = "/Game/Local/Data/";

    /// <summary>Arquivos que, juntos, formam um asset no formato legacy.</summary>
    public static IReadOnlyList<string> AssetExtensions { get; } =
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
    /// <para>
    /// O nome do projeto não importa: muitos mods foram empacotados com o do autor
    /// (<c>SkinExperiment/Content/…</c>) e mesmo assim substituem <c>/Game/…</c>. É a mesma regra
    /// que o retoc usa para calcular o ID do pacote.
    /// </para>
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
        var parts = file.Split('/');
        if (parts.Length < 3) return "/" + file;
        if (Is(parts[1], "Content"))
        {
            return (Is(parts[0], "Engine") ? "/Engine/" : "/Game/") + string.Join('/', parts[2..]);
        }
        if (Is(parts[1], "Plugins"))
        {
            // Projeto/Plugins/[Categoria/]Nome/Content/X → /Nome/X
            var content = Array.FindIndex(parts, 2, p => Is(p, "Content"));
            if (content > 2) return $"/{parts[content - 1]}/{string.Join('/', parts[(content + 1)..])}";
        }
        return "/" + file;

        static bool Is(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);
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
}

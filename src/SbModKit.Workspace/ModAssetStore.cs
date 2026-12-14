using SbModKit.Core.Domain;
using SbModKit.Toolchain;

namespace SbModKit.Workspace;

/// <summary>
/// Assets extraídos dos mods, em formato legacy, numa pasta por mod. A pasta é identificada pelo
/// conteúdo do mod: quando ele é atualizado, a extração antiga deixa de ser usada.
/// </summary>
public sealed class ModAssetStore(ModExtractor extractor, Repak repak, string rootDirectory)
{
    /// <summary>Caminho local de cada asset pedido. Os que a ferramenta não conseguiu extrair ficam de fora.</summary>
    public async Task<IReadOnlyDictionary<string, string>> GetAsync(ModPackage mod, IReadOnlyCollection<ProvidedAsset> assets, CancellationToken cancellation = default)
    {
        var root = Path.Combine(rootDirectory, $"{mod.Fingerprint[..16]}-{ModExtractor.Version}");
        var missing = assets.Where(a => !File.Exists(LocalPath(root, a))).ToList();

        var packed = missing.Where(a => a.PackageId is not null).ToList();
        if (packed.Count > 0)
        {
            var ids = packed.Select(a => a.PackageId!.Value).ToHashSet();
            await extractor.ExtractAsync(mod.Utoc!, root, chunk => ids.Contains(chunk.PackageId!.Value), cancellation);
        }
        var legacy = missing.Where(a => a.PackageId is null).ToList();
        if (legacy.Count > 0)
        {
            var files = legacy.SelectMany(a => a.FilePath.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase)
                ? [a.FilePath, Path.ChangeExtension(a.FilePath, ".uexp"), Path.ChangeExtension(a.FilePath, ".ubulk")]
                : (IEnumerable<string>)[a.FilePath]).ToList();
            await repak.UnpackAsync(mod.Pak!, root, files, cancellation);
        }
        return assets.Select(a => (a.GamePath, Path: LocalPath(root, a)))
            .Where(a => File.Exists(a.Path))
            .ToDictionary(a => a.GamePath, a => a.Path, StringComparer.OrdinalIgnoreCase);
    }

    private static string LocalPath(string root, ProvidedAsset asset) => Path.Combine(root, asset.FilePath.Replace('/', Path.DirectorySeparatorChar));
}

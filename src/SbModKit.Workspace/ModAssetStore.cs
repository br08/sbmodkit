using System.Security.Cryptography;
using System.Text;
using SbModKit.Core.Domain;
using SbModKit.Toolchain;

namespace SbModKit.Workspace;

/// <summary>
/// Assets extraídos dos mods, em formato legacy, numa pasta por mod. A pasta é identificada pelo
/// conteúdo do mod: quando ele é atualizado, a extração antiga deixa de ser usada.
/// </summary>
/// <param name="neighbors">
/// Os mods que têm pacotes que o mod importa e o jogo não tem, sem abrir. Eles fazem parte da identidade da pasta: o que foi
/// extraído sem um vizinho, com imports sem nome, não serve depois que ele aparece.
/// </param>
/// <param name="open">Deixa legível um vizinho desativado ou que está num arquivo baixado.</param>
public sealed class ModAssetStore(
    ModExtractor extractor, Repak repak, string rootDirectory,
    Func<ModPackage, CancellationToken, Task<IReadOnlyList<ModPackage>>>? neighbors = null,
    Func<ModPackage, CancellationToken, Task<ModPackage>>? open = null)
{
    /// <summary>Caminho local de cada asset pedido. Os que a ferramenta não conseguiu extrair ficam de fora.</summary>
    public async Task<IReadOnlyDictionary<string, string>> GetAsync(ModPackage mod, IReadOnlyCollection<ProvidedAsset> assets, CancellationToken cancellation = default)
    {
        var around = await NeighborsOfAsync(mod, cancellation);
        var root = Path.Combine(rootDirectory, FolderOf(mod, around));
        var missing = assets.Where(a => !File.Exists(LocalPath(root, a))).ToList();

        var packed = missing.Where(a => a.PackageId is not null).ToList();
        if (packed.Count > 0)
        {
            var ids = packed.Select(a => a.PackageId!.Value).ToHashSet();
            await extractor.ExtractAsync(mod.Utoc!, root, chunk => ids.Contains(chunk.PackageId!.Value), await OpenAsync(around, cancellation), cancellation);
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

    /// <summary>
    /// O <c>.utoc</c> dos vizinhos do mod, os mesmos com que ele é extraído. Quem relê um pacote com assets copiados dele
    /// precisa dos mesmos ao lado.
    /// </summary>
    public async Task<IReadOnlyList<string>> NeighborContainersAsync(ModPackage mod, CancellationToken cancellation = default) =>
        await OpenAsync(await NeighborsOfAsync(mod, cancellation), cancellation);

    /// <summary>Os vizinhos do mod como estão no inventário, na ordem de preferência.</summary>
    public async Task<IReadOnlyList<ModPackage>> NeighborsOfAsync(ModPackage mod, CancellationToken cancellation = default) =>
        neighbors is null || mod.Utoc is null ? [] : await neighbors(mod, cancellation);

    private async Task<IReadOnlyList<string>> OpenAsync(IReadOnlyList<ModPackage> mods, CancellationToken cancellation)
    {
        var containers = new List<string>();
        foreach (var mod in mods)
        {
            if ((open is null ? mod : await open(mod, cancellation)).Utoc is { } utoc) containers.Add(utoc);
        }
        return containers;
    }

    private static string FolderOf(ModPackage mod, IReadOnlyList<ModPackage> neighbors)
    {
        var folder = $"{mod.Fingerprint[..16]}-{ModExtractor.Version}";
        if (neighbors.Count == 0) return folder;
        // A ordem não muda o que sai: o nome de cada import só vale se der o número citado, e o vizinho que trocaria um
        // arquivo do mod fica de fora. Assim, ligar ou desligar um vizinho não obriga a extrair de novo.
        var key = string.Join('\n', neighbors.Select(n => n.Fingerprint).Distinct().Order(StringComparer.Ordinal));
        return $"{folder}-{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..8]}";
    }

    private static string LocalPath(string root, ProvidedAsset asset) => Path.Combine(root, asset.FilePath.Replace('/', Path.DirectorySeparatorChar));
}

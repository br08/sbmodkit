using SbModKit.Cache;
using SbModKit.Core.Domain;
using SbModKit.Core.Values;
using SbModKit.Diff;
using SbModKit.Toolchain;

namespace SbModKit.Workspace;

/// <summary>Calcula o que um mod muda em relação ao vanilla do build instalado.</summary>
public sealed class ModDiffer(
    GameBuild build, VanillaPaks vanilla, ModAssetStore modAssets, AssetLoader loader, AssetDiffer differ, DiffStore store, ModIndex index)
{
    /// <summary>Diff do cache ou, se não houver, recém-calculado.</summary>
    public async Task<ModDiff> DiffAsync(ModPackage mod, bool refresh = false, CancellationToken cancellation = default)
    {
        if (!refresh && await store.FindAsync(build.Id, mod.Fingerprint, differ.Version, cancellation) is { } cached)
        {
            // O conteúdo é o mesmo, mas o mod pode ter mudado de pasta.
            return cached with { ModId = mod.Id };
        }
        var diff = await ComputeAsync(mod, cancellation);
        await store.SaveAsync(diff, differ.Version, cancellation);
        return diff;
    }

    /// <summary>
    /// Sempre recalcula. As mudanças apontam para os valores originais do mod
    /// (<see cref="ValueNode.Source"/>), que é de onde a edição e o merge os copiam.
    /// </summary>
    public async Task<ModDiff> ComputeAsync(ModPackage mod, CancellationToken cancellation = default)
    {
        if (!mod.IsMergeable) throw new WorkspaceException($"{mod.Id} não é um mod em pak; não há o que comparar com o vanilla.");

        var comparable = mod.Assets.Where(CanCompare).ToList();
        var packages = await vanilla.GetIndexAsync(cancellation);
        var known = comparable.Where(a => packages.FilePathOf(a.GamePath) is not null).ToList();
        await vanilla.EnsureAsync(known.Select(a => a.GamePath), cancellation);
        var extracted = await modAssets.GetAsync(mod, known, cancellation);

        var results = await Task.WhenAll(mod.Assets.Select(asset => Task.Run(
            async () =>
            {
                if (packages.FilePathOf(asset.GamePath) is null) return AssetDiffer.Whole(asset.GamePath, asset.AssetClass, AssetDiffKind.New);
                if (!CanCompare(asset)) return AssetDiffer.Whole(asset.GamePath, asset.AssetClass, AssetDiffKind.Replaced);
                if (!extracted.TryGetValue(asset.GamePath, out var modFile))
                {
                    return AssetDiffer.Whole(asset.GamePath, asset.AssetClass, AssetDiffKind.Replaced, "O retoc não conseguiu extrair este asset do mod; ele só pode ser usado inteiro.");
                }
                var vanillaFile = (await vanilla.GetAsync(asset.GamePath, cancellation))!;
                var trees = await Task.WhenAll(
                    Task.Run(() => AssetTreeReader.Read(loader.Load(vanillaFile)), cancellation),
                    Task.Run(() => AssetTreeReader.Read(loader.Load(modFile)), cancellation));
                return differ.Compare(asset.GamePath, trees[0], trees[1]);
            },
            cancellation)));

        index.SaveClasses(results.Where(r => r.Kind == AssetDiffKind.Values).Select(r => (r.GamePath, r.ClassName)));
        return new ModDiff { ModId = mod.Id, Fingerprint = mod.Fingerprint, BuildId = build.Id, Assets = results };
    }

    /// <summary>Só tabelas são comparadas por dentro; o resto conta como arquivo inteiro.</summary>
    private static bool CanCompare(ProvidedAsset asset) => asset.AssetClass == AssetTreeReader.DataTableClass;
}

using SbModKit.Cache;
using SbModKit.Core.Domain;
using SbModKit.Core.Values;
using SbModKit.Diff;
using SbModKit.Toolchain;

namespace SbModKit.Workspace;

/// <summary>Calcula o que um mod muda em relação ao vanilla do build instalado.</summary>
public sealed class ModDiffer(
    GameBuild build, VanillaPaks vanilla, ModAssetStore modAssets, AssetLoader loader, AssetDiffer differ, DiffStore store, ModIndex index, StaleMarker marker,
    MissingAssetMarker missing)
{
    /// <summary>Cada uma conta em dobro, a do jogo e a do mod. As maiores passam de 500 MB na memória.</summary>
    private const int MaxOpenTables = 2;

    /// <summary>Diff do cache ou, se não houver, recém-calculado.</summary>
    public async Task<ModDiff> DiffAsync(ModPackage mod, bool refresh = false, CancellationToken cancellation = default)
    {
        if (!refresh && await store.FindAsync(build.Id, mod.Fingerprint, differ.Version, cancellation) is { } cached)
        {
            // O conteúdo é o mesmo, mas o mod pode ter mudado de pasta.
            return await MarkAsync(mod, cached with { ModId = mod.Id }, cancellation);
        }
        var diff = await CompareAsync(mod, cancellation);
        // As suspeitas ficam de fora do cache: dependem da data do mod, de que versões antigas existem e dos outros mods instalados.
        await store.SaveAsync(diff, differ.Version, cancellation);
        return await MarkAsync(mod, diff, cancellation);
    }

    /// <summary>
    /// Sempre recalcula. As mudanças apontam para os valores originais do mod
    /// (<see cref="ValueNode.Source"/>), que é de onde a edição e o merge os copiam.
    /// </summary>
    public async Task<ModDiff> ComputeAsync(ModPackage mod, CancellationToken cancellation = default) =>
        await MarkAsync(mod, await CompareAsync(mod, cancellation), cancellation);

    private async Task<ModDiff> MarkAsync(ModPackage mod, ModDiff diff, CancellationToken cancellation) =>
        await missing.MarkAsync(mod, await marker.MarkAsync(mod, diff, cancellation), cancellation);

    private async Task<ModDiff> CompareAsync(ModPackage mod, CancellationToken cancellation)
    {
        if (!mod.IsMergeable)
        {
            throw new WorkspaceException(mod.Kind == ModKind.LogicMod
                ? Tr($"{mod.Id} was made for LogicMods: it has Blueprints that UE4SS loads, and there are no game values to compare.")
                : Tr($"{mod.Id} isn't a pak mod; there's nothing to compare with the vanilla game."));
        }

        var comparable = mod.Assets.Where(CanCompare).ToList();
        var packages = await vanilla.GetIndexAsync(cancellation);
        var known = comparable.Where(a => packages.FilePathOf(a.GamePath) is not null).ToList();
        await vanilla.EnsureAsync(known.Select(a => a.GamePath), cancellation);
        var extracted = await modAssets.GetAsync(mod, known, cancellation);

        using var open = new SemaphoreSlim(MaxOpenTables);
        var results = await Task.WhenAll(mod.Assets.Select(asset => Task.Run(
            async () =>
            {
                if (packages.FilePathOf(asset.GamePath) is null) return AssetDiffer.Whole(asset.GamePath, asset.AssetClass, AssetDiffKind.New);
                if (!CanCompare(asset)) return AssetDiffer.Whole(asset.GamePath, asset.AssetClass, AssetDiffKind.Replaced);
                if (!extracted.TryGetValue(asset.GamePath, out var modFile))
                {
                    return AssetDiffer.Whole(asset.GamePath, asset.AssetClass, AssetDiffKind.Replaced, Message.Of("retoc couldn't extract this asset from the mod, so it can only be used whole."));
                }
                var vanillaFile = (await vanilla.GetAsync(asset.GamePath, cancellation))!;
                await open.WaitAsync(cancellation);
                try
                {
                    return await CompareAsync(asset.GamePath, vanillaFile, modFile, cancellation);
                }
                finally
                {
                    open.Release();
                }
            },
            cancellation)));
        results = [.. results.Zip(mod.Assets, WithContent)];

        // A classe estimada pelo nome dá lugar à que se viu ao abrir o arquivo.
        index.SaveClasses(results.Where(r => extracted.ContainsKey(r.GamePath)).Select(r => (r.GamePath, r.ClassName)));
        return new ModDiff { ModId = mod.Id, Fingerprint = mod.Fingerprint, BuildId = build.Id, Assets = results };
    }

    /// <summary>Num arquivo trocado inteiro, anota o que o identifica, para reconhecer quando dois mods trazem o mesmo.</summary>
    private static AssetDiff WithContent(AssetDiff diff, ProvidedAsset asset) => diff.Kind == AssetDiffKind.Values || asset.ContentHash is null
        ? diff
        : diff with { Changes = [.. diff.Changes.Select(c => c with { Value = new ScalarNode(ScalarType.Bytes, asset.ContentHash) })] };

    private async Task<AssetDiff> CompareAsync(string gamePath, string vanillaFile, string modFile, CancellationToken cancellation)
    {
        var assets = await Task.WhenAll(Task.Run(() => loader.Load(vanillaFile), cancellation), Task.Run(() => loader.Load(modFile), cancellation));
        var diff = Compare(differ, gamePath, assets[0], assets[1]);
        foreach (var asset in assets) asset.ReleaseRows();
        return diff;
    }

    /// <summary>
    /// Compara o arquivo do mod com o do jogo, já com as listas que fecham antes da hora consertadas. Assim elas são
    /// comparadas e juntadas elemento a elemento, como qualquer outra.
    /// </summary>
    /// <param name="mod">O arquivo do mod, na memória; as células consertadas são trocadas nele.</param>
    internal static AssetDiff Compare(AssetDiffer differ, string gamePath, LoadedAsset vanilla, LoadedAsset mod)
    {
        var lists = SplitListFixer.Fix(mod, vanilla);
        var game = AssetTreeReader.Read(vanilla);
        var diff = differ.Compare(gamePath, game, AssetTreeReader.Read(mod));
        // Um arquivo que só pode ser usado inteiro é copiado do mod como está.
        return lists.Count == 0 || diff.Kind != AssetDiffKind.Values ? diff : diff with { FixedCells = [.. lists.Select(Describe)] };

        FixedCell Describe(FixedList list)
        {
            var row = new EntryPath(gamePath, EntryPath.TableExport, list.Row);
            var cell = row.WithField(ValuePath.Of(PathSegment.Field(list.Column)));
            return new FixedCell(cell, list.Original.Text, list.Text, list.OriginalRow is { } original
                ? diff.Changes.First(c => c.Path.Equals(row)) with { Value = original }
                : new Change { Path = cell, Kind = ChangeKind.Modified, Vanilla = game.Table![list.Row]![list.Column] ?? DefaultNode.Instance, Value = list.Original });
        }
    }

    /// <summary>Tabelas e arquivos de dados do jogo são comparados por dentro; o resto conta como arquivo inteiro.</summary>
    private static bool CanCompare(ProvidedAsset asset) => asset.AssetClass == AssetTreeReader.DataTableClass || AssetTreeReader.IsGameData(asset.AssetClass);
}

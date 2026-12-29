using SbModKit.Cache;
using SbModKit.Core.Domain;
using SbModKit.Diff;
using SbModKit.Toolchain;

namespace SbModKit.Workspace;

/// <summary>
/// Marca as mudanças de um mod que são só o jogo de antes (§5). Com um snapshot da versão anterior, a
/// resposta é segura: o valor do mod é o que o jogo tinha. Sem ele, sobra um palpite pela data do mod e pelo
/// tema do que ele muda.
/// </summary>
public sealed class StaleMarker(GameBuild build, SnapshotStore snapshots, VanillaPaks vanilla, AssetLoader loader, AssetDiffer differ, DiffStore store)
{
    public async Task<ModDiff> MarkAsync(ModPackage mod, ModDiff diff, CancellationToken cancellation = default)
    {
        var older = snapshots.Before(build);
        var assets = new List<AssetDiff>(diff.Assets.Count);
        foreach (var asset in diff.Assets)
        {
            if (asset.Kind != AssetDiffKind.Values || asset.Changes.Count == 0)
            {
                assets.Add(asset);
                continue;
            }
            var marks = new Dictionary<Change, Suspicion>(ReferenceEqualityComparer.Instance);
            var known = false;
            foreach (var snapshot in older)
            {
                if (await HistoryAsync(snapshot, asset.GamePath, cancellation) is not { } history) continue;
                known = true;
                foreach (var change in asset.Changes.Where(c => history.TryGetValue(c.Path, out var old) && old.HasSameEffect(c)))
                {
                    marks.TryAdd(change, new Suspicion(SuspicionReason.OldVersion, Message.Of($"This is how the game was in the version from {snapshot.Build.CompiledAt:yyyy-MM-dd}. The mod was probably made from it.")));
                }
            }
            if (!known && mod.Archive?.PublishedAt is { } published && published < build.CompiledAt)
            {
                foreach (var change in ThemeFinder.FindOutliers(asset))
                {
                    marks.TryAdd(change, new Suspicion(SuspicionReason.OffTheme, Message.Of($"The mod is from {published:yyyy-MM-dd}, before this version of the game ({build.CompiledAt:yyyy-MM-dd}), and this row strays from the rest of what it changes.")));
                }
            }
            assets.Add(marks.Count == 0 ? asset : asset with { Changes = [.. asset.Changes.Select(c => marks.TryGetValue(c, out var mark) && (c.Suspicion is null || mark.Reason == SuspicionReason.OldVersion) ? c with { Suspicion = mark } : c)] });
        }
        return diff with { Assets = assets };
    }

    /// <summary>O que mudou num asset do jogo atual para uma versão anterior, pelo endereço; nulo se ela não o guardou.</summary>
    private async Task<IReadOnlyDictionary<EntryPath, Change>?> HistoryAsync(GameSnapshot snapshot, string gamePath, CancellationToken cancellation)
    {
        var index = await vanilla.GetIndexAsync(cancellation);
        if (index.FilePathOf(gamePath) is not { } filePath || snapshot.Find(filePath) is not { } oldFile) return null;
        var key = $"jogo:{snapshot.Build.Id}:{gamePath.ToLowerInvariant()}";
        var history = await store.FindAsync(build.Id, key, differ.Version, cancellation);
        if (history is null)
        {
            var now = loader.Load((await vanilla.GetAsync(gamePath, cancellation))!);
            var before = loader.Load(oldFile);
            history = new ModDiff { ModId = key, Fingerprint = key, BuildId = build.Id, Assets = [differ.Compare(gamePath, AssetTreeReader.Read(now), AssetTreeReader.Read(before))] };
            now.ReleaseRows();
            before.ReleaseRows();
            await store.SaveAsync(history, differ.Version, cancellation);
        }
        return history.Assets[0].Kind == AssetDiffKind.Values ? history.Changes.ToDictionary(c => c.Path) : null;
    }
}

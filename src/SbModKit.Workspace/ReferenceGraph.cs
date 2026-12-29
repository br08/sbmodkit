using System.Collections.Concurrent;
using SbModKit.Cache;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Knowledge;
using SbModKit.Toolchain;

namespace SbModKit.Workspace;

/// <summary>
/// Quem cita quem em todas as tabelas do jogo (§6). Precisa de todas porque o gatilho de uma mudança
/// costuma estar numa tabela em que o mod não mexe. Montado uma vez por build, leva uns 15 segundos.
/// </summary>
public sealed class ReferenceGraph(GameBuild build, VanillaPaks vanilla, AssetLoader loader, CallerFinder finder, CallerStore store, Action<string> notify)
{
    /// <summary>As tabelas grandes ocupam centenas de MB cada; abrir todas de uma vez esgotaria a memória de um PC comum.</summary>
    private const int MaxOpenTables = 2;

    private readonly string _key = $"{build.ShortId}-{finder.Version}";

    public async Task<IReadOnlyList<RowCallers>> CallersOfAsync(IEnumerable<RowId> rows, CancellationToken cancellation = default)
    {
        await EnsureAsync(cancellation);
        return await store.FindAsync(_key, rows, cancellation);
    }

    public async Task EnsureAsync(CancellationToken cancellation = default)
    {
        if (await store.ContainsAsync(_key, cancellation)) return;
        notify(Tr("Mapping which game tables mention each other (only the first time with this build)…"));
        var index = await vanilla.GetIndexAsync(cancellation);
        var all = index.FindUnder(GamePath.TablesFolder);
        // Guarda todas, e não só as que citam outras: depois de uma atualização, é este o snapshot da versão antiga.
        await vanilla.EnsureAsync(all, cancellation);
        var tables = all.Where(t => finder.Knows(GamePath.ShortName(t))).ToList();
        var files = tables.Select(t => (Table: GamePath.ShortName(t), File: vanilla.LocalPath(index.FilePathOf(t)!)))
            .OrderByDescending(t => new FileInfo(Path.ChangeExtension(t.File, ".uexp")).Length);

        var found = new ConcurrentBag<IReadOnlyList<RowCallers>>();
        await Parallel.ForEachAsync(files, new ParallelOptions { MaxDegreeOfParallelism = MaxOpenTables, CancellationToken = cancellation }, (table, _) =>
        {
            if (AssetTreeReader.Read(loader.Load(table.File)).Table is { } rows) found.Add(finder.Find(table.Table, rows));
            return ValueTask.CompletedTask;
        });
        await store.SaveAsync(_key, found.SelectMany(f => f), cancellation);
    }
}

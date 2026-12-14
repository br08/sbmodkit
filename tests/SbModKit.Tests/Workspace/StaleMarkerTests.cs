using SbModKit.Cache;
using SbModKit.Core.Domain;
using SbModKit.Diff;
using SbModKit.Merge;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;
using SbModKit.Workspace;
using static SbModKit.Tests.Support.SyntheticTable;

namespace SbModKit.Tests.Workspace;

/// <summary>Uma atualização do jogo simulada com dois snapshots e tabelas sintéticas: o aceite da F7, sem precisar do jogo.</summary>
public sealed class StaleMarkerTests : IDisposable
{
    private const string FilePath = "SB/Content/Local/Data/EffectTable.uasset";

    private static readonly GameBuild Old = new(new string('a', 64), new DateTimeOffset(2025, 6, 1, 0, 0, 0, TimeSpan.Zero));
    private static readonly GameBuild Current = new(new string('b', 64), new DateTimeOffset(2025, 9, 12, 0, 0, 0, TimeSpan.Zero));

    /// <summary>A atualização mudou o dano de A, o JSON de B e criou a linha Nova.</summary>
    private static readonly (string, Cells)[] OldTable =
    [
        ("A", new Cells { ["Dano"] = 1.0, ["Nivel"] = 1 }), ("B", new Cells { ["Json"] = """[{"Alias":"X","T":1}]""" }), ("C", new Cells { ["Nivel"] = 3 }),
    ];

    private static readonly (string, Cells)[] CurrentTable =
    [
        ("A", new Cells { ["Dano"] = 2.0, ["Nivel"] = 1 }), ("B", new Cells { ["Json"] = """[{"Alias":"X","T":5},{"Alias":"Y"}]""" }), ("C", new Cells { ["Nivel"] = 3 }), ("Nova", new Cells { ["Nivel"] = 9 }),
    ];

    /// <summary>Feito sobre a tabela antiga; o autor só quis mudar o nível de C e o dano de C.</summary>
    private static readonly (string, Cells)[] ModTable = [.. OldTable[..2], ("C", new Cells { ["Nivel"] = 7, ["Dano"] = 4.0 })];

    private readonly TempDirectory _root = new(Path.GetTempPath(), "sbmodkit-atualizacao");
    private readonly SnapshotStore _snapshots;

    public StaleMarkerTests() => _snapshots = new SnapshotStore(_root.Combine("builds"));

    public void Dispose() => _root.Dispose();

    [Fact]
    public async Task Com_o_snapshot_antigo_o_que_so_desfaz_a_atualizacao_e_marcado()
    {
        AddSnapshot(Old, OldTable);

        var diff = await MarkAsync(publishedAt: null);

        Assert.Equal(
            ["A / Dano", "B / Json[Alias=X].T", "B / Json[Alias=Y]", "Nova"],
            diff.Changes.Where(c => c.Suspicion?.Reason == SuspicionReason.OldVersion).Select(Local).Order());
        Assert.Equal(["C / Dano", "C / Nivel"], diff.Changes.Where(c => c.Suspicion is null).Select(Local).Order());
        Assert.Contains("2025-06-01", diff.Changes.First(c => c.Suspicion is not null).Suspicion!.Detail);
    }

    [Fact]
    public async Task Sem_snapshot_so_a_linha_que_falta_e_marcada()
    {
        var diff = await MarkAsync(publishedAt: null);

        Assert.Equal(("Nova", SuspicionReason.MissingRow), diff.Changes.Where(c => c.Suspicion is not null).Select(c => (Local(c), c.Suspicion!.Reason)).Single());
    }

    [Fact]
    public async Task Snapshot_mais_novo_que_o_jogo_nao_conta()
    {
        AddSnapshot(Old with { CompiledAt = Current.CompiledAt.AddDays(30) }, OldTable);

        Assert.DoesNotContain((await MarkAsync(publishedAt: null)).Changes, c => c.Suspicion?.Reason == SuspicionReason.OldVersion);
    }

    [Fact]
    public async Task Num_merge_o_conflito_com_tabela_velha_sugere_o_outro_mod()
    {
        AddSnapshot(Old, OldTable);
        var old = await MarkAsync(publishedAt: null);
        (string, Cells)[] other = [("A", new Cells { ["Dano"] = 8.0, ["Nivel"] = 1 }), .. CurrentTable[1..]];

        var outcome = new ChangeMerger(new AssetDiffer(Trees.Rules)).Merge([new ModChanges("Antigo", [.. old.Changes]), new ModChanges("Novo", Compare(Read(CurrentTable), Read(other)))]);

        var conflict = Assert.Single(outcome.Conflicts);
        Assert.True(conflict.IsSuspect);
        Assert.Equal(["Novo"], conflict.Suggestion?.Mods);
    }

    [Fact]
    public async Task Palpite_pelo_tema_so_vale_para_mod_mais_antigo_que_o_jogo_e_sem_snapshot()
    {
        (string, Cells)[] Table(double level) => [.. Enumerable.Range(0, 30).Select(i => ($"P_Eve_{i}", new Cells { ["Dano"] = level })), ("M_Chefe_1", new Cells { ["Dano"] = level })];
        async Task<IEnumerable<string>> GuessesAsync(DateTimeOffset? date) =>
            (await MarkAsync(date, Table(1), Table(2))).Changes.Where(c => c.Suspicion?.Reason == SuspicionReason.OffTheme).Select(c => c.Path.Row!);

        Assert.Equal(["M_Chefe_1"], await GuessesAsync(Current.CompiledAt.AddDays(-10)));
        Assert.Empty(await GuessesAsync(Current.CompiledAt.AddDays(10)));
        Assert.Empty(await GuessesAsync(null));
        AddSnapshot(Old, Table(1));
        Assert.Empty(await GuessesAsync(Current.CompiledAt.AddDays(-10)));
    }

    private void AddSnapshot(GameBuild build, (string, Cells)[] table)
    {
        _snapshots.Register(build);
        Save(Path.Combine(_snapshots.DirectoryOf(build), "legacy", FilePath), table);
    }

    private Task<ModDiff> MarkAsync(DateTimeOffset? publishedAt) => MarkAsync(publishedAt, CurrentTable, ModTable);

    private async Task<ModDiff> MarkAsync(DateTimeOffset? publishedAt, (string, Cells)[] current, (string, Cells)[] mod)
    {
        AddSnapshot(Current, current);
        var chunk = new ContainerChunk("pakchunk0", "", ContainerChunk.ExportBundle, 1, 0, null, FilePath, []);
        // O asset já está na pasta do snapshot, então o retoc nunca é chamado.
        var vanilla = new VanillaPaks(retoc: null!, "", _snapshots.DirectoryOf(Current), _ => Task.FromResult<IPackageIndex>(new PackageIndex([chunk])));
        var differ = new AssetDiffer(Trees.Rules);
        var marker = new StaleMarker(Current, _snapshots, vanilla, Loader, differ, new DiffStore(new CacheDatabase(_root.Combine($"{Guid.NewGuid():N}.db"))));
        var package = new ModPackage
        {
            Id = "Mod_P", Name = "Mod_P", Folder = "", Kind = ModKind.Zen, Files = [], Fingerprint = "x",
            Archive = publishedAt is null ? null : new SourceArchive("Mod.zip", publishedAt, null),
        };
        var diff = new ModDiff { ModId = package.Id, Fingerprint = "x", BuildId = Current.Id, Assets = [Trees.DiffTables(Read(current), Read(mod))] };
        return await marker.MarkAsync(package, diff, TestContext.Current.CancellationToken);
    }

    private static string Local(Change change) => change.Path.Local["DataTable / ".Length..];
}

using SbModKit.Core.Values;
using SbModKit.Knowledge;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;
using SbModKit.Toolchain.Probes;

namespace SbModKit.Tests.Toolchain;

public class DependencyProbeTests(GameFixture game)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    [Trait("Categoria", "Integração")]
    public async Task Gera_a_tabela_do_jogo_sem_a_ultima_linha_da_cadeia_de_teste()
    {
        game.RequireGame();
        using var output = new TempDirectory(game.WorkDirectory, "dependencia");
        var probe = new DependencyProbe(game.Vanilla, game.Loader, game.Packager, game.WorkDirectory);

        var files = await probe.BuildAsync(output.Path, cancellation: Cancellation);

        Assert.Equal(3, files.Count);
        var utoc = files.Single(f => f.EndsWith(".utoc", StringComparison.Ordinal));
        Assert.True(await game.Retoc.VerifyAsync(utoc, Cancellation));
        var reread = await game.Extractor.ExtractAsync(utoc, Path.Combine(output.Path, "relido"), cancellation: Cancellation);
        var mod = Read(reread.Find(DependencyProbe.Table)!.UassetPath);
        var vanilla = Read(await game.RequireVanillaAsync(DependencyProbe.Table));

        // Sai só a última linha, e a penúltima termina a cadeia com o valor que a última tinha. O resto é o jogo.
        Assert.Equal(vanilla.RowNames.Where(r => r != DependencyProbe.RemovedRow), mod.RowNames);
        Assert.True(vanilla[DependencyProbe.RemovedRow]![DependencyProbe.Column]!.SameValue(mod[DependencyProbe.ChangedRow]![DependencyProbe.Column]));
        Assert.All(mod.RowNames.Where(r => r != DependencyProbe.ChangedRow), r => Assert.True(vanilla[r]!.SameValue(mod[r]), r));
    }

    [Fact]
    [Trait("Categoria", "Integração")]
    public async Task Desligar_o_grupo_da_mudanca_tambem_desfaz_a_linha_tirada()
    {
        var workspace = await game.OpenWorkspaceAsync();
        using var output = new TempDirectory(game.WorkDirectory, "dependencia");
        await workspace.BuildDependencyProbeAsync(output.Path, Cancellation);

        var mod = await workspace.FindModAsync(Path.Combine(output.Path, DependencyProbe.Folder, DependencyProbe.PackageName + ".utoc"), Cancellation);
        var groups = (await workspace.GroupAsync(mod, cancellation: Cancellation)).Groups;

        Assert.Equal([DependencyProbe.ChangedRow, "UITutorialTable: provável tabela velha"], groups.Select(g => g.Title));
        var (changed, stale) = (groups[0].Changes, groups[1].Changes);
        var resolver = new DependencyResolver(workspace.Knowledge.References);
        Assert.Empty(resolver.FindDependents([.. changed, .. stale], [], keepListsWhole: true));
        var dependent = Assert.Single(resolver.FindDependents(stale, changed, keepListsWhole: true));
        Assert.Same(Assert.Single(stale), dependent.Change);
        Assert.Equal("tira UITutorialTable/Test_Final, que volta a ser citada", dependent.Reason);
    }

    private TableTree Read(string uasset) => AssetTreeReader.Read(game.Loader.Load(uasset)).Table!;
}

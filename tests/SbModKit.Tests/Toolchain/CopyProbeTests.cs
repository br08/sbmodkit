using SbModKit.Core;
using SbModKit.Core.Values;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;
using SbModKit.Toolchain.Probes;

namespace SbModKit.Tests.Toolchain;

public class CopyProbeTests(GameFixture game)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public void As_duas_copias_usam_dicas_diferentes_das_do_teste_de_prioridade()
    {
        string[] tips = [CopyProbe.Container.TipKey, CopyProbe.Legacy.TipKey];

        Assert.Equal(2, tips.Distinct().Count());
        Assert.Empty(tips.Intersect(PriorityProbe.Candidates.Select(c => c.TipKey)));
    }

    [Fact]
    [Trait("Categoria", "Integração")]
    public async Task Gera_um_trio_com_uma_copia_no_ucas_e_outra_no_pak()
    {
        game.RequireGame();
        using var output = new TempDirectory(game.WorkDirectory, "copias");
        var probe = new CopyProbe(game.Vanilla, game.Loader, game.Packager, game.Repak, game.WorkDirectory);

        var files = await probe.BuildAsync(output.Path, Cancellation);

        Assert.Equal(3, files.Count);
        Assert.All(files, f => Assert.True(File.Exists(f)));
        var utoc = files.Single(f => f.EndsWith(".utoc", StringComparison.Ordinal));
        Assert.True(await game.Retoc.VerifyAsync(utoc, Cancellation));

        // Cada cópia, lida de novo pelas ferramentas, tem a sua dica em todas as linhas.
        var container = await game.Extractor.ExtractAsync(utoc, Path.Combine(output.Path, "ucas"), cancellation: Cancellation);
        AssertSingleTip(container.Find(LoadingTips.Table)!.UassetPath, CopyProbe.Container.TipKey);
        var pak = Path.Combine(output.Path, "pak");
        await game.Repak.UnpackAsync(Path.ChangeExtension(utoc, ".pak"), pak, cancellation: Cancellation);
        AssertSingleTip(Path.Combine(pak, GamePath.ToFilePath(LoadingTips.Table)), CopyProbe.Legacy.TipKey);
    }

    [Fact]
    [Trait("Categoria", "Integração")]
    public async Task O_SBModKit_le_a_copia_do_ucas_e_ignora_a_do_pak()
    {
        var workspace = await game.OpenWorkspaceAsync();
        using var output = new TempDirectory(game.WorkDirectory, "copias");
        await workspace.BuildCopyProbeAsync(output.Path, Cancellation);

        var mod = await workspace.FindModAsync(Path.Combine(output.Path, CopyProbe.Folder), Cancellation);
        var changes = (await workspace.Differ.DiffAsync(mod, cancellation: Cancellation)).Changes;

        Assert.Equal(LoadingTips.Table, Assert.Single(mod.Assets).GamePath);
        Assert.NotEmpty(changes);
        Assert.All(changes, c => Assert.Equal(CopyProbe.Container.TipKey, Assert.IsType<ScalarNode>(c.Value).Text));
    }

    private void AssertSingleTip(string uasset, string tip)
    {
        var (rows, withTip) = LoadingTips.Count(game.Loader, uasset, tip);
        Assert.True(rows > 0);
        Assert.Equal(rows, withTip);
    }
}

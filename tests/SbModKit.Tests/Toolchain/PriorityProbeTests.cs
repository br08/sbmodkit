using SbModKit.Tests.Support;
using SbModKit.Toolchain;
using SbModKit.Toolchain.Probes;

namespace SbModKit.Tests.Toolchain;

public class PriorityProbeTests(GameFixture game)
{
    [Fact]
    public void Cada_regra_de_prioridade_tem_um_vencedor_diferente()
    {
        var paths = PriorityProbe.Candidates.Select(c => (Path: $"{c.Folder}/{c.PackageName}", c.PackageName, c.TipKey)).ToList();
        string[] winners =
        [
            paths.MinBy(p => p.Path, StringComparer.OrdinalIgnoreCase).TipKey,
            paths.MaxBy(p => p.Path, StringComparer.OrdinalIgnoreCase).TipKey,
            paths.MinBy(p => p.PackageName, StringComparer.OrdinalIgnoreCase).TipKey,
            paths.MaxBy(p => p.PackageName, StringComparer.OrdinalIgnoreCase).TipKey,
        ];

        Assert.Equal(PriorityProbe.Candidates.Select(c => c.TipKey), winners);
    }

    [Fact]
    [Trait("Categoria", "Integração")]
    public async Task Gera_quatro_paks_verificados_fora_da_pasta_do_jogo()
    {
        game.RequireGame();
        using var output = new TempDirectory(game.WorkDirectory, "prioridade");
        var probe = new PriorityProbe(game.Vanilla, game.Loader, game.Packager, game.WorkDirectory);

        var files = await probe.BuildAsync(output.Path, TestContext.Current.CancellationToken);

        Assert.Equal(12, files.Count);
        Assert.All(files, f => Assert.True(File.Exists(f)));
        foreach (var utoc in files.Where(f => f.EndsWith(".utoc", StringComparison.Ordinal)))
        {
            Assert.True(await game.Retoc.VerifyAsync(utoc, TestContext.Current.CancellationToken));
        }
    }
}

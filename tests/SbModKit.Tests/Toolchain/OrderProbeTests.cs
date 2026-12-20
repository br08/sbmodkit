using System.Text.RegularExpressions;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;
using SbModKit.Toolchain.Probes;

namespace SbModKit.Tests.Toolchain;

public class OrderProbeTests(GameFixture game)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public void Cada_pak_tem_um_nome_e_um_numero_so_dele()
    {
        var candidates = OrderProbe.Cases.SelectMany(c => c.Candidates.Select(p => (p.File, p.Name, Mark: c.MarkOf(p)))).ToList();

        // Dois containers de mesmo nome poderiam se confundir no jogo.
        Assert.Equal(candidates.Count, candidates.Select(c => c.Name.ToUpperInvariant()).Distinct().Count());
        Assert.Equal(candidates.Count, candidates.Select(c => c.Mark).Distinct().Count());
        Assert.All(candidates, c => Assert.Matches("^(~mods|LogicMods)/SBModKit_Ordem/", c.File));
        Assert.Equal(OrderProbe.MenuText.Length, OrderProbe.FirstText.Length);
        Assert.Equal(OrderProbe.MenuText.Length, OrderProbe.LastText.Length);
    }

    /// <summary>O controle é o que o teste 1 já mostrou: se ele não der o esperado, os outros não valem.</summary>
    [Fact]
    public void O_controle_repete_o_teste_1()
    {
        var control = OrderProbe.Cases[0];
        var mods = control.Candidates.Select(c => new ModPackage
        {
            Id = c.File["~mods/".Length..], Name = c.Name, Folder = "", Kind = ModKind.Zen, Files = [], Fingerprint = c.File, Assets = [new ProvidedAsset(control.Asset, control.Asset, 1, "", true, 0, false)],
        }).ToList();

        Assert.Same(mods[0], LoadOrder.Of(mods, [control.Asset]).Winner);
    }

    [Fact]
    [Trait("Categoria", "Integração")]
    public async Task Gera_a_pasta_pronta_para_copiar_com_os_paks_conferidos_e_o_script()
    {
        var workspace = await game.OpenWorkspaceAsync();
        using var output = new TempDirectory(game.WorkDirectory, "ordem");

        var files = await workspace.BuildOrderProbeAsync(output.Path, Cancellation);

        Assert.All(files, f => Assert.True(File.Exists(f)));
        var layout = new GameLayout(output.Path);
        foreach (var test in OrderProbe.Cases)
        {
            foreach (var candidate in test.Candidates)
            {
                var pak = Path.Combine(layout.Paks, candidate.File.Replace('/', Path.DirectorySeparatorChar) + ".pak");
                var isContainer = candidate.Content == OrderContent.Container;
                Assert.True(File.Exists(pak), pak);
                Assert.Equal(isContainer, File.Exists(Path.ChangeExtension(pak, null) + ".utoc"));
                Assert.Equal(isContainer, File.Exists(Path.ChangeExtension(pak, null) + ".ucas"));
            }
        }
        // Lidos pela varredura, com o nome final, os dois paks de um caso trazem o mesmo arquivo, com outro conteúdo.
        var accent = OrderProbe.Cases.Single(c => c.Id == "05");
        var mods = new List<ModPackage>();
        foreach (var candidate in accent.Candidates) mods.Add(await workspace.FindModAsync(Path.Combine(layout.Paks, candidate.File.Replace('/', Path.DirectorySeparatorChar) + ".utoc"), Cancellation));
        Assert.All(mods, m => Assert.Equal(accent.Asset, Assert.Single(m.Assets).GamePath));
        Assert.Equal(2, mods.Select(m => m.Assets[0].ContentHash).Distinct().Count());

        var script = await File.ReadAllTextAsync(files.Single(f => f.EndsWith(".lua", StringComparison.Ordinal)), Cancellation);
        Assert.DoesNotContain("CASOS", script);
        // Todos menos o dos textos, que se vê no menu.
        Assert.Equal(OrderProbe.Cases.Count - 1, Regex.Count(script, "question = "));
        Assert.All(OrderProbe.Cases.Where(c => c.Candidates[0].Content != OrderContent.Texts).SelectMany(c => c.Candidates, (c, p) => $"[{c.MarkOf(p)}] = {{ file = \"{p.File}\""), line => Assert.Contains(line, script));
    }
}

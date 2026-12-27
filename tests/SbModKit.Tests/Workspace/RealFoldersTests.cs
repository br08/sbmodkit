using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;

namespace SbModKit.Tests.Workspace;

/// <summary>As pastas com o nome dos mods sobre a instalação de verdade. Só lê: nenhum plano é executado.</summary>
[Collection(GameCollection.Name)]
[Trait("Categoria", "Integração")]
public class RealFoldersTests(GameFixture fixture)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>
    /// Os nomes que os testes usam não vêm da internet, e quase todo mod teria só o do arquivo. Aqui cada um ganha um nome
    /// com o que o Windows não aceita numa pasta, para todas terem de mudar.
    /// </summary>
    [Fact]
    public async Task O_plano_leva_todo_mod_para_a_pasta_com_o_nome_dele_sem_perder_nem_juntar_arquivos()
    {
        var workspace = await fixture.OpenWorkspaceAsync();
        var mods = (await workspace.ScanAsync(cancellation: Cancellation)).Mods.Select(m => m with { CustomName = $"Mod: \"{m.Name}\"?" }).ToList();
        var layout = workspace.Game;

        var plan = new Installer(layout, FileHasher.Instance, Path.Combine(fixture.WorkDirectory, "registros-vazios")).PlanFolders(mods);

        var moves = plan.Moves.ToList();
        Assert.True(moves.Count > 100);
        Assert.All(moves, m => Assert.Equal(Path.GetFileName(m.Source), Path.GetFileName(m.Target)));
        Assert.All(moves, m => Assert.True(File.Exists(m.Source)));
        // Cada um fica na raiz em que estava: ligado continua ligado, e desligado, desligado.
        Assert.All(moves, m => Assert.Equal(GameLayout.IsIn(layout.Mods, Path.GetDirectoryName(m.Source)!), GameLayout.IsIn(layout.Mods, Path.GetDirectoryName(m.Target)!)));
        var gone = moves.Select(m => m.Source).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var staying = new[] { layout.Mods, layout.DisabledMods }.Where(Directory.Exists).SelectMany(f => Directory.EnumerateFiles(f, "*", SearchOption.AllDirectories)).Where(f => !gone.Contains(f)).ToList();
        var after = staying.Concat(moves.Select(m => m.Target)).ToList();
        Assert.Equal(after.Count, after.Distinct(StringComparer.OrdinalIgnoreCase).Count());

        var targets = moves.ToDictionary(m => m.Source, m => m.Target, StringComparer.OrdinalIgnoreCase);
        foreach (var mod in mods.Where(Installer.IsInOtherFolder))
        {
            var folder = Assert.Single(mod.Files.Where(targets.ContainsKey).Select(f => Path.GetDirectoryName(targets[f])!).Distinct(StringComparer.OrdinalIgnoreCase));
            Assert.Contains(folder.Split('\\', '/'), p => p.StartsWith($"Mod_ _{mod.Name}__", StringComparison.OrdinalIgnoreCase));
        }
    }
}

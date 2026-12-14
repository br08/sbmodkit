using System.Diagnostics;
using SbModKit.Core.Domain;
using SbModKit.Tests.Support;

namespace SbModKit.Tests.Workspace;

/// <summary>Critérios de aceite da F2, com os mods reais.</summary>
[Trait("Categoria", "Integração")]
public class ModDifferTests(GameFixture fixture)
{
    private const string AllInOne = "Modified Execution Damage/Eve-All-in-One-Mod_P";

    [Fact]
    public async Task Uncapped_lista_apenas_as_linhas_alteradas()
    {
        var diff = await DiffAsync("Uncapped Weapon Scaling/uncapped_weapon_scaling_P");

        var table = Assert.Single(diff.Assets);
        Assert.Equal("/Game/Local/Data/CharacterLevelTable", table.GamePath);
        Assert.Equal(50, table.Changes.Count);
        Assert.All(table.Changes, c => Assert.Equal(ChangeKind.Modified, c.Kind));
        Assert.Equal(25, table.Changes.Select(c => c.Path.Row).Distinct().Count());
        Assert.All(table.Changes, c => Assert.StartsWith("BaseGrowth_Weapon_", c.Path.Row));
    }

    [Fact]
    public async Task All_in_One_mostra_as_linhas_da_troca_de_traje_como_novas()
    {
        var diff = await DiffAsync(AllInOne);
        var rows = diff.Changes.Where(c => c.Path.Asset == "/Game/Local/Data/EffectTable" && c.Path.Field.IsEmpty).ToList();

        string[] expected =
        [
            "BreakFX", "Broken_Dispel", "BrokenShield", "Delay_Broken_Dispel", "P_Eve_BrokenNanoSuit",
            "RestoreNanoSuit", "RestoreNanoSuit_Condition", "RestoreNanoSuit_PMK2_Condition", "RestoreNanoSuit_ProtectionMK2",
        ];
        Assert.Equal(expected.Order(), rows.Where(c => c.Kind == ChangeKind.Added).Select(c => c.Path.Row!).Order());
        // As linhas que faltam no mod são de uma atualização do jogo posterior a ele.
        var missing = rows.Where(c => c.Kind == ChangeKind.Removed).ToList();
        Assert.Equal(3, missing.Count);
        Assert.All(missing, c => Assert.Equal(SuspicionReason.MissingRow, c.Suspicion?.Reason));
        Assert.Contains(diff.Changes, c => c.Path.Row == "SkillDamage_EveLink" && c.Path.Field.ToString() == "CalculationMultipleValue");
    }

    [Fact]
    public async Task Diff_da_EffectTable_cumpre_os_tempos_do_plano()
    {
        var cancellation = TestContext.Current.CancellationToken;
        var workspace = await RequireAsync(AllInOne);
        var mod = await workspace.FindModAsync(AllInOne, cancellation);

        var clock = Stopwatch.StartNew();
        var computed = await workspace.Differ.DiffAsync(mod, refresh: true, cancellation);
        var cold = clock.Elapsed;
        clock.Restart();
        var cached = await workspace.Differ.DiffAsync(mod, refresh: false, cancellation);
        var warm = clock.Elapsed;

        Assert.Equal(computed.Changes.Select(c => c.ToString()), cached.Changes.Select(c => c.ToString()));
        Assert.True(cold < TimeSpan.FromSeconds(30), $"Frio: {cold}");
        Assert.True(warm < TimeSpan.FromSeconds(2), $"Em cache: {warm}");
    }

    private async Task<SbModKit.Workspace.SbWorkspace> RequireAsync(string mod)
    {
        fixture.RequireMod(mod + ".utoc");
        return await fixture.OpenWorkspaceAsync();
    }

    private async Task<ModDiff> DiffAsync(string mod)
    {
        var cancellation = TestContext.Current.CancellationToken;
        var workspace = await RequireAsync(mod);
        return await workspace.Differ.DiffAsync(await workspace.FindModAsync(mod, cancellation), cancellation: cancellation);
    }
}

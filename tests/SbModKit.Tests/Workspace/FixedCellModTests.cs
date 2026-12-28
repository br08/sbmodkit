using SbModKit.Core.Domain;
using SbModKit.Core.Values;
using SbModKit.Diff;
using SbModKit.Edit;
using SbModKit.Knowledge.Grouping;
using SbModKit.Merge;
using SbModKit.Tests.Support;
using SbModKit.Workspace;

namespace SbModKit.Tests.Workspace;

/// <summary>As 4 células malformadas que existem em mods de verdade, no Modified Execution Damage e no All-in-One.</summary>
[Collection(GameCollection.Name)]
[Trait("Categoria", "Integração")]
public class FixedCellModTests(GameFixture fixture)
{
    private const string Med = "Modified Execution Damage/Modified Execution Damage_P";
    private const string AllInOne = "Modified Execution Damage/Eve-All-in-One-Mod_P";
    private const string Skills = "/Game/Local/Data/SkillResultTable";
    private const string Light = "P_Eve_Sword_JustEvade_LightAttackCombo1_1_Hit1";
    private const string Strong = "P_Eve_Sword_JustEvade_StrongAttackCombo1_1_Hit1";
    private const string Burst = "P_Eve_Sword_Burst_MassiveAttack2_1_Hit5";

    /// <summary>As células como foram digitadas para o teste 6 no jogo, que mostrou que assim elas valem (docs/TESTES_NO_JOGO.md).</summary>
    private static readonly string[] TestedInGame =
    [
        """SkillResultTable/P_Eve_Sword_JustEvade_LightAttackCombo1_1_Hit1/ResultTargetCommonEffect=[{"Alias":"SkillDamage_Eve"}, {"Alias":"P_Eve_SkillTree_JustParry_StaminaDamage", "CalculationValue":-10}]""",
        """SkillResultTable/P_Eve_Sword_JustEvade_StrongAttackCombo1_1_Hit1/ResultTargetCommonEffect=[{"Alias":"SkillDamage_Eve"}, {"Alias":"P_Eve_SkillTree_JustParry_StaminaDamage", "CalculationValue":-10}]""",
        """SkillResultTable/P_Eve_Sword_Beta_SwordAura1_Projectile2_Hit1/ResultTargetCommonEffect=[{"Alias":"DisableDeadSkill_Lurker"}, {"Alias":"SkillDamage_EveRange"}, {"Alias":"Check_Dialogue"}, {"Alias":"P_Eve_SkillTree_SwordAura_StaminaDamage", "CalculationValue":-2}]""",
        """SkillResultTable/P_Eve_Sword_Burst_MassiveAttack2_1_Hit5/ResultTargetCommonEffect=[{"Alias":"DisableDeadSkill_Lurker"}, {"Alias":"SkillDamage_Eve"}, {"Alias":"P_Eve_SkillTree_MassiveAttack_ShieldDamage", "CalculationValue":-100}, {"Alias":"P_Eve_SkillTree_MassiveAttack_StaminaDamage", "CalculationValue":-2}]""",
    ];

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task O_conserto_sai_igual_byte_a_byte_ao_pacote_testado_no_jogo()
    {
        var mod = await fixture.RequireModAsync(Med);
        var workspace = await fixture.OpenWorkspaceAsync();
        var typed = await workspace.PlanEditAsync(mod, new EditRequest { Set = TestedInGame, KeepBrokenJson = true }, Cancellation);
        var tested = await workspace.BuildEditAsync(typed, "TesteConserto", cancellation: Cancellation);

        var plan = await workspace.PlanEditAsync(mod, new EditRequest(), Cancellation);
        var built = await workspace.BuildEditAsync(plan, "TesteConserto", cancellation: Cancellation);

        Assert.Equal(tested.Manifest.Outputs, built.Manifest.Outputs);
        Assert.Equal(TestedInGame, plan.FixedCells.Select(f => $"SkillResultTable/{f.Path.Row}/{f.Path.Field}={f.Text}"));
        Assert.Empty(built.Manifest.Decisions);
        Assert.Equal(plan.FixedCells.Select(f => new ManifestFix(f.Path, mod.Id)), built.Manifest.FixedCells);
        Assert.False(built.Manifest.KeepBrokenJson);
        // Digitada inteira, vale a célula digitada, e não o conserto.
        Assert.Empty((await workspace.PlanEditAsync(mod, new EditRequest { Set = TestedInGame }, Cancellation)).FixedCells);
    }

    [Fact]
    public async Task Sem_o_conserto_as_celulas_vao_como_estao_no_mod()
    {
        var mod = await fixture.RequireModAsync(Med);
        var workspace = await fixture.OpenWorkspaceAsync();
        var diff = await workspace.Differ.DiffAsync(mod, cancellation: Cancellation);

        // Como na janela: o que se desliga é a mudança da célula consertada, e ela tira a célula inteira.
        var off = Assert.Single(diff.Changes, c => c.Path.Row == Light);
        var plan = await workspace.PlanEditAsync(mod, new EditRequest { Off = [off.Id], KeepBrokenJson = true }, Cancellation);
        var built = await workspace.BuildEditAsync(plan, "TesteComoEsta", cancellation: Cancellation);

        Assert.Empty(plan.FixedCells);
        // A desligada fica como no jogo, e não há o que avisar sobre ela.
        Assert.Equal(diff.FixedCells.Where(f => f.Path.Row != Light).Select(ChangeText.NotFixed), plan.Warnings);
        Assert.True(built.Manifest.KeepBrokenJson);
        Assert.Empty(built.Manifest.FixedCells);
        var result = await ReadAsync(workspace, built);
        Assert.DoesNotContain(result.Changes, c => c.Path.Row == Light);
        // O pacote continua com as outras três malformadas, letra por letra.
        Assert.Equal(diff.FixedCells.Where(f => f.Path.Row != Light).Select(f => (f.Path, f.Original)), result.FixedCells.Select(f => (f.Path, f.Original)));

        // Refeito, ele respeita a mesma escolha, e a célula desligada continua desligada.
        var rebase = await workspace.PlanRebaseAsync(built.Directory, cancellation: Cancellation);
        Assert.True(rebase.Edit!.KeepBrokenJson);
        Assert.Empty(rebase.Unused);
        Assert.Equal(plan.Off.Select(c => c.Path), rebase.Edit.Off.Select(c => c.Path));
        Assert.Equal(plan.Accepted.Select(c => c.Path), rebase.Edit.Accepted.Select(c => c.Path));
    }

    /// <summary>
    /// O usuário escolhe pelo que o diff mostra. Sem o conserto, a célula é uma mudança só, e o grupo que tinha uma das
    /// partes dela não pode sumir nem empurrar os números dos seguintes.
    /// </summary>
    [Fact]
    public async Task Sem_o_conserto_os_grupos_continuam_com_os_numeros_do_diff()
    {
        var mod = await fixture.RequireModAsync(AllInOne);
        var workspace = await fixture.OpenWorkspaceAsync();
        var groups = (await workspace.GroupAsync(mod, cancellation: Cancellation)).Groups;
        var shields = groups.IndexOf(groups.Pick("Dano das habilidades em escudos"));
        Assert.True(shields < groups.Count - 1);

        var plan = await workspace.PlanEditAsync(mod, new EditRequest { Off = [$"{shields + 1}"], KeepBrokenJson = true }, Cancellation);

        Assert.Equal(groups.Select(g => g.Title), plan.Groups.Select(g => g.Title));
        var off = Assert.Single(plan.Off);
        Assert.Equal((Burst, "ResultTargetCommonEffect"), (off.Path.Row, off.Path.Field.ToString()));
        Assert.Contains(off, plan.Groups[shields].Changes);
        Assert.Equal(plan.Diff.Changes.Where(c => c != off), plan.Accepted);
    }

    [Fact]
    public async Task Sem_o_conserto_nao_da_para_trocar_um_valor_dentro_da_celula()
    {
        var mod = await fixture.RequireModAsync(Med);
        var workspace = await fixture.OpenWorkspaceAsync();
        var shield = Assert.Single((await workspace.Differ.DiffAsync(mod, cancellation: Cancellation)).Changes, c => c.Path.Row == Burst && c.Kind == ChangeKind.Modified);
        var request = new EditRequest { Set = [$"{shield.Id}=-150"] };

        var fixedPlan = await workspace.PlanEditAsync(mod, request, Cancellation);
        Assert.Equal("-150", Assert.Single(fixedPlan.Accepted, c => c.Path.Equals(shield.Path)).Value!.ToDisplay());

        // O código é um dos que o diff mostra: a recusa tem de dizer o motivo, e não que ele não existe.
        var error = await Assert.ThrowsAsync<EditException>(() => workspace.PlanEditAsync(mod, request with { KeepBrokenJson = true }, Cancellation));
        Assert.StartsWith($"{ChangeText.Address(shield.Path)}: a célula vai como está no mod", error.Message);
    }

    [Fact]
    public async Task No_merge_as_celulas_consertadas_se_juntam_elemento_a_elemento()
    {
        var workspace = await fixture.OpenWorkspaceAsync();
        ModPackage[] mods = [await fixture.RequireModAsync(Med), await fixture.RequireModAsync(AllInOne)];

        var plan = await workspace.PlanMergeAsync(new MergeRequest { Mods = mods }, Cancellation);

        Assert.Equal([4, 4], mods.Select(m => plan.FixedCells.Count(f => f.Mod == m.Id)));
        var conflict = Assert.Single(plan.Outcome.Conflicts, c => c.Path.Row == Strong);
        Assert.Equal("ResultTargetCommonEffect[Alias=P_Eve_SkillTree_JustParry_StaminaDamage].CalculationValue", conflict.Path.Field.ToString());
        Assert.Equal(["-10", "-2"], conflict.Sides.Select(s => s.Value!.ToDisplay()));
        Assert.Equal(2, Assert.Single(plan.Outcome.Accepted, a => a.Change.Path.Row == Light).Mods.Count);

        // Com a chave desligada, sem ler os mods de novo, a disputa é entre as células inteiras.
        var broken = workspace.ReplanMerge(plan, [], keepBrokenJson: true);
        Assert.Empty(broken.FixedCells);
        Assert.Equal(8, broken.Warnings.Count(w => w.Contains("a célula não foi consertada")));
        Assert.Equal("ResultTargetCommonEffect", Assert.Single(broken.Outcome.Conflicts, c => c.Path.Row == Strong).Path.Field.ToString());
        Assert.Equal(plan.Outcome.Conflicts.Select(c => c.Id), workspace.ReplanMerge(broken, [], keepBrokenJson: false).Outcome.Conflicts.Select(c => c.Id));

        var choices = plan.Outcome.Conflicts.ToDictionary(c => c.Id, _ => Choice.Of(mods[1].Id));
        var built = await workspace.BuildMergeAsync(await workspace.FinishMergeAsync(plan, choices, Cancellation), "TesteConsertoMerge", cancellation: Cancellation);
        var result = await ReadAsync(workspace, built);

        Assert.Empty(result.FixedCells);
        Assert.Equal("""{Alias: "P_Eve_SkillTree_JustParry_StaminaDamage", CalculationValue: -2}""", Assert.Single(result.Changes, c => c.Path.Row == Strong).Value!.ToDisplay());
        Assert.Equal(8, built.Manifest.FixedCells.Count);
    }

    /// <summary>
    /// Antes do conserto, uma célula malformada era uma mudança só, e é assim que um pacote antigo diz que ela foi
    /// desligada. Hoje ela aparece em partes, e nenhuma pode voltar.
    /// </summary>
    [Fact]
    public async Task Pacote_antigo_e_refeito_com_a_celula_ainda_desligada()
    {
        var mod = await fixture.RequireModAsync(Med);
        var workspace = await fixture.OpenWorkspaceAsync();
        var built = await workspace.BuildEditAsync(await workspace.PlanEditAsync(mod, new EditRequest(), Cancellation), "TesteAntigo", cancellation: Cancellation);
        var cell = new EntryPath(Skills, EntryPath.TableExport, Light, ValuePath.Parse("ResultTargetCommonEffect"));
        var gone = new EntryPath(Skills, EntryPath.TableExport, "LinhaQueSumiu", ValuePath.Parse("ResultTargetCommonEffect"));
        (built.Manifest with { Decisions = [new Decision(cell, DecisionKind.Off, mod.Id), new Decision(gone, DecisionKind.Off, mod.Id)], FixedCells = [] }).Save(Path.Combine(built.Directory, BuildManifest.FileName));

        var rebase = await workspace.PlanRebaseAsync(built.Directory, cancellation: Cancellation);

        Assert.Equal(Light, Assert.Single(rebase.Edit!.Off).Path.Row);
        Assert.DoesNotContain(rebase.Edit.Accepted, c => c.Path.Row == Light);
        Assert.Equal(gone, Assert.Single(rebase.Unused).Path);
        Assert.Equal(3, rebase.Edit.FixedCells.Count);
    }

    private static async Task<ModDiff> ReadAsync(SbWorkspace workspace, BuiltPackage built) =>
        await workspace.Differ.DiffAsync(await workspace.FindModAsync(built.Directory, Cancellation), cancellation: Cancellation);
}

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using SbModKit.App.ViewModels;
using SbModKit.App.Views;
using SbModKit.Core.Domain;
using SbModKit.Merge;
using SbModKit.Workspace;

namespace SbModKit.Tests.Interface;

/// <summary>As células malformadas aparecem consertadas antes de gerar, e a chave as deixa como estão no mod.</summary>
public class FixedCellsScreenTests
{
    private const string Aio = "Eve-All-in-One-Mod/Eve-All-in-One-Mod_P";
    private const string Med = "Modified Execution Damage/Modified Execution Damage_P";

    private static readonly (Change Change, FixedCell Cell) Light = Samples.Fix("P_Eve_Sword_JustEvade_LightAttackCombo1_1_Hit1", -10);
    private static readonly (Change Change, FixedCell Cell) Strong = Samples.Fix("P_Eve_Sword_JustEvade_StrongAttackCombo1_1_Hit1", -10);
    private static readonly Change Execution = Samples.Set(Samples.Skills, "P_Eve_Sword_Execution1_Hit1", "ResultTargetCommonEffect[Alias=SkillDamage_Eve].CalculationValue", 100, 150);

    private static FakeKit Kit()
    {
        var kit = new FakeKit();
        var med = Samples.Mod(Med, Samples.Skills);
        kit.Mods.AddRange([Samples.Mod(Aio, Samples.Effects, Samples.Skills), med]);
        var grouped = Samples.Diff(med, Samples.Group("Dano de equilíbrio das habilidades", Light.Change, Strong.Change), Samples.Group("Dano das execuções", Execution));
        kit.Diffs[Med] = grouped with { Diff = Samples.WithFixes(grouped.Diff, Light.Cell, Strong.Cell) };
        kit.Plan = request =>
        {
            var plan = Samples.Plan(request, [new MergedChange(Execution, [Aio])]);
            return plan with { Diffs = [.. plan.Diffs.Select(d => Samples.WithFixes(d, d.ModId == Aio ? [Light.Cell] : [Light.Cell, Strong.Cell]))] };
        };
        return kit;
    }

    private static async Task<(ShellViewModel Shell, ModDetailViewModel Detail, FakeKit Kit)> OpenAsync()
    {
        var kit = Kit();
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        await shell.StartAsync();
        var mods = (ModsViewModel)shell.Page!;
        mods.Selected = mods.Items.Single(i => i.Mod.Id == Med);
        await Task.Yield();
        return (shell, mods.Detail!, kit);
    }

    [Fact]
    public async Task Da_para_gerar_o_mod_so_com_o_conserto()
    {
        var (shell, detail, kit) = await OpenAsync();
        Assert.Equal("2 células consertadas", detail.Fixes!.Title);
        Assert.Contains("saem numa lista só", detail.Fixes.Text);
        Assert.Equal(new FixedCellItem("SkillResultTable / P_Eve_Sword_JustEvade_LightAttackCombo1_1_Hit1 / ResultTargetCommonEffect", Light.Cell.Text), detail.Fixes.Cells[0]);
        Assert.Equal("3 mudanças ligadas, 2 células consertadas", detail.Summary);
        Assert.False(detail.HasEdits);
        Assert.False(detail.UndoAllCommand.CanExecute(null));

        await detail.GenerateCommand.ExecuteAsync(null);

        var request = Assert.Single(kit.Edits).Request;
        Assert.Empty(request.Off);
        Assert.Empty(request.Set);
        Assert.False(request.KeepBrokenJson);
        Assert.NotNull(shell.Dialog);
    }

    [Fact]
    public async Task Com_a_chave_desligada_as_celulas_vao_como_estao()
    {
        var (_, detail, kit) = await OpenAsync();

        detail.Fixes!.IsOn = false;

        Assert.Equal("2 células malformadas", detail.Fixes.Title);
        Assert.Contains("fica como está no mod", detail.Fixes.Text);
        Assert.Equal([Light.Cell.Original, Strong.Cell.Original], detail.Fixes.Cells.Select(c => c.Text));
        Assert.Equal("3 mudanças ligadas", detail.Summary);
        // Seria o próprio mod, sem nada de diferente.
        Assert.False(detail.GenerateCommand.CanExecute(null));
        Assert.True(detail.UndoAllCommand.CanExecute(null));

        detail.Groups[1].IsOn = false;
        await detail.GenerateCommand.ExecuteAsync(null);
        Assert.True(Assert.Single(kit.Edits).Request.KeepBrokenJson);

        detail.UndoAllCommand.Execute(null);
        Assert.True(detail.Fixes.IsOn);
        Assert.True(detail.Groups[1].IsOn);
    }

    [Fact]
    public async Task Mod_sem_celula_malformada_nao_mostra_o_cartao()
    {
        var kit = Kit();
        kit.Diffs[Aio] = Samples.Diff(kit.Mods[0], Samples.Group("Dano das execuções", Execution));
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        await shell.StartAsync();
        var mods = (ModsViewModel)shell.Page!;
        mods.Selected = mods.Items.Single(i => i.Mod.Id == Aio);
        await Task.Yield();

        Assert.Null(mods.Detail!.Fixes);
        Assert.False(mods.Detail.GenerateCommand.CanExecute(null));
    }

    [Fact]
    public async Task No_merge_a_chave_compara_de_novo_e_vale_para_todos_os_mods()
    {
        var (shell, merge, _) = await CompareAsync(Kit());
        Assert.Equal(3, merge.Fixes!.Cells.Count);
        Assert.StartsWith("Eve-All-in-One-Mod_P: SkillResultTable / ", merge.Fixes.Cells[0].Address);

        merge.Fixes.IsOn = false;
        await Task.Yield();

        Assert.Equal("3 células malformadas", merge.Fixes.Title);
        await merge.GenerateCommand.ExecuteAsync(null);
        Assert.NotNull(shell.Dialog);
    }

    [Fact]
    public async Task O_pacote_do_merge_sai_com_a_escolha_da_chave()
    {
        var kit = Kit();
        var (_, merge, _) = await CompareAsync(kit);

        await merge.GenerateCommand.ExecuteAsync(null);
        merge.Fixes!.IsOn = false;
        await Task.Yield();
        await merge.GenerateCommand.ExecuteAsync(null);

        Assert.Equal([false, true], kit.Merges.Select(m => m.Plan.Request.KeepBrokenJson));
    }

    private static async Task<(ShellViewModel Shell, MergeViewModel Merge, FakeKit Kit)> CompareAsync(FakeKit kit)
    {
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        await shell.StartAsync();
        var merge = shell.Pages.OfType<MergeViewModel>().Single();
        shell.Page = merge;
        await merge.StartAsync(kit.Mods);
        return (shell, merge, kit);
    }

    [AvaloniaFact]
    public async Task As_telas_mostram_cada_celula_e_a_chave_responde_ao_clique()
    {
        var kit = Kit();
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        using var screen = new Screen(shell);
        await shell.StartAsync();
        var mods = (ModsViewModel)shell.Page!;
        mods.Selected = mods.Items.Single(i => i.Mod.Id == Med);
        await Task.Yield();
        screen.Pump();
        // Começa recolhido; aberto, mostra cada célula em árvore.
        Assert.Empty(screen.All<OutlineView>());
        screen.Find<Expander>(e => e.Header is "Ver cada célula").IsExpanded = true;
        screen.Pump();
        Assert.Contains(screen.All<Control>(), c => c.DataContext is OutlineRow { Node: { Key: "Alias", Value: "P_Eve_SkillTree_JustParry_StaminaDamage" } });
        screen.Save("9-celulas-consertadas");

        screen.Click(screen.Find<ToggleSwitch>(t => AutomationProperties.GetName(t) == "Consertar as células malformadas"));
        Assert.False(mods.Detail!.Fixes!.IsOn);
        Assert.Contains(screen.All<SelectableTextBlock>(), t => t.Text == Strong.Cell.Original);
        screen.Save("9b-celulas-como-estao");

        var merge = shell.Pages.OfType<MergeViewModel>().Single();
        shell.Page = merge;
        await merge.StartAsync(kit.Mods);
        screen.Pump();
        screen.Find<Expander>(e => e.Header is "Ver cada célula").IsExpanded = true;
        screen.Pump();
        Assert.Contains(screen.All<SelectableTextBlock>(), t => t.Text?.StartsWith("Modified Execution Damage_P: ", StringComparison.Ordinal) == true);
        screen.Save("9c-celulas-no-merge");
        screen.AssertNoBindingErrors();
    }
}

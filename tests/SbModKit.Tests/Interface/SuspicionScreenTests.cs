using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using SbModKit.App.ViewModels;
using SbModKit.Core.Domain;
using SbModKit.Knowledge.Grouping;
using SbModKit.Merge;
using SbModKit.Workspace;

namespace SbModKit.Tests.Interface;

/// <summary>As suspeitas na interface dizem o motivo: tabela velha ou citação de algo que não existe.</summary>
public class SuspicionScreenTests
{
    private const string DeadTable = "/Game/Local/Data/CharacterDeadTable";
    private const string DeadEnemy = "Smooth Combat - No Slow Motion/DeadEnemy_NoSlowMo_P";
    private const string SlowMotion = "Better Gunplay/RemoveSlowMotion_P";

    private static readonly Suspicion MissingShow = new(SuspicionReason.MissingAsset, Message.Raw("Aponta para o show Dead/Dead_Monster_AnimalRankNoTimeScaleNoTimeScale, que não existe no jogo nem no mod."), "/Game/Art/Show/Dead/Dead_Monster_AnimalRankNoTimeScaleNoTimeScale");
    private static readonly Suspicion MissingFile = new(SuspicionReason.MissingAsset, Message.Raw("Aponta para o arquivo /Game/Art/Item/BP_Caixa, que não existe no jogo nem no mod."), "/Game/Art/Item/BP_Caixa");
    private static readonly Suspicion Old = new(SuspicionReason.OldVersion, Message.Raw("É como o jogo era na versão de 2025-06-01."));

    private static readonly Change Good = Samples.Set(DeadTable, "M_Gorilla", "StandDeadShow", "Dead/Dead_Monster_AnimalRank", "Dead/Dead_Monster_AnimalRankNoTimeScale");
    private static readonly Change Doubled = Samples.Set(DeadTable, "M_DollHead", "StandDeadShow", "Dead/Dead_Monster_AnimalRankNoTimeScale", "Dead/Dead_Monster_AnimalRankNoTimeScaleNoTimeScale") with { Suspicion = MissingShow };

    [Fact]
    public void Merge_diz_quantas_mudancas_citam_o_que_nao_existe()
    {
        Assert.Equal(
            "Ignorar 2 mudanças de DeadEnemy_NoSlowMo_P que citam shows que não existem",
            new SuspectViewModel(DeadEnemy, [MissingShow, MissingShow], false, () => Task.CompletedTask).Text);
        Assert.Equal(
            "Ignorar 3 mudanças suspeitas de Mod_P: 1 que parece vir só de uma versão anterior do jogo e 2 que citam arquivos que não existem",
            new SuspectViewModel("Mod_P", [Old, MissingShow, MissingFile], false, () => Task.CompletedTask).Text);
    }

    [Fact]
    public void Lado_do_conflito_que_cita_show_inexistente_diz_isso()
    {
        var fixedShow = Doubled with { Value = Samples.Node("Dead/Dead_Monster_AnimalRankNoTimeScale"), Suspicion = null };
        var conflict = Samples.Conflict(Doubled, DeadEnemy, fixedShow, "Outro_P");

        var view = new ConflictViewModel(conflict, null, () => { }, ModNames.None, new FakeKit().Knowledge);

        Assert.Equal("cita um show que não existe", view.Options[0].Note);
        Assert.Equal("sugerido", view.Options[1].Note);
    }

    [Fact]
    public void Grupo_suspeito_diz_o_motivo()
    {
        static GroupViewModel Of(Suspicion suspicion) => new(1, new ChangeGroup { Title = "T", Changes = [Doubled with { Suspicion = suspicion }] }, () => { }, () => { });

        Assert.Equal("Aponta para shows que não existem no jogo nem no mod: o jogo não os acha. Desligue para ficar com o conteúdo atual do jogo.", Of(MissingShow).SuspectText);
        Assert.StartsWith("Aponta para arquivos que não existem", Of(MissingFile).SuspectText);
        Assert.StartsWith("Parece ser só tabela velha", Of(Old).SuspectText);
        Assert.Null(new GroupViewModel(1, new ChangeGroup { Title = "T", Changes = [Good] }, () => { }, () => { }).SuspectText);
    }

    [AvaloniaFact]
    public async Task Tela_do_mod_mostra_o_grupo_de_shows_que_nao_existem()
    {
        var kit = new FakeKit();
        var mod = Samples.Mod(DeadEnemy, DeadTable);
        kit.Mods.Add(mod);
        kit.Diffs[mod.Id] = Samples.Diff(
            mod,
            Samples.Group("Mortes sem câmera lenta", Good),
            Samples.Group("CharacterDeadTable: shows que não existem", Doubled) with
            {
                Explanation = [new OutlineNode { Key = "1 mudança aponta para shows que não existem, em", Value = "M_DollHead", Note = "Kokeshi" }, new OutlineNode { Key = "shows que faltam", Value = "Dead/Dead_Monster_AnimalRankNoTimeScaleNoTimeScale" }],
            });
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        using var screen = new Screen(shell);
        await shell.StartAsync();
        var mods = (ModsViewModel)shell.Page!;
        mods.Selected = mods.Items.Single();
        await Task.Yield();
        screen.Pump();

        Assert.Contains(screen.All<TextBlock>(), t => t.Text?.StartsWith("Aponta para shows que não existem", StringComparison.Ordinal) == true);
        Assert.DoesNotContain(screen.All<TextBlock>(), t => t.Text?.Contains("tabela velha", StringComparison.Ordinal) == true);
        screen.AssertNoBindingErrors();
        screen.Save("suspeita-shows-mod");
    }

    [AvaloniaFact]
    public async Task Tela_do_merge_oferece_ignorar_os_shows_que_nao_existem()
    {
        var kit = new FakeKit();
        ModPackage[] mods = [Samples.Mod(DeadEnemy, DeadTable), Samples.Mod(SlowMotion, DeadTable)];
        kit.Mods.AddRange(mods);
        kit.Plan = request =>
        {
            var plan = Samples.Plan(request, [new MergedChange(Good, [DeadEnemy, SlowMotion])]);
            return plan with { Diffs = [.. plan.Diffs.Select(d => d.ModId == DeadEnemy ? d with { Assets = [new AssetDiff { GamePath = DeadTable, ClassName = "DataTable", Kind = AssetDiffKind.Values, Changes = [Good, Doubled] }] } : d)] };
        };
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        using var screen = new Screen(shell);
        await shell.StartAsync();
        var merge = shell.Pages.OfType<MergeViewModel>().Single();
        shell.Page = merge;
        await merge.ShowAsync();
        foreach (var candidate in merge.Candidates) candidate.IsChosen = true;
        await merge.CompareCommand.ExecuteAsync(null);
        screen.Pump();

        Assert.Equal("Ignorar 1 mudança de DeadEnemy_NoSlowMo_P que cita um show que não existe", Assert.Single(merge.Suspects).Text);
        Assert.Contains(screen.All<TextBlock>(), t => t.Text == "Mudanças suspeitas");
        screen.AssertNoBindingErrors();
        screen.Save("suspeita-shows-merge");
    }
}

using SbModKit.App.ViewModels;
using SbModKit.Core.Domain;
using SbModKit.Merge;
using SbModKit.Workspace;

namespace SbModKit.Tests.Interface;

public class MergeScreenTests
{
    private const string Aio = "AiO/Eve-All-in-One-Mod_P";
    private const string Med = "MED/Modified Execution Damage_P";
    private const string Ese = "ESE-Shield_P";

    private static readonly Change AioParry = Samples.Set(Samples.Skills, "P_Eve_Parry", "CalculationValue", -1, -2);
    private static readonly Change MedParry = Samples.Set(Samples.Skills, "P_Eve_Parry", "CalculationValue", -1, -6);
    private static readonly Change AioBurst = Samples.Set(Samples.Skills, "P_Eve_Burst", "CalculationValue", -1, -4);
    private static readonly Change MedBurst = Samples.Set(Samples.Skills, "P_Eve_Burst", "CalculationValue", -1, -10);
    private static readonly Change AioOverlap = Samples.Set(Samples.Effects, "breakFX", "Overlap", "EffectOverlap_Change", "EffectOverlap_Unique");
    private static readonly Change EseOverlap = Samples.Set(Samples.Effects, "breakFX", "Overlap", "EffectOverlap_Change", "EffectOverlap_Change2");

    private static async Task<(ShellViewModel Shell, MergeViewModel Merge, FakeKit Kit)> OpenAsync()
    {
        var kit = new FakeKit();
        kit.Mods.AddRange([Samples.Mod(Aio, Samples.Effects, Samples.Skills), Samples.Mod(Med, Samples.Skills), Samples.Mod(Ese, Samples.Effects), Samples.Costume("Outfit_P")]);
        kit.Plan = request =>
        {
            var ids = request.Mods.Select(m => m.Id).ToList();
            var conflicts = new List<Conflict>();
            if (ids.Contains(Aio) && ids.Contains(Med))
            {
                conflicts.Add(Samples.Conflict(AioParry, Aio, MedParry, Med));
                conflicts.Add(Samples.Conflict(AioBurst, Aio, MedBurst, Med));
            }
            if (ids.Contains(Aio) && ids.Contains(Ese))
            {
                // O lado do ESE parece tabela velha; o do AiO é o sugerido.
                conflicts.Add(new Conflict(AioOverlap.Path, AioOverlap.Vanilla, [Samples.Side(AioOverlap, Aio), Samples.Side(EseOverlap with { Suspicion = new Suspicion(SuspicionReason.OldVersion, Message.Raw("igual à versão anterior")) }, Ese)]) { CanKeepVanilla = true });
            }
            var accepted = request.Mods.Select(m => new MergedChange(Samples.Set(Samples.Effects, "Row_" + m.Name, "Value", 1, 2), [m.Id])).ToList();
            var plan = Samples.Plan(request, accepted, [.. conflicts]);
            // O ESE tem uma mudança suspeita; ignorá-la tira o conflito em que ela está.
            if (ids.Contains(Ese))
            {
                plan = plan with { Diffs = [.. plan.Diffs.Select(d => d.ModId == Ese ? d with { Assets = [new AssetDiff { GamePath = Samples.Effects, ClassName = "DataTable", Kind = AssetDiffKind.Values, Changes = [EseOverlap with { Suspicion = new Suspicion(SuspicionReason.OldVersion, Message.Raw("x")) }] }] } : d)] };
                if (request.IgnoreSuspect.Contains(Ese)) plan = plan with { Outcome = new MergeOutcome(accepted, [.. conflicts.Where(c => c.Path != AioOverlap.Path)]) };
            }
            return plan;
        };
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        await shell.StartAsync();
        var merge = shell.Pages.OfType<MergeViewModel>().Single();
        shell.Page = merge;
        await merge.ShowAsync();
        return (shell, merge, kit);
    }

    private static void Choose(MergeViewModel merge, params string[] ids)
    {
        foreach (var candidate in merge.Candidates.Where(c => ids.Contains(c.Item.Mod.Id))) candidate.IsChosen = true;
    }

    [Fact]
    public async Task So_compara_com_dois_mods_e_esconde_os_que_so_trocam_arquivos()
    {
        var (_, merge, _) = await OpenAsync();
        Assert.Equal([Ese, Aio, Med], merge.Candidates.Select(c => c.Item.Mod.Id));
        merge.ShowAll = true;
        Assert.Contains(merge.Candidates, c => c.Item.Name == "Outfit_P");

        Choose(merge, Aio);
        Assert.False(merge.CompareCommand.CanExecute(null));
        Assert.Equal("1 mod escolhido; falta pelo menos mais um", merge.ChosenText);
        Choose(merge, Med);
        Assert.True(merge.CompareCommand.CanExecute(null));

        await merge.CompareCommand.ExecuteAsync(null);
        Assert.True(merge.IsReviewing);
        Assert.Equal("Eve-All-in-One-Mod_P + Modified Execution Damage_P", merge.Heading);
        Assert.Equal(2, merge.Conflicts.Count);
        Assert.Equal("0 de 2 conflitos decididos", merge.Progress);
    }

    [Fact]
    public async Task A_lista_diz_quais_estao_ligados_e_quais_sao_resultado_de_juncao()
    {
        var kit = new FakeKit { Loose = Samples.Mod("Baixado_P", Samples.Skills) with { Enabled = false, EnabledSource = ModPackage.NotInstalled } };
        kit.Mods.AddRange(
        [
            // Uma edição também é um pacote do programa, mas não junta nada.
            Samples.Mod("AiO_edited_P", Samples.Skills) with { GeneratedAs = PackageKind.Edit },
            Samples.Mod(Ese, Samples.Effects) with { Enabled = false, EnabledSource = ModPackage.InDisabledFolder },
            Samples.Mod("Junto/ZZ_Junto_P", Samples.Skills) with { GeneratedAs = PackageKind.Merge },
            Samples.Mod("Velho/ZZ_Velho_P", Samples.Skills) with { GeneratedAs = PackageKind.Merge, Enabled = false, EnabledSource = ModPackage.InDisabledFolder },
        ]);
        var shell = new ShellViewModel(new FakePlatform(_ => kit) { PickedMod = "/baixados/Baixado.zip" });
        await shell.StartAsync();
        var merge = shell.Pages.OfType<MergeViewModel>().Single();
        shell.Page = merge;
        await merge.AddFileCommand.ExecuteAsync(null);

        Assert.Equal(
            [("Baixado_P", "não instalado", false), ("AiO_edited_P", "ligado", false), (Ese, "desligado", false), ("ZZ_Junto_P", "ligado", true), ("ZZ_Velho_P", "desligado", true)],
            merge.Candidates.Select(c => (c.Item.Name, c.Item.State, c.Item.IsMerge)));
    }

    [Fact]
    public async Task A_lista_diz_que_mods_cada_resultado_de_juncao_junta()
    {
        var kit = new FakeKit();
        kit.Given[Path.GetFileName(Ese)] = "Escudo";
        kit.Mods.AddRange(new GivenNames(kit.Given).ApplyTo(
        [
            Samples.Mod(Ese, Samples.Effects),
            Samples.Mod("Junto/ZZ_Junto_P", Samples.Skills) with { GeneratedAs = PackageKind.Merge, MadeFrom = [new PackageInput("Pasta antiga/" + Path.GetFileName(Ese), "f-" + Ese, null), new PackageInput("Sumiu_P", "x", null)] },
        ]));
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        await shell.StartAsync();
        var merge = shell.Pages.OfType<MergeViewModel>().Single();
        shell.Page = merge;

        Assert.Equal([null, "Junção de Escudo e Sumiu_P"], merge.Candidates.Select(c => c.Item.MergeText));
    }

    [Fact]
    public async Task Nome_de_outro_pacote_so_gera_depois_de_aceitar_substituir()
    {
        var (_, merge, kit) = await OpenAsync();
        kit.Clashes["Antigo_P"] = new PackageClash("/saida/Antigo_P", null);
        Choose(merge, Aio, Med);
        await merge.CompareCommand.ExecuteAsync(null);
        merge.Rivals.Single(r => r.Text.Contains("Eve-All-in-One")).PreferCommand.Execute(null);
        Assert.True(merge.GenerateCommand.CanExecute(null));

        merge.PackageName = "Antigo_P";
        Assert.Equal("Já existe /saida/Antigo_P, com arquivos que não são de um pacote do SBModKit. Gerar este pacote com o mesmo nome passa por cima do que está lá.", merge.Clash);
        Assert.False(merge.GenerateCommand.CanExecute(null));
        merge.Replaces = true;
        await merge.GenerateCommand.ExecuteAsync(null);

        Assert.Equal("Antigo_P", Assert.Single(kit.Merges).Name);
        Assert.Equal([true], kit.Replaced);
    }

    [Fact]
    public async Task So_gera_depois_de_decidir_todos_os_conflitos()
    {
        var (shell, merge, kit) = await OpenAsync();
        Choose(merge, Aio, Med);
        await merge.CompareCommand.ExecuteAsync(null);
        Assert.False(merge.GenerateCommand.CanExecute(null));

        merge.Conflicts[0].Options[1].IsChosen = true;
        Assert.Equal("1 de 2 conflitos decididos", merge.Progress);
        Assert.False(merge.GenerateCommand.CanExecute(null));

        // Usar o AiO nos que faltam não muda o que já foi decidido.
        merge.Rivals.Single(r => r.Text.Contains("Eve-All-in-One")).PreferCommand.Execute(null);
        Assert.Equal(0, merge.Remaining);
        Assert.True(merge.GenerateCommand.CanExecute(null));

        merge.PackageName = "ZZ_Teste_P";
        await merge.GenerateCommand.ExecuteAsync(null);

        var (_, choices, name) = Assert.Single(kit.Merges);
        Assert.Equal("ZZ_Teste_P", name);
        Assert.Equal([false], kit.Replaced);
        Assert.Equal(Choice.Of(Med), choices[AioParry.Id]);
        Assert.Equal(Choice.Of(Aio), choices[AioBurst.Id]);
        Assert.Equal("Instalar no jogo", shell.Dialog!.Title);
    }

    /// <summary>Compara o AiO com o MED, decide tudo pelo AiO e gera o pacote.</summary>
    /// <param name="replaces">Aceita passar por cima do que já tem o nome.</param>
    private static async Task GenerateAsync(MergeViewModel merge, string name, bool replaces = false)
    {
        Choose(merge, Aio, Med);
        await merge.CompareCommand.ExecuteAsync(null);
        merge.Rivals.Single(r => r.Text.Contains("Eve-All-in-One")).PreferCommand.Execute(null);
        merge.PackageName = name;
        merge.Replaces = replaces;
        Assert.True(merge.GenerateCommand.CanExecute(null));
        await merge.GenerateCommand.ExecuteAsync(null);
    }

    /// <summary>"Agora não" deixava na pasta de saída o pacote de um merge que o usuário não quis.</summary>
    [Fact]
    public async Task Agora_nao_descarta_o_pacote_e_mantem_as_decisoes()
    {
        var (shell, merge, kit) = await OpenAsync();
        await GenerateAsync(merge, "ZZ_Teste_P");
        Assert.Single(kit.Pending);
        Assert.Equal("O pacote ainda não foi salvo. Ao instalar, ele vai também para /saida/ZZ_Teste_P. Com \"Agora não\", nada é salvo nem instalado.", shell.Dialog!.PendingText);

        shell.Dialog.CancelCommand.Execute(null);

        Assert.Null(shell.Dialog);
        Assert.Empty(kit.Pending);
        Assert.Empty(kit.Published);
        Assert.Empty(kit.Installed);
        // Dá para mudar de ideia sem decidir tudo de novo.
        Assert.Same(merge, shell.Page);
        Assert.True(merge.IsReviewing);
        Assert.Equal(0, merge.Remaining);
        Assert.True(merge.GenerateCommand.CanExecute(null));
    }

    [Fact]
    public async Task O_pacote_so_vai_para_a_pasta_de_saida_ao_instalar()
    {
        var (shell, merge, kit) = await OpenAsync();
        await GenerateAsync(merge, "ZZ_Teste_P");
        Assert.Empty(kit.Published);

        await shell.Dialog!.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal(["/saida/ZZ_Teste_P"], kit.Published);
        Assert.Empty(kit.Pending);
        Assert.Contains("ZZ_Teste_P foi instalado", shell.Notice!.Text);
    }

    /// <summary>Instalado por cima do outro, o pacote passa a ser o que está lá, e o aviso não vale mais.</summary>
    [Fact]
    public async Task Depois_de_instalar_o_aviso_do_nome_e_conferido_de_novo()
    {
        var (shell, merge, kit) = await OpenAsync();
        kit.Clashes["Antigo_P"] = new PackageClash("/saida/Antigo_P", null);
        await GenerateAsync(merge, "Antigo_P", replaces: true);
        Assert.True(merge.HasClash);

        kit.Clashes.Clear();
        await shell.Dialog!.ConfirmCommand.ExecuteAsync(null);
        // A instalação leva à tela Pacotes; o nome é conferido na volta a esta.
        shell.Page = merge;
        await merge.ShowAsync();

        Assert.False(merge.HasClash);
        Assert.False(merge.Replaces);
    }

    [Fact]
    public async Task Sem_plano_ou_ao_fechar_o_programa_o_pacote_tambem_e_descartado()
    {
        var (shell, merge, kit) = await OpenAsync();
        kit.InstallProblem = "Não dá para instalar.";
        await GenerateAsync(merge, "ZZ_Teste_P");
        Assert.Null(shell.Dialog);
        Assert.Equal("Não dá para instalar.", shell.Notice!.Text);
        Assert.Empty(kit.Pending);

        kit.InstallProblem = null;
        await merge.GenerateCommand.ExecuteAsync(null);
        Assert.Single(kit.Pending);
        Assert.True(shell.CanClose());
        Assert.Single(kit.Pending);
        shell.Closed();
        Assert.Empty(kit.Pending);
        Assert.Empty(kit.Published);
    }

    /// <summary>O nome dado a um merge aparecia no seguinte, de outros mods, e o aviso de nome repetido confundia.</summary>
    [Fact]
    public async Task O_nome_volta_ao_padrao_ao_comparar_outros_mods()
    {
        var (shell, merge, kit) = await OpenAsync();
        kit.Clashes["00_Merged_P"] = new PackageClash("/saida/00_Merged_P", null);
        await GenerateAsync(merge, "ZZ_Teste_P");
        shell.Dialog!.CancelCommand.Execute(null);

        // Os mesmos mods, comparados de novo: é o mesmo merge.
        merge.BackCommand.Execute(null);
        await merge.CompareCommand.ExecuteAsync(null);
        Assert.Equal("ZZ_Teste_P", merge.PackageName);

        merge.BackCommand.Execute(null);
        Choose(merge, Ese);
        await merge.CompareCommand.ExecuteAsync(null);
        Assert.Equal("00_Merged_P", merge.PackageName);

        // O aceite também era para aquele merge, ainda que o nome seja o mesmo.
        Assert.True(merge.HasClash);
        merge.Replaces = true;
        merge.BackCommand.Execute(null);
        merge.Candidates.Single(c => c.Item.Mod.Id == Med).IsChosen = false;
        await merge.CompareCommand.ExecuteAsync(null);
        Assert.True(merge.HasClash);
        Assert.False(merge.Replaces);
    }

    [Fact]
    public async Task Manter_o_jogo_e_valor_digitado_viram_escolhas()
    {
        var (_, merge, kit) = await OpenAsync();
        Choose(merge, Aio, Med);
        await merge.CompareCommand.ExecuteAsync(null);
        var first = merge.Conflicts[0];
        Assert.Equal(["Eve-All-in-One-Mod_P", "Modified Execution Damage_P", "Manter o jogo", "Outro valor"], first.Options.Select(o => o.Who));

        first.Options[2].IsChosen = true;
        var typed = merge.Conflicts[1].Options[3];
        typed.IsChosen = true;
        // Escolher digitar sem digitar ainda não decide nada.
        Assert.False(merge.Conflicts[1].IsDecided);
        typed.Typed = "-5";
        Assert.True(merge.Conflicts[1].IsDecided);
        Assert.False(first.Options[0].IsChosen || first.Options[1].IsChosen);

        await merge.GenerateCommand.ExecuteAsync(null);
        var choices = Assert.Single(kit.Merges).Choices;
        Assert.Equal(Choice.Vanilla, choices[AioParry.Id]);
        Assert.Equal(Choice.Typed("-5"), choices[AioBurst.Id]);
    }

    [Fact]
    public async Task Sugestao_vem_marcada_e_pode_ser_aceita_de_uma_vez()
    {
        var (_, merge, _) = await OpenAsync();
        Choose(merge, Aio, Ese);
        await merge.CompareCommand.ExecuteAsync(null);
        var conflict = Assert.Single(merge.Conflicts);
        Assert.Equal("sugerido", conflict.Options[0].Note);
        Assert.Equal("pode ser só tabela velha", conflict.Options[1].Note);

        merge.AcceptSuggestionsCommand.Execute(null);

        Assert.Equal(Choice.Of(Aio), conflict.Choice);
        Assert.False(merge.AcceptSuggestionsCommand.CanExecute(null));
    }

    [Fact]
    public async Task Ignorar_as_suspeitas_compara_de_novo_e_mantem_as_decisoes()
    {
        var (_, merge, _) = await OpenAsync();
        Choose(merge, Aio, Med, Ese);
        await merge.CompareCommand.ExecuteAsync(null);
        Assert.Equal(3, merge.Conflicts.Count);
        merge.Conflicts[0].Options[1].IsChosen = true;
        var suspect = Assert.Single(merge.Suspects);
        Assert.Equal("Ignorar 1 mudança de ESE-Shield_P que parece vir só de uma versão anterior do jogo", suspect.Text);

        suspect.IsIgnored = true;
        await Task.Yield();

        Assert.Equal(2, merge.Conflicts.Count);
        Assert.Equal(Choice.Of(Med), merge.Conflicts[0].Choice);
        Assert.True(Assert.Single(merge.Suspects).IsIgnored);

        // Ignorar não é uma decisão: limpar as decisões o deixa como está, sem comparar de novo.
        merge.ClearDecisionsCommand.Execute(null);
        Assert.Equal(2, merge.Remaining);
        Assert.Equal(2, merge.Conflicts.Count);
        Assert.True(Assert.Single(merge.Suspects).IsIgnored);
    }

    [Fact]
    public async Task Juntar_pela_tela_de_arquivos_em_comum_ja_compara()
    {
        var (shell, _, kit) = await OpenAsync();
        var shared = shell.Pages.OfType<SharedViewModel>().Single();
        kit.Shared = new ConflictReport([kit.Mods[0], kit.Mods[1]], [new SharedAsset(Samples.Skills, [Aio, Med], new MergeOutcome([], [Samples.Conflict(AioParry, Aio, MedParry, Med)]))]);
        shell.Page = shared;
        await shared.ShowAsync();
        var group = Assert.Single(shared.Groups);
        Assert.Equal("Eve-All-in-One-Mod_P × Modified Execution Damage_P", group.Title);
        Assert.Equal("Hoje só o Eve-All-in-One-Mod_P tem efeito nestes arquivos. Dá para juntar decidindo 1 conflito.", group.Verdict);
        Assert.True(group.CanMerge);

        await group.MergeCommand.ExecuteAsync(null);

        var merge = Assert.IsType<MergeViewModel>(shell.Page);
        Assert.True(merge.IsReviewing);
        Assert.Equal(2, merge.Conflicts.Count);
    }

    /// <summary>Refazer é gerar o mesmo pacote por cima, ainda que o mod tenha mudado de nome; uma cópia guardada fica.</summary>
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task Refazer_uma_edicao_nao_passa_por_cima_de_uma_copia_guardada(bool isBackup, bool replaces)
    {
        var (shell, _, kit) = await OpenAsync();
        var old = new GameBuild(new string('b', 64), new DateTimeOffset(2025, 6, 1, 0, 0, 0, TimeSpan.Zero));
        var manifest = Samples.Manifest("AiO_edited_P", PackageKind.Edit, old, "Antes/AiO_P");
        kit.Packages.Add(new GeneratedPackage("/saida/AiO_edited_P", manifest, IsCurrent: false, IsInstalled: false));
        kit.Clashes["AiO_edited_P"] = new PackageClash("/saida/AiO_edited_P", manifest, isBackup ? DateTimeOffset.Now : null);
        var edit = new EditPlan { Mod = kit.Mods[0], Diff = Samples.Diff(kit.Mods[0]).Diff, Groups = [], Off = [], Ignored = [], Dependents = [], Custom = [], Accepted = [], Warnings = [] };
        kit.Rebase = new RebasePlan { Manifest = manifest, Edit = edit, Choices = new Dictionary<string, Choice>(), Unused = [], Reverted = [], Notes = [] };
        var packages = shell.Pages.OfType<PackagesViewModel>().Single();
        shell.Page = packages;
        await packages.ShowAsync();

        await Assert.Single(packages.Packages).RebaseCommand.ExecuteAsync(null);

        // Sem o aceite, o workspace recusa e diz que há uma cópia guardada ali.
        Assert.Equal([replaces], kit.Replaced);

        // Desistir mantém o pacote de antes, para refazê-lo quando quiser.
        shell.Dialog!.CancelCommand.Execute(null);
        Assert.Empty(kit.Pending);
        Assert.Empty(kit.Published);
    }

    [Fact]
    public async Task Refazer_um_merge_abre_a_revisao_com_as_decisoes_do_manifesto()
    {
        var (shell, merge, kit) = await OpenAsync();
        var plan = kit.Plan!(new MergeRequest { Mods = [kit.Mods[0], kit.Mods[1]] });
        var old = new GameBuild(new string('b', 64), new DateTimeOffset(2025, 6, 1, 0, 0, 0, TimeSpan.Zero));
        kit.Packages.Add(new GeneratedPackage("/saida/ZZ_Merged_P", Samples.Manifest("ZZ_Merged_P", PackageKind.Merge, old, Aio, Med), IsCurrent: false, IsInstalled: true));
        kit.Rebase = new RebasePlan { Manifest = kit.Packages[0].Manifest, Merge = plan, Choices = new Dictionary<string, Choice> { [AioParry.Id] = Choice.Of(Med) }, Unused = [], Reverted = [], Notes = [] };
        var packages = shell.Pages.OfType<PackagesViewModel>().Single();
        shell.Page = packages;
        await packages.ShowAsync();
        var item = Assert.Single(packages.Packages);
        Assert.True(item.IsOutdated);

        await item.RebaseCommand.ExecuteAsync(null);

        Assert.Same(merge, shell.Page);
        Assert.True(merge.IsReviewing);
        Assert.Equal("ZZ_Merged_P", merge.PackageName);
        Assert.Equal(Choice.Of(Med), merge.Conflicts[0].Choice);
        Assert.Equal(1, merge.Remaining);
    }
}

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using SbModKit.App.ViewModels;
using SbModKit.App.Views;
using SbModKit.Core.Domain;
using SbModKit.Knowledge;
using SbModKit.Workspace;

namespace SbModKit.Tests.Interface;

public class ModsScreenTests
{
    private static readonly Change Damage = Samples.Set(Samples.Skills, "P_Eve_Execution", "Damage", 100, 150);
    private static readonly Change NewRow = Samples.AddRow(Samples.Effects, "Mod_NewEffect");
    private static readonly Change UsesNewRow = Samples.Set(Samples.Skills, "P_Eve_Dodge", "Effect", "None", "Mod_NewEffect");

    private static async Task<(ShellViewModel Shell, ModsViewModel Mods, FakeKit Kit)> OpenAsync(Action<FakeKit>? setup = null)
    {
        var kit = new FakeKit();
        var aio = Samples.Mod("AiO/Eve-All-in-One-Mod_P", Samples.Effects, Samples.Skills);
        kit.Mods.AddRange([aio, Samples.Mod("CombatOverhaul_P", Samples.Effects), Samples.Costume("Outfit_P"), Samples.Script("UE4SS/Teleport")]);
        kit.Diffs[aio.Id] = Samples.Diff(aio, Samples.Group("Dano das execuções", Damage), Samples.Group("Efeito novo", NewRow), Samples.Group("Esquiva com o efeito novo", UsesNewRow));
        // Quem cita a linha nova sai junto com ela.
        kit.Dependents = (accepted, rejected) => rejected.Contains(NewRow) && accepted.Contains(UsesNewRow) ? [new Dependent(UsesNewRow, "cita Mod_NewEffect, que deixaria de existir")] : [];
        setup?.Invoke(kit);
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        await shell.StartAsync();
        return (shell, (ModsViewModel)shell.Page!, kit);
    }

    private static async Task<ModDetailViewModel> SelectAsync(ModsViewModel mods, string name)
    {
        mods.Selected = mods.Items.Single(i => i.Name == name);
        await Task.Yield();
        return mods.Detail!;
    }

    /// <summary>O nome é o que se vê, e não o do arquivo. Um desligado o mantém: a situação está escrita na linha dele.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task O_leitor_de_tela_diz_o_nome_de_cada_mod()
    {
        var (shell, mods, _) = await OpenAsync(kit =>
        {
            kit.Mods[2] = kit.Mods[2] with { CustomName = "Traje de gala", IsOnlyOfName = true };
            kit.Mods.Add(Samples.Mod("Velho_P", Samples.Skills) with { Enabled = false, EnabledSource = ModPackage.InDisabledFolder });
        });
        using var screen = new Screen(shell);
        await screen.WaitAsync();
        Assert.Equal(["CombatOverhaul_P", "Eve-All-in-One-Mod_P", "Traje de gala", "Velho_P"], screen.SpokenIn(mods).Order(StringComparer.Ordinal));
        Assert.Equal("desligado · Tabelas", Screen.SpokenBy(screen.Find<TextBlock>(t => t.DataContext is ModItem { Name: "Velho_P" } && t.Text != "Velho_P")));

        mods.Tab = 2;
        screen.Pump();
        Assert.Equal(["Teleport"], screen.SpokenIn(mods));
        screen.AssertNoBindingErrors();
    }

    /// <summary>
    /// O que se lê na lista, sem abrir o mod: o desenho e a linha dizem o tipo, e a linha diz também se ele está desligado e o nome do
    /// arquivo. Com o arquivo na linha, o tipo fica no desenho e na dica dele.
    /// </summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Cada_linha_da_lista_diz_o_tipo_do_mod_e_a_situacao()
    {
        var (shell, mods, _) = await OpenAsync(kit =>
        {
            kit.Given["Outfit_P"] = "Traje de gala";
            kit.Mods[2] = kit.Mods[2] with { CustomName = "Traje de gala", IsOnlyOfName = true };
            kit.Mods.Add(Samples.Mod("Velho_P", Samples.Skills) with { Enabled = false, EnabledSource = ModPackage.InDisabledFolder });
            kit.Mods.Add(Samples.Mod("00_Merged_P", Samples.Skills) with { GeneratedAs = PackageKind.Merge });
        });
        using var screen = new Screen(shell);
        await screen.WaitAsync();
        await SelectAsync(mods, "Eve-All-in-One-Mod_P");
        await screen.WaitAsync();
        screen.Save("1j-mods-linhas-da-lista");

        Assert.Equal(
        [
            "TableIcon Tabelas: 00_Merged_P | Tabelas | junção", "TableIcon Tabelas: CombatOverhaul_P | Tabelas", "TableIcon Tabelas: Eve-All-in-One-Mod_P | Tabelas",
            "LookIcon Aparência e outros arquivos: Traje de gala | Outfit_P", "TableIcon Tabelas: Velho_P | desligado · Tabelas",
        ], screen.All<ListBoxItem>(i => i.DataContext is ModItem).Select(RowOf).Order(StringComparer.Ordinal).Select(r => r.Split(" # ")[1]));
        Assert.Equal(["O que ele muda | 3 grupos, 3 mudanças"], screen.All<SectionTitle>(t => t.DataContext is ModDetailViewModel).Select(t => string.Join(" | ", TextsIn(t))).Where(t => t.StartsWith("O que ele muda", StringComparison.Ordinal)));

        mods.Tab = 2;
        screen.Pump();
        Assert.Equal(["ScriptIcon Script (UE4SS): Teleport | Script (UE4SS)"], screen.All<ListBoxItem>(i => i.DataContext is ModItem).Select(i => RowOf(i).Split(" # ")[1]));
        screen.AssertNoBindingErrors();

        static string RowOf(ListBoxItem row)
        {
            var icon = row.GetVisualDescendants().OfType<HexIcon>().Single(i => i.IsEffectivelyVisible);
            return $"{((ModItem)row.DataContext!).Name} # {Screen.NameOf(icon)} {ToolTip.GetTip(icon)}: {string.Join(" | ", TextsIn(row).Where(t => t != "sem efeito hoje" && !t!.EndsWith("em comum", StringComparison.Ordinal)))}";
        }

        static IEnumerable<string?> TextsIn(Avalonia.Visual part) => part.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text)).Select(t => t.Text);
    }

    [Fact]
    public async Task Marca_os_mods_em_que_vale_outro_mod_pela_ordem_alfabetica()
    {
        var (_, mods, _) = await OpenAsync(kit => kit.Mods.Add(Samples.Mod("Zeta/Zeta_P", Samples.Effects, Samples.Skills, "/Game/Local/Data/ItemTable")));

        Assert.EndsWith("; 1 não tem efeito hoje", mods.Summary);
        var combat = mods.Items.Single(i => i.Name == "CombatOverhaul_P");
        Assert.True(combat.HasNoEffect);
        Assert.Equal("Hoje não tem efeito: no único arquivo dele, vale o Eve-All-in-One-Mod_P.", combat.Effect);
        var zeta = mods.Items.Single(i => i.Name == "Zeta_P");
        Assert.False(zeta.HasNoEffect);
        Assert.Equal("Em 2 dos 3 arquivos dele, vale o Eve-All-in-One-Mod_P.", zeta.Effect);
        Assert.Null(mods.Items.Single(i => i.Name == "Eve-All-in-One-Mod_P").Effect);

        mods.Filter = 4;
        Assert.Equal(["CombatOverhaul_P"], mods.Items.Select(i => i.Name));
    }

    [Fact]
    public async Task Busca_e_filtro_nao_perdem_o_mod_aberto()
    {
        var (_, mods, _) = await OpenAsync();
        var detail = await SelectAsync(mods, "Eve-All-in-One-Mod_P");
        detail.Groups[0].IsOn = false;

        mods.Query = "combat";
        Assert.Equal(["CombatOverhaul_P"], mods.Items.Select(i => i.Name));
        Assert.Same(detail, mods.Detail);

        mods.Query = "";
        mods.Filter = 2;
        Assert.Equal(["CombatOverhaul_P", "Eve-All-in-One-Mod_P"], mods.Items.Select(i => i.Name));
        Assert.Same(detail.Item, mods.Selected);
        Assert.False(mods.Detail!.Groups[0].IsOn);
    }

    /// <summary>A lista que abre diz a ordem, e cada opção deixa só os dela. Um aberto de um arquivo não está ligado nem desligado.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Cada_filtro_deixa_so_os_mods_dele()
    {
        var (shell, mods, _) = await OpenAsync(kit =>
        {
            kit.Mods.Add(Samples.Mod("Velho_P", Samples.Skills) with { Enabled = false, EnabledSource = ModPackage.InDisabledFolder });
            kit.Warnings.Add(new ScanWarning("Outfit_P", Message.Of("Incomplete trio: the .pak is missing. Without it the game doesn't mount the container.")));
        });
        using var screen = new Screen(shell);
        await shell.ShowModAsync(Samples.Mod("Avulso_P", Samples.Effects) with { Enabled = false, EnabledSource = ModPackage.NotInstalled });
        await screen.WaitAsync();

        var list = screen.Find<ComboBox>(c => c.DataContext == mods);
        var shown = new List<string>();
        for (var i = 0; i < list.ItemCount; i++)
        {
            list.SelectedIndex = i;
            screen.Pump();
            shown.Add($"{list.SelectedItem}: {string.Join(", ", screen.SpokenIn(mods).Order(StringComparer.Ordinal))}");
        }

        Assert.Equal(
        [
            "Todos: Avulso_P, CombatOverhaul_P, Eve-All-in-One-Mod_P, Outfit_P, Velho_P",
            "Ligados: CombatOverhaul_P, Eve-All-in-One-Mod_P, Outfit_P",
            "Que mudam tabelas ou shows: Avulso_P, CombatOverhaul_P, Eve-All-in-One-Mod_P, Velho_P",
            "Com arquivos em comum: CombatOverhaul_P, Eve-All-in-One-Mod_P",
            "Sem efeito hoje: CombatOverhaul_P",
            "Com avisos: Outfit_P",
            "Desligados: Velho_P",
        ], shown);
        screen.AssertNoBindingErrors();
    }

    [Fact]
    public async Task Cada_aba_mostra_os_mods_de_um_lugar()
    {
        var (_, mods, _) = await OpenAsync(kit => kit.Mods.AddRange(
        [
            Samples.Mod("Velho_P") with { Enabled = false, EnabledSource = ModPackage.InDisabledFolder },
            Samples.Mod("Legado_P") with { Kind = ModKind.LegacyPak },
            Samples.Mod("LogicMods/Sprint") with { Kind = ModKind.LogicMod },
            Samples.Script("CPS/idle_camera") with { Kind = ModKind.CpsPlugin },
            Samples.Script("dll/winmm") with { Kind = ModKind.DllProxy },
        ]));

        Assert.Equal(["CombatOverhaul_P", "Eve-All-in-One-Mod_P", "Legado_P", "Outfit_P", "Velho_P"], mods.Items.Select(i => i.Name));
        Assert.Equal(("Mods (5)", "Logical Mods (1)", "Scripts e plugins (3)"), (mods.PaksTab, mods.LogicModsTab, mods.ScriptsTab));

        mods.Tab = 1;
        Assert.Equal(["Sprint"], mods.Items.Select(i => i.Name));
        mods.Tab = 2;
        Assert.Equal(["idle_camera", "Teleport", "winmm"], mods.Items.Select(i => i.Name));
        Assert.StartsWith("9 mods", mods.Summary);
    }

    [Fact]
    public async Task A_contagem_das_abas_mostra_em_qual_esta_o_que_se_busca_e_o_mod_aberto_continua()
    {
        var (_, mods, _) = await OpenAsync();
        var detail = await SelectAsync(mods, "Eve-All-in-One-Mod_P");

        mods.Query = "tele";
        Assert.Empty(mods.Items);
        Assert.Equal(("Mods (0)", "Logical Mods (0)", "Scripts e plugins (1)"), (mods.PaksTab, mods.LogicModsTab, mods.ScriptsTab));

        mods.Tab = 2;
        Assert.Equal(["Teleport"], mods.Items.Select(i => i.Name));
        Assert.Null(mods.Selected);
        Assert.Same(detail, mods.Detail);

        mods.Query = "";
        mods.Tab = 0;
        Assert.Same(detail.Item, mods.Selected);
        Assert.Same(detail, mods.Detail);
    }

    [Fact]
    public async Task Abrir_um_mod_de_outra_tela_muda_para_a_aba_dele()
    {
        var (shell, mods, kit) = await OpenAsync(kit => kit.Mods.Add(Samples.Mod("LogicMods/Sprint") with { Kind = ModKind.LogicMod }));

        await shell.ShowModAsync(kit.Mods.Single(m => m.Name == "Sprint"));
        Assert.Equal((1, "Sprint", "Sprint"), (mods.Tab, mods.Selected?.Name, mods.Detail?.Item.Name));

        await shell.ShowModAsync(kit.Mods.Single(m => m.Name == "Teleport"));
        Assert.Equal((2, "Teleport", "Teleport"), (mods.Tab, mods.Selected?.Name, mods.Detail?.Item.Name));

        await shell.ShowModAsync(kit.Mods.Single(m => m.Name == "Outfit_P"));
        Assert.Equal((0, "Outfit_P", "Outfit_P"), (mods.Tab, mods.Selected?.Name, mods.Detail?.Item.Name));
    }

    [Fact]
    public async Task Desligar_um_grupo_mostra_o_que_sai_junto()
    {
        var (_, mods, _) = await OpenAsync();
        var detail = await SelectAsync(mods, "Eve-All-in-One-Mod_P");
        Assert.Equal("3 mudanças ligadas", detail.Summary);
        Assert.False(detail.HasEdits);

        detail.Groups[1].IsOn = false;

        Assert.True(detail.HasDependents);
        Assert.Equal(["SkillResultTable / P_Eve_Dodge / Effect: cita Mod_NewEffect, que deixaria de existir"], detail.Dependents);
        Assert.Equal(1, detail.Groups[2].Undone);
        Assert.Equal("1 de 1 sai junto com o que foi desligado", detail.Groups[2].UndoneText);
        Assert.Equal("1 mudança ligada, 1 desligada, 1 sai junto", detail.Summary);

        detail.UndoAllCommand.Execute(null);
        Assert.False(detail.HasDependents);
        Assert.Equal(0, detail.Groups[2].Undone);
        Assert.False(detail.HasEdits);
    }

    [Fact]
    public async Task Gerar_pacote_manda_os_grupos_desligados_e_os_valores_trocados_e_abre_a_instalacao()
    {
        var (shell, mods, kit) = await OpenAsync();
        var detail = await SelectAsync(mods, "Eve-All-in-One-Mod_P");
        detail.Groups[1].IsOn = false;
        detail.Groups[0].ShowsChanges = true;
        var change = Assert.Single(detail.Groups[0].Changes);
        Assert.True(change.ShowEditButton);
        change.EditCommand.Execute(null);
        change.Text = "120";
        Assert.Equal("1 mudança ligada, 1 desligada, 1 sai junto, 1 valor trocado", detail.Summary);

        await detail.GenerateCommand.ExecuteAsync(null);

        var (mod, request, name) = Assert.Single(kit.Edits);
        Assert.Equal("AiO/Eve-All-in-One-Mod_P", mod.Id);
        Assert.Equal([NewRow.Id], request.Off);
        Assert.Equal([$"{Damage.Id}=120"], request.Set);
        Assert.Equal("Eve-All-in-One-Mod_edited_P", name);
        Assert.Equal([false], kit.Replaced);
        Assert.NotNull(shell.Dialog);
        Assert.Equal("Instalar no jogo", shell.Dialog.Title);
    }

    [Fact]
    public async Task Agora_nao_descarta_a_edicao_e_mantem_o_que_foi_desligado()
    {
        var (shell, mods, kit) = await OpenAsync();
        var detail = await SelectAsync(mods, "Eve-All-in-One-Mod_P");
        detail.Groups[1].IsOn = false;
        await detail.GenerateCommand.ExecuteAsync(null);
        Assert.Single(kit.Pending);
        Assert.Contains("vai também para /saida/Eve-All-in-One-Mod_edited_P", shell.Dialog!.PendingText, StringComparison.Ordinal);

        shell.Dialog.CancelCommand.Execute(null);

        Assert.Empty(kit.Pending);
        Assert.Empty(kit.Published);
        Assert.Empty(kit.Installed);
        Assert.Same(detail, mods.Detail);
        Assert.False(detail.Groups[1].IsOn);
        Assert.True(detail.GenerateCommand.CanExecute(null));
    }

    [Fact]
    public async Task A_edicao_so_vai_para_a_pasta_de_saida_ao_instalar()
    {
        var (shell, mods, kit) = await OpenAsync();
        kit.Clashes["Meu_P"] = new PackageClash("/saida/Meu_P", null);
        var detail = await SelectAsync(mods, "Eve-All-in-One-Mod_P");
        detail.Groups[1].IsOn = false;
        detail.PackageName = "Meu_P";
        detail.Replaces = true;
        await detail.GenerateCommand.ExecuteAsync(null);
        Assert.Empty(kit.Published);

        // Instalado por cima do outro, ele passa a ser o que está lá, e o aviso não vale mais.
        kit.Clashes.Clear();
        await shell.Dialog!.ConfirmCommand.ExecuteAsync(null);
        // A instalação leva à tela Pacotes; o nome é conferido na volta a esta.
        shell.Page = mods;
        await mods.ShowAsync();

        Assert.Equal(["/saida/Meu_P"], kit.Published);
        Assert.Empty(kit.Pending);
        Assert.Same(detail, mods.Detail);
        Assert.False(detail.HasClash);
    }

    [Fact]
    public async Task Nome_de_outro_pacote_so_gera_depois_de_aceitar_substituir()
    {
        var (_, mods, kit) = await OpenAsync();
        kit.Clashes["Meu_P"] = new PackageClash("/saida/Meu_P", Samples.Manifest("Meu_P", PackageKind.Merge, Samples.Build, "A/A_P", "B/B_P"));
        var detail = await SelectAsync(mods, "Eve-All-in-One-Mod_P");
        detail.Groups[1].IsOn = false;
        Assert.False(detail.HasClash);
        Assert.True(detail.GenerateCommand.CanExecute(null));

        detail.PackageName = "Meu_P";
        Assert.Equal("Já existe /saida/Meu_P, que junta A_P, B_P. Gerar este pacote com o mesmo nome passa por cima do que está lá.", detail.Clash);
        Assert.False(detail.GenerateCommand.CanExecute(null));
        detail.Replaces = true;
        Assert.True(detail.GenerateCommand.CanExecute(null));
        // O aceite vale só para o nome em que foi dado.
        detail.PackageName = "Outro_P";
        Assert.False(detail.HasClash);
        detail.PackageName = "Meu_P";
        Assert.False(detail.Replaces);
        Assert.False(detail.GenerateCommand.CanExecute(null));
        detail.Replaces = true;

        await detail.GenerateCommand.ExecuteAsync(null);

        Assert.Equal("Meu_P", Assert.Single(kit.Edits).Name);
        Assert.Equal([true], kit.Replaced);
    }

    /// <summary>O mesmo, com o mouse: a tela diz o que está lá, e o botão só funciona com a caixa marcada.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task A_caixa_de_substituir_libera_o_botao_de_gerar()
    {
        var (shell, mods, kit) = await OpenAsync();
        kit.Clashes["Meu_P"] = new PackageClash("/saida/Meu_P", Samples.Manifest("Meu_P", PackageKind.Merge, Samples.Build, "A/A_P", "B/B_P"));
        using var screen = new Screen(shell);
        var detail = await SelectAsync(mods, "Eve-All-in-One-Mod_P");
        detail.Groups[1].IsOn = false;
        screen.Pump();
        Assert.True(screen.Button("Gerar pacote").IsEffectivelyEnabled);
        Assert.Empty(screen.All<CheckBox>(c => c.Content is "Substituir o que está lá"));

        screen.Find<TextBox>(t => t.Name == "PackageBox").Text = "Meu_P";
        screen.Pump();
        screen.Find<TextBlock>(t => t.Text == "Já existe /saida/Meu_P, que junta A_P, B_P. Gerar este pacote com o mesmo nome passa por cima do que está lá.");
        Assert.False(screen.Button("Gerar pacote").IsEffectivelyEnabled);
        screen.Click(screen.Find<CheckBox>(c => c.Content is "Substituir o que está lá"));
        screen.Click(screen.Button("Gerar pacote"));
        await screen.WaitAsync();

        Assert.Equal([true], kit.Replaced);
        screen.AssertNoBindingErrors();
    }

    /// <summary>Os avisos sobre os arquivos do mod vêm recolhidos, com quantos são.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Os_avisos_do_mod_ficam_recolhidos_com_a_contagem()
    {
        var (shell, mods, _) = await OpenAsync();
        using var screen = new Screen(shell);
        var detail = await SelectAsync(mods, "Eve-All-in-One-Mod_P");
        screen.Pump();
        Assert.Empty(screen.All<TextBlock>(t => t.Text?.EndsWith("sobre os arquivos do mod", StringComparison.Ordinal) == true));

        detail.Warnings.Add("uma célula malformada");
        detail.Warnings.Add("outra célula");
        screen.Pump();
        var header = screen.Find<TextBlock>(t => t.Text == "2 avisos sobre os arquivos do mod");
        var expander = header.FindAncestorOfType<Expander>()!;
        Assert.False(expander.IsExpanded);
        Assert.Empty(screen.All<SelectableTextBlock>(t => t.Text == "uma célula malformada"));

        screen.Click(header);
        // Ele abre com uma animação.
        for (var i = 0; i < 50 && !screen.All<SelectableTextBlock>(t => t.Text == "outra célula").Any(); i++)
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
            screen.Pump();
        }
        Assert.True(expander.IsExpanded);
        foreach (var warning in detail.Warnings) screen.Find<SelectableTextBlock>(t => t.Text == warning);
        screen.AssertNoBindingErrors();
    }

    [Fact]
    public async Task Valor_trocado_volta_ao_do_mod()
    {
        var (_, mods, _) = await OpenAsync();
        var detail = await SelectAsync(mods, "Eve-All-in-One-Mod_P");
        detail.Groups[0].ShowsChanges = true;
        var change = detail.Groups[0].Changes[0];
        change.EditCommand.Execute(null);
        change.Text = "1";
        Assert.True(detail.HasEdits);

        change.ResetCommand.Execute(null);

        Assert.Equal("150", change.Text);
        Assert.False(change.IsEditing);
        Assert.False(detail.HasEdits);
    }

    [AvaloniaFact]
    [Triggers("GroupView", "EditCommand", "ResetCommand")]
    public async Task O_botao_de_trocar_o_valor_abre_o_campo_e_o_de_voltar_desfaz_a_troca()
    {
        var (shell, mods, _) = await OpenAsync();
        using var screen = new Screen(shell);
        var detail = await SelectAsync(mods, "Eve-All-in-One-Mod_P");
        (detail.Groups[0].IsOpen, detail.Groups[0].ShowsChanges) = (true, true);
        screen.Pump();
        Assert.Empty(Fields());

        screen.Click(screen.Button("Trocar valor"));
        var field = Assert.Single(Fields());
        Assert.Equal("150", field.Text);
        Assert.Empty(screen.All<Button>(b => b.Content is "Trocar valor"));
        field.Focus();
        field.SelectAll();
        screen.Window.KeyTextInput("175");
        screen.Pump();
        Assert.Equal(("175", true), (detail.Groups[0].Changes[0].Text, detail.HasEdits));

        screen.Click(screen.Button("Voltar ao valor do mod"));
        Assert.Empty(Fields());
        Assert.Equal(("150", false), (detail.Groups[0].Changes[0].Text, detail.HasEdits));
        screen.Button("Trocar valor");
        screen.AssertNoBindingErrors();

        IEnumerable<TextBox> Fields() => screen.All<TextBox>(t => AutomationProperties.GetName(t) == "Valor no pacote");
    }

    [Fact]
    public async Task Linhas_inteiras_nao_tem_valor_para_trocar()
    {
        var (_, mods, _) = await OpenAsync();
        var detail = await SelectAsync(mods, "Eve-All-in-One-Mod_P");
        detail.Groups[1].ShowsChanges = true;

        Assert.False(detail.Groups[1].Changes[0].CanEdit);
        Assert.False(detail.Groups[1].Changes[0].ShowEditButton);
    }

    [Fact]
    public async Task Grupo_grande_mostra_as_mudancas_aos_poucos()
    {
        var many = Enumerable.Range(0, 120).Select(i => Samples.Set(Samples.Effects, $"Row{i:000}", "Value", 1, 2)).ToArray();
        var (_, mods, _) = await OpenAsync(kit => kit.Diffs["CombatOverhaul_P"] = Samples.Diff(kit.Mods[1], Samples.Group("Muitas", many)));
        var detail = await SelectAsync(mods, "CombatOverhaul_P");
        var group = detail.Groups[0];

        group.ShowsChanges = true;
        Assert.Equal(50, group.Changes.Count);
        Assert.Equal("Mostrar mais 50 de 70", group.MoreText);
        group.ShowMoreCommand.Execute(null);
        group.ShowMoreCommand.Execute(null);
        Assert.Equal(120, group.Changes.Count);
        Assert.Null(group.MoreText);
    }

    [AvaloniaFact]
    [Triggers("GroupView", "ShowMoreCommand")]
    public async Task O_botao_embaixo_das_mudancas_mostra_mais_delas()
    {
        var many = Enumerable.Range(0, 70).Select(i => Samples.Set(Samples.Effects, $"Row{i:000}", "Value", 1, 2)).ToArray();
        var (shell, mods, _) = await OpenAsync(kit => kit.Diffs["CombatOverhaul_P"] = Samples.Diff(kit.Mods[1], Samples.Group("Muitas", many)));
        using var screen = new Screen(shell);
        var group = (await SelectAsync(mods, "CombatOverhaul_P")).Groups[0];
        (group.IsOpen, group.ShowsChanges) = (true, true);
        screen.Pump();
        Assert.Equal(50, Places());

        screen.Click(screen.Find<Button>(b => (b.Content as TextBlock)?.Text == "Mostrar mais 20 de 20"));

        Assert.Equal(70, Places());
        Assert.Empty(screen.All<Button>(b => (b.Content as TextBlock)?.Text?.StartsWith("Mostrar mais", StringComparison.Ordinal) == true));
        screen.AssertNoBindingErrors();

        // As linhas da tabela que estão escritas, uma por mudança.
        int Places() => screen.All<SelectableTextBlock>(t => t.DataContext is ChangeViewModel change && t.Text == change.Place).Count();
    }

    [Fact]
    public async Task Mod_que_nao_e_pak_aparece_so_para_constar()
    {
        var (_, mods, _) = await OpenAsync();
        mods.Tab = 2;
        var detail = await SelectAsync(mods, "Teleport");

        Assert.False(detail.CanEdit);
        Assert.Empty(detail.Groups);
        Assert.Contains("Não dá para comparar nem editar", detail.Summary);
    }

    [Fact]
    public async Task Depois_de_instalar_o_mod_aberto_continua_pelo_conteudo()
    {
        var (shell, mods, kit) = await OpenAsync();
        var detail = await SelectAsync(mods, "Eve-All-in-One-Mod_P");
        detail.Groups[0].IsOn = false;

        // A instalação tirou o mod de ~mods: mesmo conteúdo, outro lugar.
        var moved = kit.Mods[0] with { Enabled = false, EnabledSource = ModPackage.InDisabledFolder };
        kit.Mods[0] = moved;
        shell.Refresh();
        await mods.ShowAsync();

        Assert.Same(detail, mods.Detail);
        Assert.Same(moved, detail.Item.Mod);
        Assert.False(detail.Groups[0].IsOn);
        Assert.Same(detail.Item, mods.Selected);
    }

    [Fact]
    public async Task Abrir_um_zip_mostra_o_mod_que_nao_esta_instalado()
    {
        var loose = Samples.Mod("Avulso_P", Samples.Effects) with { Enabled = false, EnabledSource = ModPackage.NotInstalled };
        var (shell, mods, kit) = await OpenAsync(kit => kit.Loose = loose);
        ((FakePlatform)typeof(ShellViewModel).GetField("_platform", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(shell)!).PickedMod = "/baixados/Avulso.zip";

        await mods.OpenFileCommand.ExecuteAsync(null);

        Assert.Equal("Avulso_P", mods.Selected!.Name);
        Assert.Equal("Avulso_P", mods.Detail!.Item.Name);
        Assert.Contains(loose, shell.LooseMods);
    }
}

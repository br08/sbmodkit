using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.VisualTree;
using SbModKit.App.ViewModels;
using SbModKit.App.Views;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Merge;
using SbModKit.Tests.Localization;
using SbModKit.Tests.Support;
using SbModKit.Workspace;

namespace SbModKit.Tests.Interface;

/// <summary>O que fica em volta das telas: as abas, a contagem e o perfil no topo, o rodapé com as teclas e a barra de título.</summary>
[Collection(LanguageCollection.Name)]
public sealed class NavigationScreenTests : AllScreens
{
    private const string Saved = "MEU CONJUNTO", Unsaved = "conjunto não guardado";

    /// <summary>A tecla foi usada por alguém. No Windows, a letra dela então não chega ao campo de texto.</summary>
    private bool _isUsed;

    [AvaloniaFact(Timeout = 60000)]
    [Triggers("ShellView", "OnPageChanged")]
    public async Task Q_e_E_passam_de_aba()
    {
        await FillAsync();
        await OpenAsync();
        Mods.Selected = Mods.Items.Single(i => i.Mod.Id == Alfa);
        await Screen.WaitAsync();
        Assert.Same(Mods, Tabs.SelectedItem);

        await PressAsync(PhysicalKey.E);
        Assert.IsType<DownloadsViewModel>(Shell.Page);
        Assert.Same(Shell.Page, Tabs.SelectedItem);
        await PressAsync(PhysicalKey.Q);
        Assert.Same(Mods, Shell.Page);
        Assert.Equal((Alfa, Alfa), (Mods.Selected?.Mod.Id, Mods.Detail?.Item.Mod.Id));

        // Depois da última vem a primeira, e o contrário.
        await PressAsync(PhysicalKey.Q);
        Assert.Same(Shell.Pages[^1], Shell.Page);
        await PressAsync(PhysicalKey.E);
        Assert.Same(Mods, Shell.Page);
        // Com o teclado numa aba, ele acompanha a que abriu: senão, as setas partiriam da antiga.
        TabOf<ModsViewModel>().Focus();
        await PressAsync(PhysicalKey.E);
        Assert.True(TabOf<DownloadsViewModel>().IsFocused);

        // Com Ctrl, Alt ou Shift, a tecla é outra coisa.
        foreach (var modifier in new[] { RawInputModifiers.Control, RawInputModifiers.Alt, RawInputModifiers.Shift })
        {
            await PressAsync(PhysicalKey.E, modifier);
            Assert.IsType<DownloadsViewModel>(Shell.Page);
        }
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaTheory(Timeout = 60000)]
    [InlineData("campo de texto")]
    [InlineData("lista aberta")]
    [InlineData("confirmação aberta")]
    [InlineData("algo em andamento")]
    [InlineData("jogo não encontrado")]
    public async Task As_teclas_nao_valem_onde_atrapalham(string where)
    {
        await FillAsync();
        await OpenAsync();
        Mods.Selected = Mods.Items.Single(i => i.Mod.Id == Alfa);
        await Screen.WaitAsync();
        // Antes, elas valem.
        await PressAsync(PhysicalKey.Q);
        Assert.NotSame(Mods, Shell.Page);
        await PressAsync(PhysicalKey.E);
        var gate = new TaskCompletionSource();
        Task? busy = null;
        switch (where)
        {
            case "campo de texto":
                Screen.Find<TextBox>(t => t.Name == "Search").Focus();
                break;
            case "lista aberta":
                Screen.Click(Screen.Find<ComboBox>(c => c.ItemsSource == Shell.Languages));
                break;
            case "confirmação aberta":
                await Shell.ToggleModAsync(_kit.Mods.Single(m => m.Id == Alfa), isOn: false);
                break;
            case "algo em andamento":
                busy = Shell.RunAsync("…", _ => gate.Task);
                break;
            default:
                Shell.StartError = "MOTIVO";
                break;
        }
        Screen.Pump();
        var scans = _kit.Scans;

        foreach (var key in new[] { PhysicalKey.Q, PhysicalKey.E, PhysicalKey.F2, PhysicalKey.F5 })
        {
            Screen.Window.KeyPressQwerty(key, RawInputModifiers.None);
            Screen.Pump();
            Assert.Same(Mods, Shell.Page);
            Assert.Equal((scans, false), (_kit.Scans, Mods.Detail!.Rename.IsOpen));
        }

        if (where == "campo de texto")
        {
            await PressAsync(PhysicalKey.E);
            Assert.Equal("e", Mods.Query);
        }
        if (where == "confirmação aberta")
        {
            // As dela valem.
            Assert.NotNull(Shell.SwitchDialog);
            await PressAsync(PhysicalKey.Escape);
            Assert.Null(Shell.SwitchDialog);
        }
        if (busy is not null)
        {
            gate.SetResult();
            await busy;
        }
        Screen.AssertNoBindingErrors();
    }

    /// <summary>Sem isto, quem clicasse num campo uma vez só voltaria a usar as teclas depois de clicar numa aba.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Sai_se_do_campo_com_um_clique_fora_dele_ou_com_Esc()
    {
        await FillAsync();
        await OpenAsync();
        Mods.Selected = Mods.Items.Single(i => i.Mod.Id == Alfa);
        await Screen.WaitAsync();
        // Um texto, um lugar vazio, a barra de rolagem, um mod da lista e a barra de título, que o Windows só entrega no botão direito.
        foreach (var (place, leave) in new (string, Action)[]
        {
            ("um texto da tela", () => ClickAt(AreaOf(Screen.Find<TextBlock>(t => t.Text == Mods.Summary)).Center)),
            ("o canto vazio", () => ClickAt(new Point(8, 400))),
            ("a barra de rolagem", () => ClickAt(AreaOf(Screen.All<ScrollBar>(b => b.Orientation == Orientation.Vertical && b.FindAncestorOfType<ListBox>() is not null).First()).Center)),
            ("um mod da lista", () => Screen.Click(Screen.All<ListBoxItem>(i => i.DataContext is ModItem).First())),
            ("a barra de título", () => ClickAt(new Point(300, 10), MouseButton.Right)),
            ("Esc", () => Screen.Window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None)),
        })
        {
            // Outro clique dentro dele não o larga, e a letra é digitada.
            var field = Screen.Find<TextBox>(t => t.Name == "Search");
            Screen.Click(field);
            Screen.Click(field);
            await PressAsync(PhysicalKey.E);
            Assert.Equal((true, "e"), (field.IsFocused, Mods.Query));
            Assert.Same(Mods, Shell.Page);
            Mods.Query = "";
            await Screen.WaitAsync();

            leave();
            Screen.Pump();
            Assert.False(field.IsFocused, $"{place}: o cursor continua no campo.");
            await PressAsync(PhysicalKey.E);
            Assert.True(Shell.Page is DownloadsViewModel, $"{place}: a tecla não trocou de aba.");
            await PressAsync(PhysicalKey.Q);
            Assert.Equal((true, ""), (Shell.Page == Mods, Mods.Query));
        }

        // O menu do próprio campo, como o de colar, não o larga.
        var search = Screen.Find<TextBox>(t => t.Name == "Search");
        Screen.Click(search);
        ClickAt(AreaOf(search).Center, MouseButton.Right);
        Screen.Click(Screen.All<MenuItem>(i => i.IsEffectivelyEnabled).Single());
        await Screen.WaitAsync();
        Assert.True(search.IsFocused);

        // Na revisão de uma junção, o primeiro Esc sai do campo, e o segundo volta à escolha dos mods.
        await Shell.MergeAsync([.. _kit.Mods.Where(m => m.Id is Alfa or Beta)]);
        await Screen.WaitAsync();
        Screen.Click(Screen.Find<TextBox>(t => t.Text == Merge.PackageName));
        await PressAsync(PhysicalKey.Escape);
        Assert.True(Merge.IsReviewing);
        await PressAsync(PhysicalKey.Escape);
        Assert.False(Merge.IsReviewing);
        Screen.AssertNoBindingErrors();
    }

    /// <summary>Com o instalador de verdade: 88 mods em <c>~mods</c> e 56 em <c>~mods_disabled</c>.</summary>
    [AvaloniaFact(Timeout = 60000)]
    [Triggers("ShellView", "OnStatusClick")]
    public async Task O_topo_diz_quantos_estao_ligados_e_o_perfil()
    {
        for (var i = 1; i <= 144; i++) DiskMods.Add(_kit.Game, $"M{i:000}/M{i:000}_P", $"m{i}", i <= 88 ? "~mods" : "~mods_disabled");
        await _kit.SaveProfileAsync(Saved, false, CancellationToken.None);
        await OpenAsync();
        Screen.Save("90-topo-e-rodape");
        Assert.Equal(["88", "de 144 ligados", Saved], TopTexts());
        Assert.Equal($"88 de 144 mods em pak ligados, como no perfil {Saved}. Clique para ver os perfis.", ToolTip.GetTip(Status));
        Assert.Equal(ToolTip.GetTip(Status), AutomationProperties.GetName(Status));

        Mods.Selected = Mods.Items.Single(i => i.Mod.Name == "M001_P");
        await Screen.WaitAsync();
        await FlipAsync();
        Assert.Equal(["87", "de 144 ligados", Unsaved], TopTexts());
        await FlipAsync();
        Assert.Equal(["88", "de 144 ligados", Saved], TopTexts());

        // Falta um mod do perfil: o conjunto é o dele, com uma diferença. Quem mexeu na pasta não foi a janela, e F5 lê de novo.
        Directory.Delete(Path.Combine(_kit.Game.Mods, "M002"), recursive: true);
        await PressAsync(PhysicalKey.F5);
        Assert.Equal(["87", "de 143 ligados", $"{Saved}, com diferenças"], TopTexts());

        // Um clique leva aos perfis, e o que muda lá também muda no topo.
        Screen.Click(Status);
        await Screen.WaitAsync();
        var profiles = Assert.IsType<ProfilesViewModel>(Shell.Page);
        await profiles.Profiles.Single().DeleteCommand.ExecuteAsync(null);
        await Screen.WaitAsync();
        Assert.Equal(["87", "de 143 ligados", Unsaved], TopTexts());
        profiles.NewName = "OUTRO";
        await profiles.SaveCommand.ExecuteAsync(null);
        await Screen.WaitAsync();
        Assert.Equal(["87", "de 143 ligados", "OUTRO"], TopTexts());
        Screen.AssertNoBindingErrors();

        async Task FlipAsync()
        {
            Screen.Click(Screen.Find<ToggleSwitch>(t => t.Name == "Power"));
            await Screen.WaitAsync();
            // O topo é lido depois, sem cobrir a tela.
            await Shell.StatusReading;
            Screen.Pump();
        }
    }

    /// <summary>Guardar o conjunto na confirmação de uma troca também muda o topo, ainda que o usuário desista da troca.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Guardar_o_conjunto_antes_de_trocar_muda_o_perfil_do_topo()
    {
        DiskMods.Add(_kit.Game, "A/A_P", "a");
        await _kit.SaveProfileAsync("SÓ O A", false, CancellationToken.None);
        DiskMods.Add(_kit.Game, "B/B_P", "b");
        await OpenAsync();
        Assert.Equal(["2", "de 2 ligados", Unsaved], TopTexts());

        await Shell.SwitchProfileAsync("SÓ O A");
        Shell.SwitchDialog!.SaveName = "OS DOIS";
        await Shell.SwitchDialog.SaveCommand.ExecuteAsync(null);
        Shell.SwitchDialog.CancelCommand.Execute(null);
        await Screen.WaitAsync();

        Assert.Equal(["2", "de 2 ligados", "OS DOIS"], TopTexts());
    }

    /// <summary>Sem saber quantos são, o topo não diz um número que pode estar velho.</summary>
    [AvaloniaTheory(Timeout = 60000)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Uma_leitura_que_nao_termina_tira_a_contagem_do_topo(bool isCanceled)
    {
        await FillAsync();
        await OpenAsync();
        Assert.True(Status.IsVisible);

        _kit.Gate = new TaskCompletionSource();
        if (!isCanceled) _kit.Gate.SetException(new WorkspaceException("Falta a pasta dos mods."));
        var reading = PressAsync(PhysicalKey.F5);
        if (isCanceled) Shell.CancelRunningCommand.Execute(null);
        await reading;
        Assert.Equal(isCanceled ? "Cancelado." : "Falta a pasta dos mods.", Shell.Notice?.Text);
        Assert.Empty(Screen.All<Button>(b => b.Name == "Status"));

        _kit.Gate = null;
        await PressAsync(PhysicalKey.F5);
        Assert.True(Status.IsVisible);
        Screen.AssertNoBindingErrors();
    }

    /// <summary>
    /// Ler os perfis é planejar uma troca para cada um: com 160 mods e 3 perfis, leva de 1,3 a 2 segundos no Windows. O topo os lê uma
    /// vez ao abrir e uma a cada mudança, e não a cada aba.
    /// </summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task O_topo_le_os_perfis_uma_vez_por_mudanca()
    {
        await FillAsync();
        await OpenAsync();
        Assert.Equal(1, _kit.ProfileReads);
        await GoAroundAsync();
        // Mais a da própria tela Perfis, ao aparecer.
        Assert.Equal(2, _kit.ProfileReads);

        // Em Perfis, a leitura da tela serve para o topo; nas outras, só o topo os lê.
        foreach (var page in Shell.Pages)
        {
            await ShowAsync(page);
            var before = _kit.ProfileReads;
            await PressAsync(PhysicalKey.F5);
            Assert.Equal((page.Title, before + 1), (page.Title, _kit.ProfileReads));
        }

        await ShowAsync(Mods);
        var reads = _kit.ProfileReads;
        Shell.Refresh();
        await GoAroundAsync();
        Assert.Equal(reads + 2, _kit.ProfileReads);

        async Task GoAroundAsync()
        {
            foreach (var page in Shell.Pages.Skip(1).Append(Mods)) await ShowAsync(page);
        }
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task Um_ponto_marca_a_aba_que_pede_atencao()
    {
        await FillAsync();
        await OpenAsync();
        Assert.Equal(["Pacotes: 1 pacote foi feito para uma versão anterior do jogo."], Marked());
        Screen.Save("91-aba-com-ponto");

        // Uma instalação que parou no meio aparece nas duas telas em que se vê e se desfaz algo.
        _kit.Installations.Add(("/r.json", new InstallRecord { Package = "METADE_P", StartedAt = DateTimeOffset.Now, Disabled = [], Steps = [] }));
        _kit.Interruption = "PAROU NO MEIO.";
        await PressAsync(PhysicalKey.F5);
        Assert.Equal(["Pacotes: 1 pacote foi feito para uma versão anterior do jogo. Uma instalação parou no meio.", "Perfis: PAROU NO MEIO."], Marked());
        // Sem poder comparar com os perfis, o topo não diz que o conjunto não está guardado.
        Assert.Equal(2, TopTexts().Count);

        _kit.Installations.Clear();
        _kit.Interruption = null;
        _kit.Packages.RemoveAll(p => !p.IsCurrent);
        await PressAsync(PhysicalKey.F5);
        Assert.Empty(Marked());
        Screen.AssertNoBindingErrors();

        // Quem não vê o ponto ouve o mesmo, no nome da aba.
        List<string> Marked()
        {
            var tabs = AllTabs();
            Assert.Equal(6, tabs.Count);
            var marked = tabs.Where(t => t.GetVisualDescendants().OfType<PathIcon>().Any(i => i.Classes.Contains("dot") && i.IsEffectivelyVisible)).ToList();
            Assert.All(tabs.Except(marked), t => Assert.Equal((null, ((PageViewModel)t.DataContext!).Title), (ToolTip.GetTip(t), AutomationProperties.GetName(t))));
            return [.. marked.Select(t =>
            {
                var name = AutomationProperties.GetName(t)!;
                Assert.Equal(((PageViewModel)t.DataContext!).Title + ": " + ToolTip.GetTip(t), name);
                return name;
            })];
        }
    }

    /// <summary>
    /// Só ficam parados o nome do mod e os botões dele, no alto, e o cartão de Gerar pacote, embaixo. O resto rola, e quem abre outro
    /// mod, ou o campo do nome, o vê do começo.
    /// </summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Outro_mod_abre_no_comeco_e_F2_mostra_o_campo_do_nome()
    {
        await FillAsync();
        // Os dois com tanta coisa que nenhum cabe inteiro na janela.
        var compare = _kit.Compare!;
        _kit.Compare = mod => compare(mod.Id == Beta ? _kit.Mods.Single(m => m.Id == Alfa) : mod);
        // Numa janela estreita, os grupos abrem na própria lista.
        await OpenAsync(width: 960, height: 600);
        Mods.Selected = Mods.Items.Single(i => i.Mod.Id == Alfa);
        await Screen.WaitAsync();
        foreach (var group in Mods.Detail!.Groups) (group.IsOpen, group.ShowsChanges) = (true, true);
        Screen.Pump();
        Scroll.ScrollToEnd();
        Screen.Pump();
        Assert.True(Scroll.Offset.Y > 500);

        await PressAsync(PhysicalKey.F2);
        var field = Assert.IsType<TextBox>(Screen.Window.FocusManager!.GetFocusedElement());
        Assert.True(AreaOf(Scroll).Contains(AreaOf(field)), $"O campo está em {AreaOf(field)}, e a parte que rola, em {AreaOf(Scroll)}.");
        await PressAsync(PhysicalKey.Escape);

        // Lido de novo, o mesmo mod continua onde estava.
        foreach (var group in Mods.Detail.Groups) (group.IsOpen, group.ShowsChanges) = (true, true);
        Screen.Pump();
        Scroll.Offset = new Vector(0, 40);
        await PressAsync(PhysicalKey.F5);
        Assert.Equal(40, Scroll.Offset.Y);
        Mods.Selected = Mods.Items.Single(i => i.Mod.Id == Beta);
        await Screen.WaitAsync();
        Assert.Equal((true, 0), (Scroll.Extent.Height > Scroll.Viewport.Height + 40, Scroll.Offset.Y));
    }

    /// <summary>Numa janela larga, o grupo escolhido fica ao lado da lista, um por vez. Numa estreita, ele abre na própria lista, e vários podem ficar abertos.</summary>
    [AvaloniaFact(Timeout = 60000)]
    [Triggers("ModDetailView", "OnGroupClicked")]
    public async Task O_grupo_escolhido_abre_ao_lado_e_na_janela_estreita_dentro_da_lista()
    {
        await FillAsync();
        await OpenAsync();
        Mods.Selected = Mods.Items.Single(i => i.Mod.Id == Alfa);
        await Screen.WaitAsync();
        var groups = Mods.Detail!.Groups;
        Assert.Empty(Shown());
        Screen.Find<TextBlock>(t => t.Text == "Escolha um grupo para ver o que ele faz.");
        Screen.Find<TextBlock>(t => t.Text == "O que ele muda");

        // Um segundo clique no mesmo não o fecha: não haveria o que pôr no lugar.
        foreach (var (group, clicks) in new[] { (groups[1], 1), (groups[0], 2) })
        {
            for (var i = 0; i < clicks; i++) ClickAt(AreaOf(HeaderOf(group)).Center);
            var view = Assert.Single(Shown());
            Assert.Same(group, view.DataContext);
            Assert.True(AreaOf(view).X > AreaOf(HeaderOf(group)).Right, $"O grupo está em {AreaOf(view)}, e a linha dele, em {AreaOf(HeaderOf(group))}.");
            // O que se vê é o que ele faz, e não só o título.
            Assert.Contains(view.GetVisualDescendants().OfType<OutlineView>(), o => o.DataContext == group.Explanation && o.IsEffectivelyVisible && o.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text ?? t.Inlines?.Text)));
        }

        // O que estava aberto continua, agora dentro da linha dele, e outro abre junto.
        (Screen.Window.Width, Screen.Window.Height) = (960, 600);
        Screen.Pump();
        Assert.Same(groups[0], Assert.Single(Shown()).DataContext);
        HeaderOf(groups[1]).BringIntoView();
        Screen.Pump();
        ClickAt(AreaOf(HeaderOf(groups[1])).Center);
        await Screen.ReleaseAsync(HeaderOf(groups[1]));
        Assert.Equal([groups[0], groups[1]], Shown().OrderBy(v => AreaOf(v).Y).Select(v => v.DataContext));
        // Cada um fica logo abaixo da linha dele, e o primeiro, acima da linha do seguinte.
        Assert.All(Shown(), v => Assert.InRange(AreaOf(v).Y - AreaOf(HeaderOf((GroupViewModel)v.DataContext!)).Bottom, 0, 30));
        Assert.True(AreaOf(Shown().Single(v => v.DataContext == groups[0])).Bottom <= AreaOf(HeaderOf(groups[1])).Y);
        foreach (var view in Shown()) Assert.InRange(AreaOf(view).X, AreaOf(HeaderOf((GroupViewModel)view.DataContext!)).X - 1, AreaOf(HeaderOf((GroupViewModel)view.DataContext!)).X + 1);
        Screen.AssertNoBindingErrors();

        List<GroupView> Shown() => Screen.All<GroupView>().ToList();

        ToggleButton HeaderOf(GroupViewModel group) => Screen.Find<ToggleButton>(b => b.DataContext == group && AutomationProperties.GetName(b) == group.Title);
    }

    /// <summary>Nas telas com o escolhido ao lado da lista, outro item abre do começo. O de Mods está em <see cref="Outro_mod_abre_no_comeco_e_F2_mostra_o_campo_do_nome"/>.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Outro_item_da_lista_abre_no_comeco()
    {
        await FillAsync();
        await OpenAsync();
        await CheckAsync(PageOf<DownloadsViewModel>(), p => p.Items, (p, item) => p.Selected = item);
        await CheckAsync(PageOf<SharedViewModel>(), p => p.Groups, (p, item) => p.Selected = item);
        await CheckAsync(PageOf<PackagesViewModel>(), p => p.Packages, (p, item) => p.Selected = item);
        await CheckAsync(PageOf<ProfilesViewModel>(), p => p.Profiles, (p, item) => p.Selected = item);
        Screen.AssertNoBindingErrors();

        async Task CheckAsync<TPage, TItem>(TPage page, Func<TPage, IReadOnlyList<TItem>> items, Action<TPage, TItem> select)
            where TPage : PageViewModel
        {
            await ShowAsync(page);
            select(page, items(page)[0]);
            Screen.Pump();
            Shorten();
            Scroll.ScrollToEnd();
            Screen.Pump();
            var end = Scroll.Offset.Y;
            Assert.True(end > 20, $"Em {page.GetType().Name}, o item só rola {end} pontos.");

            select(page, items(page)[1]);
            Screen.Pump();
            Assert.Equal((page, true, 0), (page, Scroll.Extent.Height > Scroll.Viewport.Height + 20, Scroll.Offset.Y));
        }

        // Baixa assim, a parte que rola não mostra inteiro nem o menor dos itens.
        void Shorten()
        {
            Scroll.MaxHeight = 40;
            Screen.Pump();
        }
    }

    /// <summary>A mesma rolagem, ao lado da lista, serve para todos os grupos: outro grupo abre do começo.</summary>
    [AvaloniaFact(Timeout = 60000)]
    [Triggers("ModDetailView", "OnShownChanged")]
    public async Task Outro_grupo_abre_no_comeco()
    {
        await FillAsync();
        await OpenAsync(height: 600);
        Mods.Selected = Mods.Items.Single(i => i.Mod.Id == Alfa);
        await Screen.WaitAsync();
        var groups = Mods.Detail!.Groups;
        foreach (var group in groups) group.ShowsChanges = true;
        Open(groups[0]);
        Side.ScrollToEnd();
        Screen.Pump();
        var end = Side.Offset.Y;
        Assert.True(end > 20, $"O grupo só rola {end} pontos.");

        // Clicado de novo, o mesmo grupo fica onde está.
        Open(groups[0]);
        Assert.Equal(end, Side.Offset.Y);

        Open(groups[1]);
        Assert.Same(groups[1], Side.DataContext);
        Assert.Equal((true, 0), (Side.Extent.Height > Side.Viewport.Height + 20, Side.Offset.Y));
        Screen.AssertNoBindingErrors();

        void Open(GroupViewModel group) => Screen.Click(Screen.Find<ToggleButton>(b => b.DataContext == group && AutomationProperties.GetName(b) == group.Title));
    }

    [AvaloniaFact(Timeout = 60000)]
    [Triggers("ShellView", "Command")]
    public async Task O_rodape_mostra_as_teclas_da_tela_e_cada_uma_e_um_botao()
    {
        await FillAsync();
        await OpenAsync();
        Assert.Equal(["F5 Ler de novo"], Keys());
        Mods.Selected = Mods.Items.Single(i => i.Mod.Id == Alfa);
        await Screen.WaitAsync();
        Assert.Equal(["F2 Mudar o nome", "F5 Ler de novo"], Keys());

        // F2 abre o nome do que está aberto: um mod, um pacote ou um perfil.
        foreach (var (page, field, name) in new (PageViewModel, string, string)[] { (Mods, "Nome novo", "ALFA_P"), (PageOf<PackagesViewModel>(), "Nome novo", "OMEGA_P"), (PageOf<ProfilesViewModel>(), "Nome novo do perfil", "DOIS") })
        {
            await ShowAsync(page);
            if (page is PackagesViewModel packages) packages.Selected = packages.Packages.Single(p => p.Name == name);
            if (page is ProfilesViewModel profiles) profiles.Selected = profiles.Profiles.Single(p => p.Name == name);
            Screen.Pump();
            Assert.Equal(["F2 Mudar o nome", "F5 Ler de novo"], Keys());
            foreach (var useMouse in new[] { false, true })
            {
                Assert.Empty(Fields());
                await UseAsync(PhysicalKey.F2, useMouse);
                // O campo já está com o teclado, e Esc desiste.
                Assert.Same(Assert.Single(Fields()), Screen.Window.FocusManager!.GetFocusedElement());
                Assert.Equal(name, Fields().Single().Text);
                await PressAsync(PhysicalKey.Escape);
            }
            Assert.Empty(Fields());

            IEnumerable<TextBox> Fields() => Screen.All<TextBox>(t => AutomationProperties.GetName(t) == field);
        }
        foreach (var page in Shell.Pages)
        {
            await ShowAsync(page);
            Assert.EndsWith("F5 Ler de novo", string.Join('\n', Keys()));
            foreach (var useMouse in new[] { false, true })
            {
                var rereads = _kit.Rereads;
                await UseAsync(PhysicalKey.F5, useMouse);
                Assert.True(_kit.Rereads > rereads, $"{page.Title} não foi lida de novo.");
            }
        }

        // Sem a pasta dos downloads, a tela não tem o que ler, mas o topo, sim.
        _kit.DownloadsFolder = null;
        await ShowAsync(PageOf<DownloadsViewModel>());
        var before = _kit.Rereads;
        await PressAsync(PhysicalKey.F5);
        Assert.Equal((true, before + 1), (PageOf<DownloadsViewModel>().NeedsFolder, _kit.Rereads));

        // Na revisão de uma junção, Esc volta à escolha dos mods, com o que já foi decidido.
        await Shell.MergeAsync([.. _kit.Mods.Where(m => m.Id is Alfa or Beta)]);
        await Screen.WaitAsync();
        foreach (var useMouse in new[] { false, true })
        {
            Assert.Equal(["N Próximo sem decisão", "Esc Escolher outros mods"], Keys());
            await UseAsync(PhysicalKey.Escape, useMouse);
            Assert.False(Merge.IsReviewing);
            Assert.Equal(["F5 Ler de novo"], Keys());
            Merge.IsReviewing = true;
            Screen.Pump();
        }
        Screen.AssertNoBindingErrors();

        List<string> Keys() => [.. KeyButtons().Select(b => string.Join(' ', b.GetVisualDescendants().OfType<TextBlock>().Select(TextOf)))];

        IEnumerable<Button> KeyButtons() => Screen.All<Button>(b => b.Classes.Contains("key"));

        async Task UseAsync(PhysicalKey key, bool useMouse)
        {
            if (!useMouse)
            {
                await PressAsync(key);
                return;
            }
            Screen.Click(KeyButtons().Single(b => b.GetVisualDescendants().OfType<TextBlock>().First().Text == (key == PhysicalKey.Escape ? "Esc" : key.ToString())));
            await Screen.WaitAsync();
        }
    }

    /// <summary>
    /// De larga a estreita, em cada idioma: o que sai do topo, e em que ordem. Nestes dois, a barrinha cabe até na menor janela, e por
    /// isso o teste vai além dela: um idioma com nomes mais compridos nas abas chegaria lá antes.
    /// </summary>
    [AvaloniaTheory(Timeout = 120000)]
    [InlineData("en")]
    [InlineData("pt-BR")]
    public async Task Em_janela_estreita_o_perfil_sai_antes_da_barrinha_e_as_abas_ficam(string code)
    {
        File.WriteAllText(SettingsFile, $$"""{ "language": "{{code}}" }""");
        for (var i = 1; i <= 144; i++) DiskMods.Add(_kit.Game, $"M{i:000}/M{i:000}_P", $"m{i}");
        await _kit.SaveProfileAsync("UM NOME DE PERFIL BEM MAIS COMPRIDO DO QUE CABE", false, CancellationToken.None);
        await OpenAsync(LanguageCollection.All);
        var smallest = (int)Screen.Window.MinWidth;
        Assert.Equal(960, smallest);
        Screen.Window.MinWidth = 0;
        var seen = new List<(bool Profile, bool Bar)>();
        for (var width = 1280; width >= smallest || (seen[^1].Bar && width > 800); width -= 20)
        {
            Screen.Window.Width = width;
            Screen.Pump();
            var tabs = AllTabs().ConvertAll(AreaOf);
            var status = AreaOf(Status);
            Assert.Equal(6, tabs.Count);
            Assert.Single(tabs.Select(t => t.Y).Distinct());
            Assert.True(tabs.Max(t => t.Right) < status.X, $"Em {width}, as abas vão até {tabs.Max(t => t.Right)}, e a contagem começa em {status.X}.");
            Assert.True(status.Right <= width, $"Em {width}, a contagem vai até {status.Right}.");
            Assert.All(Status.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible), t => Assert.True(AreaOf(t).Right <= status.Right + 1 && t.Bounds.Width >= 20));
            Assert.Contains(TopTexts(), t => t == "144");
            var now = (IsShown("Profile"), IsShown("Bar"));
            if (seen.Count == 0 || seen[^1] != now) seen.Add(now);
        }

        // Nunca o perfil sem a barrinha, e o que saiu não volta.
        Assert.Equal([(true, true), (false, true), (false, false)], seen);

        bool IsShown(string name) => Screen.All<Control>(c => c.Name == name).Any();
    }

    /// <summary>
    /// Ao apertar um botão, o Avalonia prende o mouse à janela, e o Windows então conta o soltar como um clique dentro dela. O menu da
    /// janela só abre se o soltar for contado na barra de título.
    /// </summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task O_botao_direito_na_barra_de_titulo_nao_prende_o_mouse()
    {
        await FillAsync();
        await OpenAsync();
        IPointer? pointer = null;
        Screen.Window.AddHandler(InputElement.PointerPressedEvent, (_, e) => pointer = e.Pointer, RoutingStrategies.Tunnel);

        Assert.True(IsHeldAt(new Point(300, 400)));
        Assert.False(IsHeldAt(new Point(300, 10)));
        Assert.False(IsHeldAt(AreaOf(Screen.Find<TextBlock>(t => t.Text == "SBModKit")).Center));

        bool IsHeldAt(Point point)
        {
            Screen.Window.MouseDown(point, MouseButton.Right);
            var isHeld = pointer!.Captured is not null;
            Screen.Window.MouseUp(point, MouseButton.Right);
            Screen.Pump();
            return isHeld;
        }
    }

    [AvaloniaFact(Timeout = 60000)]
    [Triggers("TitleBar", "OnClose", "OnMaximize", "OnMinimize")]
    public async Task A_barra_de_titulo_e_da_janela_e_fica_por_cima_de_tudo()
    {
        await FillAsync();
        await OpenAsync();
        var window = Screen.Window;
        Assert.True(window.ExtendClientAreaToDecorationsHint);
        Assert.Equal(TitleBarDecorations.None, WindowDrawnDecorations.GetTitleBarDecorations(window));

        // O Windows pergunta à janela o que há em cada ponto, e é por aqui que ele sabe onde se arrasta e quais são os botões dele.
        await Shell.ToggleModAsync(_kit.Mods.Single(m => m.Id == Alfa), isOn: false);
        Screen.Pump();
        Assert.False(Shell.IsFree);
        Assert.Equal(WindowDecorationsElementRole.TitleBar, RoleAt(new Point(window.Width / 2, 10)));
        Assert.Equal(WindowDecorationsElementRole.TitleBar, RoleAt(new Point(20, 10)));
        Assert.Equal(WindowDecorationsElementRole.None, RoleAt(new Point(window.Width / 2, 60)));
        Assert.Equal(
            [("Minimizar", WindowDecorationsElementRole.MinimizeButton), ("Maximizar", WindowDecorationsElementRole.MaximizeButton), ("Fechar", WindowDecorationsElementRole.CloseButton)],
            Buttons().Select(b => (AutomationProperties.GetName(b)!, RoleAt(AreaOf(b).Center))));
        // Eles são do mouse: no teclado, o Windows já tem Alt+F4 e Alt+Espaço.
        Assert.All(Buttons(), b => Assert.False(b.Focusable));

        Screen.Click(Buttons()[1]);
        Assert.Equal((WindowState.Maximized, "Restaurar"), (window.WindowState, AutomationProperties.GetName(Buttons()[1])));
        Screen.Click(Buttons()[1]);
        Assert.Equal((WindowState.Normal, "Maximizar"), (window.WindowState, AutomationProperties.GetName(Buttons()[1])));
        Screen.Click(Buttons()[0]);
        Assert.Equal(WindowState.Minimized, window.WindowState);
        window.WindowState = WindowState.Normal;

        // Fechar passa pela mesma conferência de sempre: com arquivos sendo movidos, a janela fica.
        var isClosed = false;
        window.Closed += (_, _) => isClosed = true;
        var gate = new TaskCompletionSource<bool>();
        _platform!.Running = gate.Task;
        var writing = Shell.SwitchDialog!.ConfirmCommand.ExecuteAsync(null);
        Assert.True(Shell.IsWritingGame);
        Screen.Click(Buttons()[2]);
        Assert.False(isClosed);
        gate.SetResult(true);
        await writing;
        Screen.Click(Buttons()[2]);
        Assert.True(isClosed);

        List<Button> Buttons() => [.. Screen.Find<Control>(c => c.Name == "TitleBar").GetVisualDescendants().OfType<Button>()];

        WindowDecorationsElementRole RoleAt(Point point) => ((Visual)window.InputHitTest(point)!).GetSelfAndVisualAncestors().Select(WindowDecorationProperties.GetElementRole).FirstOrDefault(r => r != WindowDecorationsElementRole.None);
    }

    private TabStrip Tabs => Screen.Find<TabStrip>(t => t.Classes.Contains("pages"));

    /// <summary>A parte que rola do mod aberto.</summary>
    private ScrollViewer Scroll => Screen.Find<ScrollViewer>(s => s.Name == "Scroll");

    /// <summary>A parte que rola do grupo aberto ao lado da lista.</summary>
    private ScrollViewer Side => Screen.Find<ScrollViewer>(s => s.Name == "SideScroll");

    private Button Status => Screen.Find<Button>(b => b.Name == "Status");

    private List<TabStripItem> AllTabs() => [.. Tabs.GetVisualDescendants().OfType<TabStripItem>()];

    private TabStripItem TabOf<T>() => AllTabs().Single(t => t.DataContext is T);

    private Rect AreaOf(Control control) => new(control.TranslatePoint(default, Screen.Window)!.Value, control.Bounds.Size);

    private void ClickAt(Point point, MouseButton button = MouseButton.Left)
    {
        Screen.Window.MouseMove(point);
        Screen.Window.MouseDown(point, button);
        Screen.Window.MouseUp(point, button);
        Screen.Pump();
    }

    private Task OpenAsync(int width = 1280, int height = 820) => OpenAsync(LanguageCollection.All, "pt-BR", width: width, height: height);

    /// <summary>O que o topo diz, da esquerda para a direita, à direita das abas.</summary>
    private List<string> TopTexts() => [.. Status.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(TextOf)];

    /// <summary>Aperta a tecla e, se ninguém a usou, digita a letra dela, como o Windows.</summary>
    private async Task PressAsync(PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        _isUsed = false;
        Screen.Window.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Bubble, handledEventsToo: true);
        Screen.Window.KeyPressQwerty(key, modifiers);
        Screen.Window.RemoveHandler(InputElement.KeyDownEvent, OnKeyDown);
        if (!_isUsed && key is >= PhysicalKey.A and <= PhysicalKey.Z && modifiers == RawInputModifiers.None) Screen.Window.KeyTextInput(key.ToString().ToLowerInvariant());
        Screen.Window.KeyReleaseQwerty(key, modifiers);
        await Screen.WaitAsync();

        void OnKeyDown(object? sender, KeyEventArgs e) => _isUsed = e.Handled;
    }
}

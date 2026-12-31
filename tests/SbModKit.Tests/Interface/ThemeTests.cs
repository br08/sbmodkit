using System.Text.RegularExpressions;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.VisualTree;
using SbModKit.App.ViewModels;
using SbModKit.App.Views;
using SbModKit.Tests.Localization;
using SbModKit.Tests.Support;

namespace SbModKit.Tests.Interface;

/// <summary>A aparência da janela: um tema só, o que dá para ler nele e as letras que vêm com ele.</summary>
[Collection(LanguageCollection.Name)]
public sealed partial class ThemeTests(GameFixture fixture) : AllScreens
{
    /// <summary>As letras do texto, do nome e da versão do jogo, e dos números, com o nome que cada arquivo dá à sua.</summary>
    private const string Letters = "Rajdhani", Names = "Michroma", Numbers = "Saira ExtraCondensed";

    /// <summary>Os estados de um controle, com as marcas que o Avalonia põe nele em cada um.</summary>
    public static TheoryData<string, string[]> States => new()
    {
        { "parado", [] },
        { "com o mouse em cima", [":pointerover"] },
        { "apertado", [":pointerover", ":pressed"] },
        { "em foco", [":focus", ":focus-visible"] },
        { "bloqueado", [":disabled"] },
    };

    /// <summary>
    /// A borda do planeta fica embaixo e à direita, em qualquer tamanho da janela. A rolagem não muda um texto de coluna, e os destes
    /// pontos da esquerda, onde estão as listas, nunca chegam a ela. Nem os do alto, com as abas e o começo das telas, que não rolam.
    /// </summary>
    private const int LeftWidth = 600, HeaderHeight = 400;

    /// <summary>
    /// A cor do pedaço mais claro da imagem de fundo: em qualquer lugar da janela, e só onde a borda do planeta não chega. A imagem
    /// cresce com a janela, e a borda clareia: por isso ela é olhada na menor, na de quando se abre, numa alta e nas que ocupam telas até 4K.
    /// </summary>
    private static readonly Lazy<(Color Anywhere, Color AwayFromEdge)> Lightest = new(() =>
    {
        var (anywhere, away) = (new List<Color>(), new List<Color>());
        foreach (var size in new[] { new Size(960, 600), new Size(1280, 820), new Size(1280, 2000), new Size(1920, 1080), new Size(2560, 1440), new Size(3840, 2160) })
        {
            var window = new MainWindow { Width = size.Width, Height = size.Height, Content = new Image { Classes = { "space" } } };
            window.Show();
            anywhere.Add(Contrast.LightestBlock(window, new Rect(size)));
            away.Add(Contrast.LightestBlock(window, new Rect(0, 0, LeftWidth, size.Height)));
            away.Add(Contrast.LightestBlock(window, new Rect(0, 0, size.Width, HeaderHeight)));
            window.Close();
        }
        return (anywhere.MaxBy(Contrast.Luminance), away.MaxBy(Contrast.Luminance));
    });

    /// <summary>Sem uma janela de verdade, o Avalonia faz o papel de um Windows no tema claro.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task O_tema_e_sempre_o_escuro()
    {
        await FillAsync();
        await OpenAsync(LanguageCollection.All);
        Assert.Equal(PlatformThemeVariant.Light, Application.Current!.PlatformSettings!.GetColorValues().ThemeVariant);

        foreach (var page in Shell.Pages)
        {
            await ShowAsync(page);
            Screen.AssertDark();
        }
        Screen.AssertNoBindingErrors();
    }

    /// <summary>Na altura em que a janela abre, com a imagem de fundo no lugar de sempre, e numa em que cabe o que fica para rolar.</summary>
    [AvaloniaTheory(Timeout = 120000)]
    [InlineData(820)]
    [InlineData(2000)]
    public async Task Todo_texto_tem_contraste_com_o_fundo(int height)
    {
        File.WriteAllText(SettingsFile, """{ "language": "pt-BR" }""");
        await FillAsync();
        await OpenAsync(LanguageCollection.All);
        Screen.Window.Height = height;
        var seen = 0;

        await VisitAllAsync(() =>
        {
            var (count, problems) = Contrast.Measure([TopLayer(), TitleBar]);
            seen += count;
            return problems;
        });

        Assert.True(seen > 1000, $"Só {seen} textos, ícones e contornos foram medidos.");
    }

    /// <summary>
    /// A imagem de fundo fica parada, e o que rola passa por cima dela: um texto pode parar em qualquer lugar, também na borda do
    /// planeta. Aqui, no lugar da imagem, fica a cor do pedaço mais claro dela, e o que dá para ler assim dá em qualquer posição.
    /// </summary>
    [AvaloniaFact(Timeout = 120000)]
    public async Task Todo_texto_tem_contraste_em_qualquer_posicao_da_rolagem()
    {
        File.WriteAllText(SettingsFile, """{ "language": "pt-BR" }""");
        await FillAsync();
        await OpenAsync(LanguageCollection.All);
        var (anywhere, awayFromEdge) = Lightest.Value;
        var seen = 0;

        await VisitAllAsync(() =>
        {
            // A janela cresce até nada sobrar para rolar: o que ficasse escondido não seria medido.
            foreach (var scroll in Screen.All<ScrollViewer>().ToList()) scroll.SetValue(Layoutable.MaxHeightProperty, double.PositiveInfinity, BindingPriority.Animation);
            SetHeight(820);
            // Uma lista com itens de alturas diferentes só sabe a altura certa depois de criar os que faltam.
            for (var i = 0; i < 4 && Hidden() >= 1; i++) SetHeight(Screen.Window.Height + Hidden());
            Assert.True(Hidden() < 1, $"Ainda há {Hidden()} pontos para rolar.");

            Visual[] parts = [TopLayer(), TitleBar];
            Paint(Screen.Window, anywhere);
            var (count, problems) = Contrast.Measure(parts, c => !StaysAway(c));
            Paint(Screen.Window, awayFromEdge);
            var (countAway, problemsAway) = Contrast.Measure(parts, StaysAway);
            seen += count + countAway;
            return problems.Concat(problemsAway);
        });

        Assert.True(seen > 1000, $"Só {seen} textos, ícones e contornos foram medidos.");

        // Sem a pasta dos downloads, a tela não tem nada que role.
        double Hidden() => Math.Ceiling(Screen.All<ScrollViewer>().Select(s => s.Extent.Height - s.Viewport.Height).Append(0).Max());

        void SetHeight(double height)
        {
            Screen.Window.Height = height;
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        }

        // O que não rola mas fica mais embaixo, como um rodapé, é medido como se pudesse estar em qualquer lugar.
        bool StaysAway(Control control)
        {
            var end = control.TranslatePoint(new Point(control.Bounds.Width, control.Bounds.Height), Screen.Window)!.Value;
            return end.X <= LeftWidth || (end.Y <= HeaderHeight && !control.GetVisualAncestors().OfType<ScrollViewer>().Any(s => s.TemplatedParent is not TextBox));
        }
    }

    /// <summary>
    /// O que se seleciona para copiar: em cada tela, todos os textos de uma vez e, um por um, os campos preenchidos. A cor da seleção é
    /// opaca, e por isso tanto faz o que há atrás dela.
    /// </summary>
    [AvaloniaFact(Timeout = 120000)]
    public async Task Todo_texto_selecionado_tem_contraste()
    {
        File.WriteAllText(SettingsFile, """{ "language": "pt-BR" }""");
        await FillAsync();
        await OpenAsync(LanguageCollection.All);
        Screen.Window.Height = 2000;
        var highlight = Screen.ColorOf("TextControlSelectionHighlightColor");
        var fields = new HashSet<(Type? Place, string? Text)>();
        var (seen, pieces) = (0, new HashSet<string>());

        await VisitAllAsync(() =>
        {
            var shown = TopLayer().GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible).ToList();
            var selected = Contrast.Select(Screen.Window, [.. shown.OfType<SelectableTextBlock>()]).ToList();
            // Um campo perde a seleção quando o teclado vai para outro. O mesmo campo aparece em muitas telas.
            foreach (var field in shown.OfType<TextPresenter>().Where(f => f.Text is { Length: > 0 } && f.IsEffectivelyEnabled && fields.Add((f.FindAncestorOfType<UserControl>()?.GetType(), f.Text))))
            {
                selected.AddRange(Contrast.Select(Screen.Window, [field]));
            }
            seen += selected.Count;
            pieces.UnionWith(selected.Where(s => s.Run is not null).SelectMany(s => s.Run!.Classes));

            return [.. selected.Where(s => s.Behind != highlight).Select(s => $"\"{s.Text}\" não ficou na cor da seleção, e sim em {s.Behind}"),
                .. selected.Where(s => Contrast.Ratio(s.Ink, s.Behind) < Contrast.Text).Select(s => $"\"{s.Text}\", selecionado: {Contrast.Ratio(s.Ink, s.Behind):0.00} para 1, com {s.Ink} sobre {s.Behind}")];
        });

        Assert.True(seen > 300 && fields.Count > 5, $"Só {seen} trechos foram medidos, com {fields.Count} campos.");
        // Os trechos da árvore de mudanças têm cor própria, e cada uma foi vista.
        Assert.Superset(new HashSet<string> { "added", "removed", "key", "changed", "quiet", "number" }, pieces);
    }

    /// <summary>O bloco de uma chave anda pelo relógio. Medido no caminho, ele já saiu do lugar quando a janela é desenhada.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public void Uma_chave_so_e_medida_depois_de_parar()
    {
        var power = new ToggleSwitch { OnContent = "Ligado", OffContent = "Desligado", IsChecked = true };
        var window = new Window { Width = 300, Height = 120, Content = new StackPanel { Margin = new Thickness(24), Children = { power } } };
        window.Show();
        var knob = power.GetVisualDescendants().OfType<Panel>().Single(p => p.Name == "PART_MovingKnobs");
        var places = new HashSet<double>();
        for (var i = 0; i < 6; i++)
        {
            power.IsChecked = !power.IsChecked;
            var (seen, problems) = Contrast.Measure(window);
            Assert.True(seen >= 3, $"Só {seen} partes da chave foram medidas.");
            Assert.Empty(problems);
            places.Add(Canvas.GetLeft(knob));
        }
        window.Close();
        Assert.Equal([0, 33], places.Order());
    }

    /// <summary>O Avalonia só anima o que está visível: escondido no caminho, o bloco não chega nunca, e também não é medido.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public void Uma_chave_escondida_no_caminho_nao_prende_a_medicao()
    {
        var power = new ToggleSwitch { OnContent = "Ligado", OffContent = "Desligado", IsChecked = true };
        var window = new Window { Width = 300, Height = 120, Content = new StackPanel { Children = { new TextBlock { Text = "ALFA" }, power } } };
        window.Show();
        var knob = power.GetVisualDescendants().OfType<Panel>().Single(p => p.Name == "PART_MovingKnobs");
        Contrast.Measure(window);
        power.IsChecked = false;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        power.IsVisible = false;
        var (seen, problems) = Contrast.Measure(window);
        var place = Canvas.GetLeft(knob);
        window.Close();
        Assert.Equal(1, seen);
        Assert.Empty(problems);
        Assert.InRange(place, 0.1, 32.9);
    }

    [AvaloniaTheory(Timeout = 60000)]
    [MemberData(nameof(States))]
    public void Cada_peca_tem_contraste_em_cada_estado(string state, string[] marks)
    {
        var window = Show(Pieces());
        Directory.CreateDirectory(Screen.Folder);
        using (var frame = window.CaptureRenderedFrame()!) frame.Save(Path.Combine(Screen.Folder, $"0-pecas-{state.Replace(' ', '-')}.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        var (seen, problems) = Contrast.Measure(window);
        window.Close();

        // Com o pedaço mais claro da imagem atrás. O que rola fica num cartão, menos estas peças e alguns textos, como o de uma lista
        // vazia. O alto da janela, com as abas, a contagem e a barra de título, nunca chega lá. O que fica solto é bloqueado com a janela
        // inteira, atrás de uma confirmação, ou longe da borda, à esquerda ou no alto: por isso, bloqueado, ele só é medido com a imagem.
        var loose = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                new Button { Content = "Discreto", Classes = { "quiet" } }, new CheckBox { Content = "Marcada", IsChecked = true }, new CheckBox { Content = "Desmarcada" }, new Expander { Header = "Ver cada arquivo" },
                new TextBlock { Text = "Nada por aqui ainda." }, new TextBlock { Text = "Comparando com o jogo…", Classes = { "muted" } }, new TextBlock { Text = "Falta um mod.", Classes = { "warn" } },
            },
        };
        window = Show(new StackPanel { Children = { new Border { Classes = { "card" }, Child = Pieces() }, loose } });
        Paint(window, Lightest.Value.Anywhere);
        var (seenOnEdge, onEdge) = Contrast.Measure(window, c => !c.GetVisualAncestors().OfType<Control>().Any(a => a is TabStrip || a.Classes.Contains("status") || a.Classes.Contains("window") || (a == loose && marks.Contains(":disabled"))));
        window.Close();

        Assert.True(seen > 40 && seenOnEdge > 40, $"Só {seen} e {seenOnEdge} textos, ícones e contornos foram medidos.");
        Assert.True(problems.Count + onEdge.Count == 0, $"{state}:\n{string.Join('\n', problems.Concat(onEdge.Select(p => $"na parte mais clara: {p}")))}");

        Window Show(Control pieces)
        {
            var window = new Window { Width = 900, Height = 1200, Content = new Panel { Children = { new Image { Classes = { "space" } }, pieces } } };
            window.Show();
            foreach (var control in window.GetVisualDescendants().OfType<Control>().Where(c => c is Button or TextBox or ComboBox or ListBoxItem or TabStripItem).ToList())
            {
                if (marks.Contains(":disabled")) control.IsEnabled = false;
                foreach (var mark in marks) ((IPseudoClasses)control.Classes).Set(mark, true);
            }
            return window;
        }
    }

    /// <summary>
    /// O contorno que só o teclado mostra, com a tecla Tab de verdade, em tudo o que ela alcança. Ele é desenhado por cima, e não pode
    /// esconder nada do que está escrito. Um campo e uma lista que abre mudam a própria borda, que o teste dos estados mede.
    /// </summary>
    [AvaloniaTheory(Timeout = 120000)]
    [InlineData("as telas")]
    [InlineData("a revisão de uma junção")]
    [InlineData("a janela de instalar")]
    public async Task O_contorno_do_teclado_aparece_e_nao_cobre_nada(string where)
    {
        File.WriteAllText(SettingsFile, """{ "language": "pt-BR" }""");
        await FillAsync();
        await OpenAsync(LanguageCollection.All);
        Screen.Window.Height = 2000;
        var (kinds, wrong) = (new HashSet<string>(), new List<string>());
        if (where == "as telas")
        {
            foreach (var page in Shell.Pages)
            {
                await ShowAsync(page);
                if (page == Mods)
                {
                    Mods.Selected = Mods.Items.Single(i => i.Mod.Id == Alfa);
                    await Screen.WaitAsync();
                    foreach (var group in Mods.Detail!.Groups) (group.IsOpen, group.ShowsChanges) = (true, true);
                }
                GoAround();
            }
        }
        else
        {
            if (where == "a revisão de uma junção") await Shell.MergeAsync([.. _kit.Mods.Where(m => m.Id is Alfa or Beta)]);
            else await Shell.InstallAsync(Path.Combine(_kit.OutputFolder, "OMEGA_P"), ["NOTA"]);
            await Screen.WaitAsync();
            GoAround();
        }

        Assert.True(wrong.Count == 0, string.Join('\n', wrong));
        string[] expected = where switch
        {
            "as telas" => [nameof(Button), nameof(ToggleButton), nameof(ToggleSwitch), nameof(CheckBox), nameof(ListBoxItem), nameof(TabStripItem), nameof(SelectableTextBlock), nameof(OutlineTextBlock), nameof(HaloTextBlock), nameof(TextBox), nameof(ComboBox)],
            "a revisão de uma junção" => [nameof(RadioButton)],
            _ => [nameof(Button), nameof(ToggleButton)],
        };
        Assert.Superset(expected.ToHashSet(), kinds);

        void GoAround()
        {
            Screen.Pump();
            var seen = new HashSet<Control>();
            while (true)
            {
                Screen.Window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
                Screen.Window.KeyRelease(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
                Screen.Pump();
                if (Screen.Window.FocusManager!.GetFocusedElement() is not Control focused || !seen.Add(focused)) return;
                kinds.Add(focused.GetType().Name);
                if (focused is TextBox or ComboBox) continue;
                var name = $"{focused.GetType().Name} \"{(focused as ContentControl)?.Content as string ?? (focused as TextBlock)?.Text ?? (focused as TextBlock)?.Inlines?.Text ?? focused.DataContext}\"";
                if (Screen.All<AdornerLayer>().SelectMany(l => l.Children).OfType<Border>().SingleOrDefault() is not { } outline)
                {
                    wrong.Add($"{name}: sem contorno");
                    continue;
                }
                var (ratio, covered) = Contrast.MeasureFocus(outline, focused);
                if (ratio < Contrast.Shape) wrong.Add($"{name}: o contorno tem {ratio:0.00} para 1");
                if (covered > 0) wrong.Add($"{name}: o contorno cobre {covered} pontos do que está escrito");
            }
        }
    }

    /// <summary>
    /// A parte que anda de uma barra de rolagem e de uma de andamento, e as setas da primeira. A barra de andamento fica aqui parada no
    /// meio: a que vai e volta usa as mesmas cores.
    /// </summary>
    [AvaloniaTheory(Timeout = 60000)]
    [InlineData("parada")]
    [InlineData("com o mouse em cima", ":pointerover")]
    [InlineData("apertada", ":pointerover", ":pressed")]
    public void Toda_barra_tem_contraste(string state, params string[] marks)
    {
        var scroll = new ScrollViewer { Height = 300, Content = new Border { Height = 900 }, Margin = new Thickness(24) };
        var progress = new[] { new ProgressBar { Value = 50 }, new ProgressBar { Value = 50 } };
        var window = new Window
        {
            Width = 900,
            Height = 600,
            Content = new Panel { Children = { new Image { Classes = { "space" } }, new StackPanel { Children = { scroll, new Border { Padding = new Thickness(24), Child = progress[0] }, new Border { Classes = { "card", "dialog" }, Padding = new Thickness(24), Child = progress[1] } } } } },
        };
        window.Show();
        scroll.Offset = new Vector(0, 300);
        var bar = scroll.GetVisualDescendants().OfType<ScrollBar>().Single(b => b.IsEffectivelyVisible);
        var thumb = bar.GetVisualDescendants().OfType<Thumb>().Single();
        foreach (var part in bar.GetVisualDescendants().OfType<Control>().Where(c => c is Thumb or RepeatButton).ToList())
        {
            foreach (var mark in marks) ((IPseudoClasses)part.Classes).Set(mark, true);
        }

        var problems = Measure("na imagem");
        Paint(window, Lightest.Value.Anywhere);
        problems.AddRange(Measure("na parte mais clara"));
        window.Close();
        Assert.True(problems.Count == 0, $"{state}:\n{string.Join('\n', problems)}");

        List<string> Measure(string where)
        {
            var (seen, found) = Contrast.Measure(bar);
            Assert.Equal(2, seen);
            var pieces = new List<(string Name, Control Piece)> { ("a barra de rolagem", thumb) };
            if (marks.Length == 0) pieces.AddRange(progress.Select(p => ("a barra de andamento", (Control)p.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_Indicator"))));
            return [.. found.Concat(pieces.Select(p => (p.Name, Ratio: Contrast.MeasurePiece(p.Piece))).Where(p => p.Ratio < Contrast.Shape).Select(p => $"{p.Name}: {p.Ratio:0.00} para 1")).Select(p => $"{where}, {p}")];
        }
    }

    /// <summary>
    /// A lista aberta, a dica e os menus do botão direito, de um campo, de um texto que se copia e de uma barra de rolagem, ficam em
    /// janelas próprias, com o fundo do tema. Os itens são vistos em cada estado e, no fim, com o contorno que as setas do teclado põem neles.
    /// </summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task O_que_abre_por_cima_tambem_tem_contraste()
    {
        var list = new ComboBox { ItemsSource = new[] { "Todos", "Desligados" }, SelectedIndex = 0 };
        var field = new TextBox { Text = "00_Merged_P" };
        var text = new SelectableTextBlock { Text = "ESE-Shield_P" };
        var tip = new ToolTip { Content = "Lê o que há na pasta de novo" };
        var button = new Button { Content = "Comparar", [ToolTip.TipProperty] = tip };
        var scroll = new ScrollViewer { Height = 100, Content = new Border { Height = 900 } };
        var window = new Window { Width = 600, Height = 800, Content = new StackPanel { Children = { list, field, text, button, scroll } } };
        window.Show();
        var problems = new List<string>();

        list.IsDropDownOpen = true;
        await MeasurePopupAsync("a lista", [list.ContainerFromIndex(0)!, list.ContainerFromIndex(1)!]);
        list.IsDropDownOpen = false;
        ToolTip.SetIsOpen(button, true);
        await MeasurePopupAsync("a dica", [tip]);
        ToolTip.SetIsOpen(button, false);
        foreach (var owner in new Control[] { field, text, scroll.GetVisualDescendants().OfType<ScrollBar>().Single(b => b.IsEffectivelyVisible) })
        {
            var menu = (MenuFlyout)owner.ContextFlyout!;
            menu.ShowAt(owner);
            await MeasurePopupAsync($"o menu de {owner.GetType().Name}", [.. menu.Items.OfType<MenuItem>()]);
            menu.Hide();
        }
        window.Close();

        Assert.True(problems.Count == 0, string.Join('\n', problems));

        // Só o que abriu: ele cobre uma parte da janela, que não é para ler.
        async Task MeasurePopupAsync(string what, IReadOnlyList<Control> inside)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            var popup = inside[0].GetVisualAncestors().OfType<OverlayPopupHost>().First();
            // A dica aparece aos poucos.
            while (inside[0].GetSelfAndVisualAncestors().Any(v => v.Opacity < 1))
            {
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                await Task.Delay(10, TestContext.Current.CancellationToken);
            }
            Add(Contrast.Measure(popup), "como abre");
            if (inside is [ToolTip]) return;

            foreach (var (state, marks) in States.Select(s => s.Data))
            {
                foreach (var item in inside) Mark(item, marks, true);
                Add(Contrast.Measure(popup), state);
                foreach (var item in inside) Mark(item, marks, false);
            }

            foreach (var item in inside)
            {
                // O que as setas do teclado fazem.
                Assert.True(item.Focus(NavigationMethod.Directional));
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                var outline = Assert.Single(window.GetVisualDescendants().OfType<AdornerLayer>().SelectMany(l => l.Children).OfType<Border>());
                var (ratio, covered) = Contrast.MeasureFocus(outline, item);
                if (ratio < Contrast.Shape || covered > 0) problems.Add($"{what}, no teclado: o contorno tem {ratio:0.00} para 1 e cobre {covered} pontos");
            }

            void Add((int Seen, IReadOnlyList<string> Problems) measure, string state)
            {
                Assert.True(measure.Seen >= inside.Count, $"Só {measure.Seen} textos foram medidos em {what}.");
                problems.AddRange(measure.Problems.Select(p => $"{what}, {state}: {p}"));
            }
        }

        // Num menu, o item com o mouse em cima é também o que está escolhido, e o tema olha a parte dele em que o mouse está.
        static void Mark(Control item, string[] marks, bool isOn)
        {
            if (marks.Contains(":disabled")) item.IsEnabled = !isOn;
            foreach (var mark in marks) ((IPseudoClasses)item.Classes).Set(mark, isOn);
            if (item is not MenuItem || !marks.Contains(":pointerover")) return;
            ((IPseudoClasses)item.Classes).Set(":selected", isOn);
            ((IPseudoClasses)item.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_LayoutRoot").Classes).Set(":pointerover", isOn);
        }
    }

    /// <summary>
    /// A letra com que cada texto sai de fato, em todas as telas. Se um controle não pedisse a do tema, ele sairia na Inter, que
    /// também vem no executável, e o teste das letras, embaixo, não veria.
    /// </summary>
    [AvaloniaFact(Timeout = 120000)]
    public async Task Cada_texto_sai_na_letra_do_lugar_dele()
    {
        File.WriteAllText(SettingsFile, """{ "language": "pt-BR" }""");
        await FillAsync();
        await OpenAsync(LanguageCollection.All);
        var seen = new HashSet<(string Place, string Font)>();
        var counts = new HashSet<string>();

        await VisitAllAsync(FindWrong);
        // Os itens de uma lista que abre só existem com ela aberta.
        Screen.Find<ComboBox>().IsDropDownOpen = true;
        Screen.Pump();
        Assert.Empty(FindWrong());

        // Cada lugar foi visto, para o teste não passar por não ter olhado.
        HashSet<string> places = [nameof(Button), nameof(ToggleButton), nameof(CheckBox), nameof(RadioButton), nameof(ToggleSwitch), nameof(TextBox), nameof(ComboBox), nameof(ComboBoxItem), nameof(ListBoxItem), nameof(TabStripItem), nameof(Expander)];
        places.ExceptWith(seen.Where(s => s.Font == Letters).Select(s => s.Place));
        Assert.Empty(places);
        Assert.All([("SBModKit", Names), (Shell.GameText, Names), ("150", Numbers), ("-6", Numbers), ("12/09/2025", Numbers), ("~", "Inter")], s => Assert.Contains(s, seen));
        // Um número também foi visto em cada lugar que tem um: as contagens das telas, a árvore, as células consertadas e as opções de um conflito.
        HashSet<string> counted = [nameof(ModsStatus), nameof(GroupViewModel), nameof(DownloadFilter), nameof(SharedGroup), nameof(PackageFigure), nameof(ProfileItem), nameof(OutlineRow), nameof(FixedCellsView), nameof(OptionViewModel)];
        counted.ExceptWith(counts);
        Assert.Empty(counted);

        List<string> FindWrong()
        {
            var wrong = new List<string>();
            foreach (var control in Screen.All<Control>(c => c is TextBlock or TextPresenter))
            {
                foreach (var run in Screen.Drawn(control))
                {
                    var (place, wanted) = control.Classes.Contains("name") ? (((TextBlock)control).Text!, Names) : IsNumber(control, run.Start) ? (run.Text, Numbers) : (OwnerOf(control), Letters);
                    // Só o sinal que a letra não tem pode sair noutra: na Inter, que também vem no executável.
                    var isStandIn = run.Font == "Inter" && run.Text.All(c => char.IsWhiteSpace(c) || !Has(wanted, c));
                    seen.Add((isStandIn ? run.Text : place, run.Font));
                    if (run.Font == Numbers) counts.Add((control.FindAncestorOfType<FixedCellsView>() as object ?? control.DataContext)?.GetType().Name ?? "");
                    if (run.Font != wanted && !isStandIn) wrong.Add($"\"{run.Text}\", em {place}, saiu em {run.Font}");
                }
            }
            return wrong;
        }

        // O texto de um campo, por exemplo, fica numa rolagem que é parte do campo.
        static string OwnerOf(Control text)
        {
            var owner = text.FindAncestorOfType<TemplatedControl>()!;
            while (owner.TemplatedParent is TemplatedControl whole) owner = whole;
            return owner.GetType().Name;
        }

        // O que está escrito é um número e mais nada: um valor sozinho, como "-6", ou o trecho dele numa linha da árvore. Uma
        // contagem no meio de uma frase não é, nem o que se digita num campo.
        static bool IsNumber(Control control, int start)
        {
            // Numa tecla está escrito o nome dela, também quando é um número.
            if (control is not TextBlock block || control.FindAncestorOfType<Border>() is { } key && (key.Classes.Contains("key") || key.DataContext is KeyCap)) return false;
            foreach (var part in block.Inlines is { Count: > 0 } inlines ? inlines.OfType<Run>().Select(r => r.Text ?? "") : [block.Text ?? ""])
            {
                if (start < part.Length) return NumberAlone().IsMatch(part);
                start -= part.Length;
            }
            return false;
        }

        static bool Has(string font, char sign)
        {
            Assert.True(FontManager.Current.TryGetGlyphTypeface(new Typeface($"avares://SbModKit/Assets/Fonts/{font.Replace(" ", "")}#{font}"), out var typeface));
            return typeface.CharacterToGlyphMap.ContainsGlyph(sign);
        }
    }

    /// <summary>O valor de antes leva a seta para o novo. Uma data sozinha também é um número.</summary>
    [GeneratedRegex(@"^([+−-]?\d+(\.\d+)?([eE][+-]?\d+)?( → )?|\d\d/\d\d/\d{4}|\d{4}-\d\d-\d\d)$")]
    private static partial Regex NumberAlone();

    /// <summary>
    /// As caixas são reconhecidas pela cor do fundo, como por quem olha a tela, e não pelo nome que o código lhes dá: uma caixa
    /// laranja feita de outro jeito também precisa do triângulo.
    /// </summary>
    [AvaloniaFact(Timeout = 120000)]
    public async Task Toda_caixa_de_aviso_ou_de_erro_tem_o_triangulo_na_primeira_linha()
    {
        File.WriteAllText(SettingsFile, """{ "language": "pt-BR" }""");
        await FillAsync();
        await OpenAsync(LanguageCollection.All);
        var drawing = Application.Current!.FindResource("AlertIcon");
        var kinds = new Dictionary<Color, string> { [Screen.ColorOf("WarnBrush")] = "laranja", [Screen.ColorOf("ErrorBrush")] = "vermelha", [Screen.ColorOf("InfoBrush")] = "azul" };
        var seen = new HashSet<string>();

        await VisitAllAsync(() =>
        {
            var wrong = new List<string>();
            var icons = Screen.All<Avalonia.Controls.Shapes.Path>(p => p.Data is not null && p.Data == drawing).ToList();
            foreach (var box in Screen.All<Border>(b => b.Background is ISolidColorBrush { Color: var color } && kinds.ContainsKey(color)))
            {
                var kind = kinds[((ISolidColorBrush)box.Background!).Color];
                var text = box.GetVisualDescendants().OfType<TextBlock>().First(t => t.IsEffectivelyVisible);
                var inside = icons.Where(box.IsVisualAncestorOf).ToList();
                icons.RemoveAll(inside.Contains);
                seen.Add(kind);
                wrong.AddRange((kind, inside) switch
                {
                    ("azul", []) => [],
                    (not "azul", [var icon]) => ProblemsOf(icon, text),
                    _ => [$"{inside.Count} triângulos"],
                } is var problems ? problems.Select(p => $"{p} na caixa {kind} \"{TextOf(text)}\"") : []);
            }
            // As etiquetas e as linhas soltas não têm.
            wrong.AddRange(icons.Select(_ => "um triângulo fora das caixas"));
            return wrong;
        });

        Assert.Equal(["azul", "laranja", "vermelha"], seen.Order());

        IEnumerable<string> ProblemsOf(Avalonia.Controls.Shapes.Path icon, TextBlock text)
        {
            if ((icon.Stroke as ISolidColorBrush)?.Color is var color && color != Screen.Drawn(text).First().Color) yield return $"triângulo em {color}, e não na cor do texto,";
            var (place, line) = (icon.TranslatePoint(new Point(icon.Bounds.Width, icon.Bounds.Height / 2), Screen.Window)!.Value, text.TranslatePoint(new Point(0, text.TextLayout.TextLines[0].Height / 2), Screen.Window)!.Value);
            if (place.X > line.X) yield return "triângulo por cima do texto";
            if (Math.Abs(place.Y - line.Y) > 2) yield return $"triângulo {place.Y - line.Y:0.0} pontos abaixo do meio da primeira linha";
            // O texto já diz tudo: para um leitor de tela, o triângulo não existe.
            var peer = ControlAutomationPeer.CreatePeerForElement(icon);
            if (peer.IsControlElement() || peer.IsContentElement() || !string.IsNullOrEmpty(peer.GetName())) yield return "triângulo que o leitor de tela diz";
        }
    }

    /// <summary>
    /// O halo como sai na tela, logo fora de cada controle, comparado com o mesmo lugar sem a escolha. O pedido de um halo não basta: quem
    /// recorta o que sai dele, ou está dentro de algo que recorta, o perde. O do nome sai das letras, e só à esquerda passa do texto.
    /// O que está dentro do halo é branco, onde não há nada escrito, menos num nome, que é só o texto.
    /// </summary>
    [AvaloniaTheory(Timeout = 60000)]
    [InlineData("o mod da lista")]
    [InlineData("o download da lista")]
    [InlineData("o conjunto da lista")]
    [InlineData("o pacote da lista")]
    [InlineData("o perfil da lista")]
    [InlineData("a caixa")]
    [InlineData("a chave")]
    [InlineData("o nome do mod")]
    [InlineData("o nome do download")]
    [InlineData("o nome do pacote")]
    [InlineData("o nome do perfil")]
    [InlineData("a opção de um conflito")]
    [InlineData("o nome do conflito")]
    public async Task O_que_esta_escolhido_tem_um_halo_azul_em_volta(string what)
    {
        await FillAsync();
        await OpenAsync(LanguageCollection.All);
        var downloads = PageOf<DownloadsViewModel>();
        var (shared, packages, profiles) = (PageOf<SharedViewModel>(), PageOf<PackagesViewModel>(), PageOf<ProfilesViewModel>());
        await ShowAsync(what switch
        {
            "a caixa" => Merge,
            "o download da lista" or "o nome do download" => downloads,
            "o conjunto da lista" => shared,
            "o pacote da lista" or "o nome do pacote" => packages,
            "o perfil da lista" or "o nome do perfil" => profiles,
            _ => Mods,
        });
        if (what == "a chave")
        {
            Mods.Selected = Mods.Items.Single(i => i.Mod.Id == Alfa);
            await Screen.WaitAsync();
        }

        if (what.EndsWith("conflito", StringComparison.Ordinal)) await Shell.MergeAsync([.. _kit.Mods.Where(m => m.Id is Alfa or Beta)]);
        await ChooseAsync(true);
        var control = what switch
        {
            _ when what.EndsWith("da lista", StringComparison.Ordinal) => Screen.Find<ListBoxItem>(i => i.IsSelected && i.DataContext is ModItem or DownloadItem or SharedGroup or PackageItem or ProfileItem),
            "a caixa" => Part(Screen.Find<CheckBox>(c => c.IsChecked == true), "NormalRectangle"),
            "a opção de um conflito" => Screen.Find<RadioButton>(r => r.IsChecked == true),
            "a chave" => Part(Screen.Find<ToggleSwitch>(s => s.DataContext == Mods.Detail!.Groups[0]), "SwitchKnob"),
            _ => (Control)Screen.Find<HaloTextBlock>(),
        };
        var area = new Rect(control.Bounds.Size).TransformToAABB(control.TransformToVisual(Screen.Window)!.Value);
        var around = PointsAround(area);
        var chosen = around.Select(side => Contrast.ColorsAt(Screen.Window, side.Points)).ToList();
        Point[] inside = control is HaloTextBlock ? [] : [new(area.X + 4, area.Y + 4), new(area.Right - 4, area.Y + 4), new(area.X + 4, area.Bottom - 4)];
        Assert.All(Contrast.ColorsAt(Screen.Window, inside), color => Assert.Equal(Colors.White, color));
        await ChooseAsync(false);
        Assert.DoesNotContain(Colors.White, Contrast.ColorsAt(Screen.Window, inside));
        var plain = around.Select(side => Contrast.ColorsAt(Screen.Window, side.Points)).ToList();

        // Quanto o lugar ficou mais azul, e não só mais claro: a linha da chave, que é branca, não conta.
        var gains = around.Select((side, i) => (side.Name, Blue: chosen[i].Zip(plain[i], (with, without) => with.B - with.R - (without.B - without.R)).Max())).ToList();
        Assert.True(gains.TrueForAll(g => g.Blue >= 20), $"Falta o halo: {string.Join(", ", gains.Select(g => $"{g.Name}, {g.Blue} a mais de azul"))}.");

        async Task ChooseAsync(bool isChosen)
        {
            if (what == "a caixa") Merge.ShowAll = isChosen;
            else if (what == "a opção de um conflito") Merge.Conflicts[0].Options[0].IsChosen = isChosen;
            else if (what == "o nome do conflito") Merge.IsReviewing = isChosen;
            else if (what == "a chave") Mods.Detail!.Groups[0].IsOn = isChosen;
            else if (what is "o download da lista" or "o nome do download") downloads.Selected = isChosen ? downloads.Items[0] : null;
            else if (what == "o conjunto da lista") shared.Selected = isChosen ? shared.Groups[0] : null;
            else if (what is "o pacote da lista" or "o nome do pacote") packages.Selected = isChosen ? packages.Packages[0] : null;
            else if (what is "o perfil da lista" or "o nome do perfil") profiles.Selected = isChosen ? profiles.Profiles[0] : null;
            else Mods.Selected = isChosen ? Mods.Items[0] : null;
            // Tirar a escolha da lista não fecha o que está aberto ao lado.
            if (!isChosen && what.StartsWith("o nome", StringComparison.Ordinal)) (Mods.Detail, downloads.Detail) = (null, null);
            await Screen.WaitAsync();
            // O bloco da chave leva um instante para chegar à outra ponta.
            await Task.Delay(200, TestContext.Current.CancellationToken);
            Screen.Pump();
        }

        List<(string Name, Point[] Points)> PointsAround(Rect area)
        {
            var (left, top, right, bottom) = ((int)Math.Floor(area.Left), (int)Math.Floor(area.Top), (int)Math.Ceiling(area.Right), (int)Math.Ceiling(area.Bottom));
            Point[] Column(int x) => [.. Enumerable.Range(top, bottom - top).Select(y => new Point(x, y))];
            Point[] Row(int y) => [.. Enumerable.Range(left, right - left).Select(x => new Point(x, y))];
            return control is HaloTextBlock ? [("à esquerda", Column(left - 2))] : [("à esquerda", Column(left - 2)), ("à direita", Column(right + 1)), ("em cima", Row(top - 2)), ("embaixo", Row(bottom + 1))];
        }

        static Border Part(Control owner, string name) => owner.GetVisualDescendants().OfType<Border>().Single(b => b.Name == name);
    }

    /// <summary>
    /// Uma caixa encostada na beirada de uma rolagem perde um lado do halo, e o teste acima só olha uma de cada. Vale também para o
    /// que não está escolhido, porque pode vir a estar. Em cima e embaixo, é a rolagem que corta, e ela anda.
    /// </summary>
    [AvaloniaFact(Timeout = 120000)]
    public async Task Todo_halo_cabe_dos_lados()
    {
        await FillAsync();
        await OpenAsync(LanguageCollection.All);
        var (small, large) = (ReachOf("SmallHaloShadow"), ReachOf("HaloShadow"));
        var (boxes, items, answers) = (0, 0, 0);

        await VisitAllAsync(() =>
        {
            // O halo diz o que está escolhido, e só existe nestes cinco lugares, sem desfoque, que seria refeito a cada quadro.
            var loose = Screen.All<Control>(c => HaloOf(c) is { Count: > 0 } halo && (!IsChosen(c) || Enumerable.Range(0, halo.Count).Any(i => halo[i].Blur > 0)))
                .Concat(Screen.All<HaloTextBlock>(t => t.DataContext is not (ModDetailViewModel or DownloadDetailViewModel or PackageItem or ProfileItem or ConflictViewModel) && !IsNoConflict(t))).Select(c => $"um halo em {c.TemplatedParent?.GetType().Name ?? c.GetType().Name}");
            var checks = Screen.All<Border>(b => b.Name == "NormalRectangle" && b.TemplatedParent is CheckBox).ToList();
            var mods = Screen.All<ListBoxItem>(i => i.FindAncestorOfType<ListBox>()?.Classes.Contains("mods") == true).ToList();
            var options = Screen.All<RadioButton>().ToList();
            (boxes, items, answers) = (boxes + checks.Count, items + mods.Count, answers + options.Count);
            return checks.Where(c => IsCut(c, small)).Select(c => $"o halo de uma caixa em {c.FindAncestorOfType<UserControl>()!.GetType().Name}")
                .Concat(mods.Where(m => IsCut(m, large)).Select(m => $"o halo de um item em {m.FindAncestorOfType<UserControl>()!.GetType().Name}"))
                .Concat(options.Where(o => IsCut(o, small)).Select(_ => "o halo de uma opção de um conflito")).Concat(loose);
        });

        Assert.True(boxes > 20 && items > 20 && answers > 5, $"Só {boxes} caixas, {items} itens e {answers} opções foram vistos.");

        // Numa junção sem conflitos, isto fica no lugar do nome do que está aberto.
        static bool IsNoConflict(HaloTextBlock text) => text.DataContext is MergeViewModel { HasConflicts: false };

        static BoxShadows HaloOf(Control control) => control switch { Border border => border.BoxShadow, ContentPresenter presenter => presenter.BoxShadow, _ => default };

        static bool IsChosen(Control control) => control.TemplatedParent switch
        {
            ListBoxItem { IsSelected: true, DataContext: ModItem or DownloadItem or SharedGroup or PackageItem or ProfileItem } or CheckBox { IsChecked: true } or RadioButton { IsChecked: true, DataContext: OptionViewModel } => true,
            ToggleSwitch { IsChecked: true } => control.Name == "SwitchKnob",
            _ => false,
        };

        static double ReachOf(string halo) => ((BoxShadows)Application.Current!.FindResource(halo)!) is var rings ? Enumerable.Range(0, rings.Count).Max(i => rings[i].Spread) : 0;

        static bool IsCut(Control control, double reach) => control.GetVisualAncestors().OfType<Control>().Where(a => a.ClipToBounds).Any(clip =>
            new Rect(control.Bounds.Size).TransformToAABB(control.TransformToVisual(clip)!.Value) is var area && (area.Left < reach || area.Right > clip.Bounds.Width - reach));
    }

    /// <summary>A letra pedida é a que vem no executável, tem tudo o que os textos usam, e a licença dela vai junto na pasta.</summary>
    [AvaloniaTheory]
    [InlineData("TextFont", FontWeight.Light, "Rajdhani", "Copyright (c) 2014, Indian Type Foundry")]
    [InlineData("TextFont", FontWeight.Medium, "Rajdhani", "Copyright (c) 2014, Indian Type Foundry")]
    [InlineData("TextFont", FontWeight.SemiBold, "Rajdhani", "Copyright (c) 2014, Indian Type Foundry")]
    [InlineData("TextFont", FontWeight.Bold, "Rajdhani", "Copyright (c) 2014, Indian Type Foundry")]
    [InlineData("NumberFont", FontWeight.SemiBold, "Saira ExtraCondensed", "Copyright 2016 The Saira Project Authors")]
    [InlineData("NameFont", FontWeight.Normal, "Michroma", "Copyright 2011 The Michroma Project Authors")]
    public void As_letras_vem_na_janela_com_a_licenca(string resource, FontWeight weight, string family, string copyright)
    {
        var font = Assert.IsType<FontFamily>(Application.Current!.FindResource(resource));
        Assert.True(FontManager.Current.TryGetGlyphTypeface(new Typeface(font, weight: weight), out var typeface));
        Assert.Equal((family, weight), (Screen.FontOf(typeface), typeface.Weight));

        const string accents = "áàâãçéêíóôõúüÁÀÂÃÇÉÊÍÓÔÕÚÜ";
        Assert.Equal("", Missing(typeface, accents));
        // O til da Rajdhani, no tamanho do texto, parece um traço, e "~mods" virava "−mods". Foi tirado dela, para sair na Inter.
        if (family == "Rajdhani") Assert.Equal("~", Missing(typeface, "~"));
        // Um sinal que falte nela sai na Inter, que também vem no executável, e nunca na letra do sistema.
        var used = LanguageCollection.All.All.SelectMany(l => l.Translations.Keys.Concat(l.Translations.Values.SelectMany(t => new[] { t.One, t.Other }))).OfType<string>().SelectMany(t => t)
            .Concat("0123456789+−→").Where(c => !char.IsControl(c)).Distinct();
        Assert.True(FontManager.Current.TryGetGlyphTypeface(new Typeface("fonts:Inter#Inter"), out var inter));
        Assert.Equal("Inter", inter.FamilyName);
        Assert.Equal("", Missing(inter, Missing(typeface, used)));
        Assert.Contains("fonts:Inter#Inter", font.ToString());

        var license = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "licenses"), "*.txt").Select(File.ReadAllText).Single(t => t.StartsWith(copyright, StringComparison.Ordinal));
        Assert.Contains("SIL OPEN FONT LICENSE Version 1.1", license);

        static string Missing(GlyphTypeface typeface, IEnumerable<char> used) => string.Concat(used.Where(c => !typeface.CharacterToGlyphMap.ContainsGlyph(c)).Order());
    }

    /// <summary>Uma cor ou uma letra escrita em outro lugar não mudaria junto com as da paleta, e nada diria que ela existe.</summary>
    [Fact]
    public void Toda_cor_e_toda_letra_ficam_na_paleta()
    {
        var folder = Path.Combine(fixture.RepositoryRoot, "src", "SbModKit.App");
        Assert.SkipUnless(Directory.Exists(folder), "O código da janela não está junto dos testes.");
        var colors = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Where(f => Path.GetExtension(f) is ".axaml" or ".cs" && Path.GetRelativePath(folder, f).Split(Path.DirectorySeparatorChar)[0] is not ("bin" or "obj"))
            .SelectMany(f => ColorsIn(f).Select(c => (File: Path.GetFileName(f), Color: c))).ToList();

        Assert.True(colors.Count(c => c.File == "Palette.axaml") > 50, "As cores da paleta não foram achadas.");
        var loose = colors.Where(c => c.File != "Palette.axaml").Select(c => $"{c.File}: {c.Color}").ToList();
        Assert.True(loose.Count == 0, string.Join('\n', loose));

        // Num layout, qualquer valor que o Avalonia leria como cor: "#FFC48C", "Red" ou a de uma sombra. De uma letra, o que não é o
        // nome de uma da paleta.
        static IEnumerable<string> ColorsIn(string file) => Path.GetExtension(file) == ".cs"
            ? ColorInCode().Matches(File.ReadAllText(file)).Select(m => m.Value)
            : XDocument.Load(file).Descendants().SelectMany(e => e.Attributes().Select(a => a.Value).Concat(e.Nodes().OfType<XText>().Select(t => t.Value)))
                .SelectMany(v => v.Split([' ', ',', '\n'], StringSplitOptions.RemoveEmptyEntries)).Where(v => v != "Transparent" && Color.TryParse(v, out _))
                .Concat(XDocument.Load(file).Descendants().Select(e => (e.Attribute("Property")?.Value.EndsWith("FontFamily", StringComparison.Ordinal) == true ? e.Attribute("Value") : e.Attribute("FontFamily"))?.Value ?? "{").Where(v => !v.StartsWith('{')));
    }

    [GeneratedRegex(@"\bColor\.(From|Parse|TryParse)\w*|\b(Colors|Brushes)\.(?!Transparent\b)\w+|""#[0-9A-Fa-f]{3,8}""|\bnew FontFamily\(|\bFontFamily\.Parse")]
    private static partial Regex ColorInCode();

    /// <summary>O painel de cima. O que uma confirmação cobre não é para ler, menos a barra de título, que fica por cima dela.</summary>
    private Visual TopLayer() => Screen.Find<Panel>(p => p.Name == "Layers").GetVisualChildren().Last(l => l.IsVisible);

    private Visual TitleBar => Screen.Find<TitleBar>();

    /// <summary>Põe uma cor só no lugar da imagem de fundo.</summary>
    private static void Paint(TopLevel window, Color color)
    {
        var images = window.GetVisualDescendants().OfType<Image>().Where(i => i.Classes.Contains("space")).ToList();
        Assert.NotEmpty(images);
        foreach (var image in images)
        {
            image.Source = new DrawingImage { Drawing = new GeometryDrawing { Brush = new SolidColorBrush(color), Geometry = new RectangleGeometry(new Rect(0, 0, 8, 8)) } };
        }
    }

    /// <summary>Cada tipo de controle e de texto que as telas usam, com as classes delas.</summary>
    private static StackPanel Pieces()
    {
        var (icon, arrow, dot, close) = (Icon("ReloadIcon"), Icon("ChevronIcon"), Icon("DotIcon"), Icon("CloseWindowIcon"));
        return new StackPanel
        {
            Margin = new Thickness(24),
            Spacing = 10,
            Children =
            {
                Row(new Button { Content = "Comum" }, new Button { Content = "Principal", Classes = { "accent" } }, new Button { Content = "Discreto", Classes = { "quiet" } }, new Button { Content = new PathIcon { Data = icon }, Classes = { "icon" } }),
                Row(new ToggleButton { Content = "Fechado", Classes = { "quiet" } }, new ToggleButton { Content = "Aberto", Classes = { "quiet" }, IsChecked = true }, new ToggleSwitch { OnContent = "Ligado", OffContent = "Desligado", IsChecked = true }, new ToggleSwitch { OnContent = "Ligado", OffContent = "Desligado" }),
                Row(Arrow("chevron", new PathIcon { Data = arrow }), Arrow("header", Row(new PathIcon { Data = arrow, Classes = { "arrow" } }, new TextBlock { Text = "Dano das habilidades" }))),
                Row(new CheckBox { Content = "Marcada", IsChecked = true }, new CheckBox { Content = "Desmarcada" }, new RadioButton { Content = "Escolhida", IsChecked = true }, new RadioButton { Content = "Outra" }),
                Row(new TextBox { Text = "00_Merged_P", Width = 200 }, new TextBox { PlaceholderText = "Buscar", Width = 200 }, new ComboBox { ItemsSource = new[] { "Todos" }, SelectedIndex = 0, Width = 160 }),
                Row(new TabStrip { Classes = { "lists" }, ItemsSource = new[] { "Mods 144", "Logical Mods 2" }, SelectedIndex = 0 }),
                Row(new TabStrip { Classes = { "pages" }, ItemsSource = new[] { Row(new TextBlock { Text = "Mods" }), Row(new TextBlock { Text = "Pacotes" }, new PathIcon { Data = dot, Classes = { "dot" } }) }, SelectedIndex = 0 }),
                Row(new Button { Classes = { "key" }, Content = Row(new Border { Classes = { "key" }, Child = new TextBlock { Text = "F5" } }, new TextBlock { Text = "Ler de novo" }) },
                    new Button { Classes = { "status" }, Content = Row(new TextBlock { Text = "88", Classes = { "count" } }, new TextBlock { Text = "de 144 ligados", Classes = { "muted", "small" } }) }),
                Row(new Button { Classes = { "window" }, Content = new Avalonia.Controls.Shapes.Path { Data = close } }, new Button { Classes = { "window", "close" }, Content = new Avalonia.Controls.Shapes.Path { Data = close } }),
                new Border
                {
                    Classes = { "footer" },
                    Child = new StackPanel
                    {
                        Spacing = 10,
                        Children =
                        {
                            new HoldButton { Content = "Segure para instalar", Classes = { "accent", "hold" } }, new HoldButton { Content = "Segure para apagar", Classes = { "accent", "hold", "final" } },
                            new Button { Content = "Agora não", Classes = { "quiet", "escape" } },
                        },
                    },
                },
                new ListBox { Classes = { "mods" }, ItemsSource = new[] { Item(), Item() }, SelectedIndex = 0 },
                new Expander { Header = "Ver cada arquivo", IsExpanded = true, Content = new TextBlock { Text = "SB/Content/Paks" } },
                new Border { Classes = { "card" }, Child = Item() },
                new ContentControl { Classes = { "warning" }, Content = new TextBlock { Text = "Feito para outra versão do jogo." } },
                new ContentControl { Classes = { "notice" }, Content = new SelectableTextBlock { Text = "O pacote foi instalado." } },
                new ContentControl { Classes = { "notice", "error" }, Content = new SelectableTextBlock { Text = "O Stellar Blade está aberto." } },
            },
        };

        static Geometry Icon(string name) => (Geometry)Application.Current!.FindResource(name)!;

        static StackPanel Row(params Control[] controls)
        {
            var row = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 14 };
            row.Children.AddRange(controls);
            return row;
        }

        static ToggleButton Arrow(string name, Control content) => new() { Classes = { name }, Content = content };

        static StackPanel Item() => new()
        {
            Children =
            {
                new TextBlock { Text = "AllInOne + ESE Shield" },
                new TextBlock { Text = "00_AllInOne_ESE_P", Classes = { "muted", "small" } },
                new TextBlock { Text = "sem efeito hoje", Classes = { "warn", "small" } },
                Row(Tag("instalado"), Tag("arquivos em comum", "attention"), Tag("desligado", "off")),
            },
        };

        static Border Tag(string text, params string[] classes)
        {
            var tag = new Border { Child = new TextBlock { Text = text }, Classes = { "tag" } };
            tag.Classes.AddRange(classes);
            return tag;
        }
    }
}

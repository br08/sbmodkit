using System.Text.RegularExpressions;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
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
            // O que uma confirmação cobre não é para ler: vale só o painel de cima.
            var layers = Screen.Find<ShellView>().GetVisualChildren().Single().GetVisualChildren().Single().GetVisualChildren();
            var (count, problems) = Contrast.Measure(layers.Last(l => l.IsVisible));
            seen += count;
            return problems;
        });

        Assert.True(seen > 1000, $"Só {seen} textos, ícones e contornos foram medidos.");
    }

    [AvaloniaTheory(Timeout = 60000)]
    [MemberData(nameof(States))]
    public void Cada_peca_tem_contraste_em_cada_estado(string state, string[] marks)
    {
        var window = new Window { Width = 900, Height = 1000, Content = new Panel { Children = { new Image { Classes = { "space" } }, Pieces() } } };
        window.Show();
        foreach (var control in window.GetVisualDescendants().OfType<Control>().Where(c => c is Button or TextBox or ComboBox or ListBoxItem or TabStripItem).ToList())
        {
            if (marks.Contains(":disabled")) control.IsEnabled = false;
            foreach (var mark in marks) ((IPseudoClasses)control.Classes).Set(mark, true);
        }

        var (seen, problems) = Contrast.Measure(window);
        Directory.CreateDirectory(Screen.Folder);
        using (var frame = window.CaptureRenderedFrame()!) frame.Save(Path.Combine(Screen.Folder, $"0-pecas-{state.Replace(' ', '-')}.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        window.Close();

        Assert.True(seen > 40, $"Só {seen} textos, ícones e contornos foram medidos.");
        Assert.True(problems.Count == 0, $"{state}:\n{string.Join('\n', problems)}");
    }

    /// <summary>A lista aberta, a dica e o menu do botão direito ficam em janelas próprias, com o fundo do tema.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task O_que_abre_por_cima_tambem_tem_contraste()
    {
        var list = new ComboBox { ItemsSource = new[] { "Todos", "Desligados" }, SelectedIndex = 0 };
        var field = new TextBox { Text = "00_Merged_P" };
        var tip = new ToolTip { Content = "Lê o que há na pasta de novo" };
        var button = new Button { Content = "Comparar", [ToolTip.TipProperty] = tip };
        var window = new Window { Width = 600, Height = 400, Content = new StackPanel { Children = { list, field, button } } };
        window.Show();
        var problems = new List<string>();

        list.IsDropDownOpen = true;
        await MeasurePopupAsync(list.ContainerFromIndex(1)!);
        list.IsDropDownOpen = false;
        ToolTip.SetIsOpen(button, true);
        await MeasurePopupAsync(tip);
        ToolTip.SetIsOpen(button, false);
        field.ContextFlyout!.ShowAt(field);
        await MeasurePopupAsync(((MenuFlyout)field.ContextFlyout).Items.OfType<MenuItem>().First());
        window.Close();

        Assert.True(problems.Count == 0, string.Join('\n', problems));

        // Só o que abriu: ele cobre uma parte da janela, que não é para ler.
        async Task MeasurePopupAsync(Control inside)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            var popup = inside.GetVisualAncestors().OfType<OverlayPopupHost>().First();
            // A dica aparece aos poucos.
            while (inside.GetSelfAndVisualAncestors().Any(v => v.Opacity < 1))
            {
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                await Task.Delay(10, TestContext.Current.CancellationToken);
            }
            var (seen, found) = Contrast.Measure(popup);
            Assert.True(seen > 0, $"Nada foi medido em {inside.GetType().Name}.");
            problems.AddRange(found);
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

        await VisitAllAsync(FindWrong);
        // Os itens de uma lista que abre só existem com ela aberta.
        Screen.Find<ComboBox>().IsDropDownOpen = true;
        Screen.Pump();
        Assert.Empty(FindWrong());

        // Cada lugar foi visto, para o teste não passar por não ter olhado.
        HashSet<string> places = [nameof(Button), nameof(ToggleButton), nameof(CheckBox), nameof(RadioButton), nameof(ToggleSwitch), nameof(TextBox), nameof(ComboBox), nameof(ComboBoxItem), nameof(ListBoxItem), nameof(TabStripItem), nameof(Expander)];
        places.ExceptWith(seen.Where(s => s.Font == Letters).Select(s => s.Place));
        Assert.Empty(places);
        Assert.All([("SBModKit", Names), (Shell.GameText, Names), ("150", Numbers), ("-6", Numbers), ("~", "Inter")], s => Assert.Contains(s, seen));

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
            if (control is not TextBlock block) return false;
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

    /// <summary>O valor de antes leva a seta para o novo.</summary>
    [GeneratedRegex(@"^[+−-]?\d+(\.\d+)?([eE][+-]?\d+)?( → )?$")]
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
    /// </summary>
    [AvaloniaTheory(Timeout = 60000)]
    [InlineData("o item da lista")]
    [InlineData("a caixa")]
    [InlineData("a chave")]
    [InlineData("o nome do mod")]
    [InlineData("o nome do download")]
    public async Task O_que_esta_escolhido_tem_um_halo_azul_em_volta(string what)
    {
        await FillAsync();
        await OpenAsync(LanguageCollection.All);
        var downloads = PageOf<DownloadsViewModel>();
        await ShowAsync(what switch { "a caixa" => Merge, "o nome do download" => downloads, _ => Mods });
        if (what == "a chave")
        {
            Mods.Selected = Mods.Items.Single(i => i.Mod.Id == Alfa);
            await Screen.WaitAsync();
        }

        await ChooseAsync(true);
        var control = what switch
        {
            "o item da lista" => Screen.Find<ListBoxItem>(i => i.IsSelected && i.DataContext is ModItem),
            "a caixa" => Part(Screen.Find<CheckBox>(c => c.IsChecked == true), "NormalRectangle"),
            "a chave" => Part(Screen.Find<ToggleSwitch>(s => s.DataContext == Mods.Detail!.Groups[0]), "SwitchKnob"),
            _ => (Control)Screen.Find<HaloTextBlock>(),
        };
        var around = PointsAround(new Rect(control.Bounds.Size).TransformToAABB(control.TransformToVisual(Screen.Window)!.Value));
        var chosen = around.Select(side => Contrast.ColorsAt(Screen.Window, side.Points)).ToList();
        await ChooseAsync(false);
        var plain = around.Select(side => Contrast.ColorsAt(Screen.Window, side.Points)).ToList();

        // Quanto o lugar ficou mais azul, e não só mais claro: a linha da chave, que é branca, não conta.
        var gains = around.Select((side, i) => (side.Name, Blue: chosen[i].Zip(plain[i], (with, without) => with.B - with.R - (without.B - without.R)).Max())).ToList();
        Assert.True(gains.TrueForAll(g => g.Blue >= 20), $"Falta o halo: {string.Join(", ", gains.Select(g => $"{g.Name}, {g.Blue} a mais de azul"))}.");

        async Task ChooseAsync(bool isChosen)
        {
            if (what == "a caixa") Merge.ShowAll = isChosen;
            else if (what == "a chave") Mods.Detail!.Groups[0].IsOn = isChosen;
            else if (what == "o nome do download") downloads.Selected = isChosen ? downloads.Items[0] : null;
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
        var (boxes, items) = (0, 0);

        await VisitAllAsync(() =>
        {
            var checks = Screen.All<Border>(b => b.Name == "NormalRectangle" && b.TemplatedParent is CheckBox).ToList();
            var mods = Screen.All<ListBoxItem>(i => i.FindAncestorOfType<ListBox>()?.Classes.Contains("mods") == true).ToList();
            (boxes, items) = (boxes + checks.Count, items + mods.Count);
            return checks.Where(c => IsCut(c, small)).Select(c => $"o halo de uma caixa em {c.FindAncestorOfType<UserControl>()!.GetType().Name}")
                .Concat(mods.Where(m => IsCut(m, large)).Select(m => $"o halo de um item em {m.FindAncestorOfType<UserControl>()!.GetType().Name}"));
        });

        Assert.True(boxes > 20 && items > 20, $"Só {boxes} caixas e {items} itens foram vistos.");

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

    /// <summary>Uma cor escrita em outro lugar não mudaria junto com as da paleta, e nada diria que ela existe.</summary>
    [Fact]
    public void Toda_cor_fica_na_paleta()
    {
        var folder = Path.Combine(fixture.RepositoryRoot, "src", "SbModKit.App");
        Assert.SkipUnless(Directory.Exists(folder), "O código da janela não está junto dos testes.");
        var colors = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Where(f => Path.GetExtension(f) is ".axaml" or ".cs" && Path.GetRelativePath(folder, f).Split(Path.DirectorySeparatorChar)[0] is not ("bin" or "obj"))
            .SelectMany(f => ColorsIn(f).Select(c => (File: Path.GetFileName(f), Color: c))).ToList();

        Assert.True(colors.Count(c => c.File == "Palette.axaml") > 50, "As cores da paleta não foram achadas.");
        var loose = colors.Where(c => c.File != "Palette.axaml").Select(c => $"{c.File}: {c.Color}").ToList();
        Assert.True(loose.Count == 0, string.Join('\n', loose));

        // Num layout, qualquer valor que o Avalonia leria como cor: "#FFC48C", "Red" ou a de uma sombra.
        static IEnumerable<string> ColorsIn(string file) => Path.GetExtension(file) == ".cs"
            ? ColorInCode().Matches(File.ReadAllText(file)).Select(m => m.Value)
            : XDocument.Load(file).Descendants().SelectMany(e => e.Attributes().Select(a => a.Value).Concat(e.Nodes().OfType<XText>().Select(t => t.Value)))
                .SelectMany(v => v.Split([' ', ',', '\n'], StringSplitOptions.RemoveEmptyEntries)).Where(v => v != "Transparent" && Color.TryParse(v, out _));
    }

    [GeneratedRegex(@"\bColor\.(From|Parse|TryParse)\w*|\b(Colors|Brushes)\.(?!Transparent\b)\w+|""#[0-9A-Fa-f]{3,8}""")]
    private static partial Regex ColorInCode();

    /// <summary>Cada tipo de controle e de texto que as telas usam, com as classes delas.</summary>
    private static StackPanel Pieces()
    {
        var icon = (Geometry)Application.Current!.FindResource("ReloadIcon")!;
        return new StackPanel
        {
            Margin = new Thickness(24),
            Spacing = 10,
            Children =
            {
                Row(new Button { Content = "Comum" }, new Button { Content = "Principal", Classes = { "accent" } }, new Button { Content = "Discreto", Classes = { "quiet" } }, new Button { Content = new PathIcon { Data = icon }, Classes = { "icon" } }),
                Row(new ToggleButton { Content = "Fechado", Classes = { "quiet" } }, new ToggleButton { Content = "Aberto", Classes = { "quiet" }, IsChecked = true }, new ToggleSwitch { OnContent = "Ligado", OffContent = "Desligado", IsChecked = true }, new ToggleSwitch { OnContent = "Ligado", OffContent = "Desligado" }),
                Row(new CheckBox { Content = "Marcada", IsChecked = true }, new CheckBox { Content = "Desmarcada" }, new RadioButton { Content = "Escolhida", IsChecked = true }, new RadioButton { Content = "Outra" }),
                Row(new TextBox { Text = "00_Merged_P", Width = 200 }, new TextBox { PlaceholderText = "Buscar", Width = 200 }, new ComboBox { ItemsSource = new[] { "Todos" }, SelectedIndex = 0, Width = 160 }),
                Row(new TabStrip { Classes = { "lists" }, ItemsSource = new[] { "Mods 144", "Logical Mods 2" }, SelectedIndex = 0 }),
                new ListBox { Classes = { "nav" }, ItemsSource = new[] { new TextBlock { Text = "Mods" }, new TextBlock { Text = "Downloads" } }, SelectedIndex = 0 },
                new ListBox { Classes = { "mods" }, ItemsSource = new[] { Item(), Item() }, SelectedIndex = 0 },
                new Expander { Header = "Ver cada arquivo", IsExpanded = true, Content = new TextBlock { Text = "SB/Content/Paks" } },
                new Border { Classes = { "card" }, Child = Item() },
                new ContentControl { Classes = { "warning" }, Content = new TextBlock { Text = "Feito para outra versão do jogo." } },
                new ContentControl { Classes = { "notice" }, Content = new SelectableTextBlock { Text = "O pacote foi instalado." } },
                new ContentControl { Classes = { "notice", "error" }, Content = new SelectableTextBlock { Text = "O Stellar Blade está aberto." } },
            },
        };

        static StackPanel Row(params Control[] controls)
        {
            var row = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 14 };
            row.Children.AddRange(controls);
            return row;
        }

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

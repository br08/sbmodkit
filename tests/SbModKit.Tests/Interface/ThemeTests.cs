using System.Text.RegularExpressions;
using System.Xml.Linq;
using Avalonia;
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
        Assert.All([("SBModKit", Names), (Shell.GameText, Names), ("150", Numbers), ("~", "Inter")], s => Assert.Contains(s, seen));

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

        // A árvore marca os trechos que são números.
        static bool IsNumber(Control control, int start)
        {
            foreach (var part in (control as TextBlock)?.Inlines?.OfType<Run>() ?? [])
            {
                if (start < part.Text?.Length) return part.Classes.Contains("number");
                start -= part.Text?.Length ?? 0;
            }
            return false;
        }

        static bool Has(string font, char sign)
        {
            Assert.True(FontManager.Current.TryGetGlyphTypeface(new Typeface($"avares://SbModKit/Assets/Fonts/{font.Replace(" ", "")}#{font}"), out var typeface));
            return typeface.CharacterToGlyphMap.ContainsGlyph(sign);
        }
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
                new Border { Classes = { "warning" }, Child = new TextBlock { Text = "Feito para outra versão do jogo." } },
                new Border { Classes = { "notice" }, Child = new SelectableTextBlock { Text = "O pacote foi instalado." } },
                new Border { Classes = { "notice", "error" }, Child = new SelectableTextBlock { Text = "O Stellar Blade está aberto." } },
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

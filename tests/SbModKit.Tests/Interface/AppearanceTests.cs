using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.VisualTree;
using SbModKit.App.ViewModels;
using SbModKit.App.Views;
using SbModKit.Tests.Localization;

namespace SbModKit.Tests.Interface;

/// <summary>
/// O que o F8_INTERFACE.md diz da aparência, frase por frase, nos pontos que a janela desenha. As cores escritas aqui são as que ele e
/// o F11_VISUAL.md descrevem, e não as da paleta: trocada nela, uma cor também aparece.
/// </summary>
[Collection(LanguageCollection.Name)]
public sealed partial class AppearanceTests : AllScreens
{
    private static readonly Color Orange = Color.Parse("#F39A3F");

    /// <summary>A imagem é comparada com a do arquivo, onde nada foi escrito por cima.</summary>
    [AvaloniaTheory(Timeout = 60000)]
    [InlineData("na janela")]
    [InlineData("quando o jogo não abre")]
    public async Task O_espaco_fica_atras_de_tudo(string where)
    {
        await StartAsync();
        if (where == "quando o jogo não abre") Shell.StartError = "MOTIVO";
        var points = Enumerable.Range(0, 11).SelectMany(x => Enumerable.Range(0, 11).Select(y => new Point(950 + (x * 30), 480 + (y * 28)))).ToList();
        Screen.Pump();
        var drawn = Contrast.ColorsAt(Screen.Window, points);
        var alone = new MainWindow { Width = 1280, Height = 820, Content = new Image { Source = new Bitmap(AssetLoader.Open(new Uri("avares://SbModKit/Assets/Background.webp"))), Stretch = Stretch.UniformToFill } };
        alone.Show();
        var image = Contrast.ColorsAt(alone, points);
        alone.Close();

        // A borda do planeta passa por aqui, logo acima do rodapé: uma cor só não seria a imagem.
        Assert.True(image.Max(Contrast.Luminance) > 10 * image.Min(Contrast.Luminance), "A imagem é quase toda igual neste pedaço.");
        var (here, there) = drawn.Zip(image).MaxBy(pair => Distance(pair.First, pair.Second));
        Assert.True(Distance(here, there) <= 3, $"Num ponto está {here}, e na imagem, {there}.");
    }

    /// <summary>
    /// Os títulos têm traços finos, em que a suavização de sempre, que usa os três pontos de cor da tela, aparece como franjas: verde
    /// de um lado, vermelho do outro. Sem elas, cada ponto fica entre a cor do fundo e o laranja.
    /// </summary>
    [AvaloniaFact(Timeout = 120000)]
    public async Task Todo_titulo_e_laranja_e_sem_franjas()
    {
        await StartAsync();
        var seen = new HashSet<string>();

        await VisitAllAsync(() =>
        {
            if (TitleNow() is not { } title) return [];
            seen.Add(title);
            // As abas também têm o nome de cada tela.
            var text = Screen.All<TextBlock>(t => t.Text == title && t.FindAncestorOfType<TabStrip>() is null).Last();
            var (inked, farthest) = Contrast.MixOf(text, Orange);
            return inked < 20 ? [$"o título \"{title}\" não é laranja"] : farthest > 4 ? [$"o título \"{title}\" tem um ponto a {farthest} da mistura do laranja com o fundo"] : [];
        });

        Assert.True(seen.Count >= 19, $"Só {seen.Count} títulos foram vistos: {string.Join("; ", seen)}");

        string? TitleNow() => Shell switch
        {
            { IsBusy: true } => null,
            { StartError: not null } => Texts.Tr("Couldn't open the game"),
            { Dialog: { } install } => install.Title,
            { SwitchDialog: { } change } => change.Title,
            { MissingDialog: { } missing } => missing.Title,
            { DeleteDialog: { } delete } => delete.Title,
            { Page: DownloadsViewModel { NeedsFolder: true } } => Texts.Tr("Where are the mods you download?"),
            // Em Juntar Mods, é quantos mods foram escolhidos e, na revisão, quais são.
            { Page: MergeViewModel merge } => merge.IsReviewing ? merge.Heading : merge.ChosenText,
            // Em Mods, o título é o do grupo aberto ao lado; o de um desligado fica apagado, como o resto dele.
            { Page: ModsViewModel mods } => mods.Detail?.Shown is { IsOn: true } group ? group.Title : null,
            // Em Arquivos em Comum, é o caso do conjunto escolhido.
            { Page: SharedViewModel shared } => shared.Selected?.Headline,
            // Em Pacotes e em Perfis, o que sai em laranja é um número: quanto o pacote muda e quantos mods ficam ligados.
            { Page: PackagesViewModel or ProfilesViewModel } => null,
            _ => Shell.Page!.Title,
        };
    }

    /// <summary>Uma etiqueta, uma linha solta, o título de um bloco e o texto de uma caixa, nas telas que têm algo assim.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task O_que_pede_atencao_sai_num_laranja_mais_claro()
    {
        await StartAsync();
        Screen.Window.Height = 2000;
        var downloads = PageOf<DownloadsViewModel>();
        PageOf<ProfilesViewModel>().NewName = "UM";
        var alerts = new Dictionary<PageViewModel, string[]>
        {
            [Mods] = ["com aviso", "sem efeito hoje", "5 mods estão em pastas com outro nome."],
            [downloads] = ["arquivos em comum", "teclas em comum", "não deu para ler"],
            [PageOf<PackagesViewModel>()] = ["Feito para a versão do jogo de 01/06/2025. Refaça-o para a atual."],
            [PageOf<ProfilesViewModel>()] = ["Já existe um perfil chamado UM.", "Falta 1 mod: SAIU_P."],
        };
        foreach (var (page, texts) in alerts)
        {
            await ShowAsync(page);
            if (page is PackagesViewModel packages) packages.Selected = packages.Packages.Single(p => p.IsOutdated);
            if (page is ProfilesViewModel profiles) profiles.Selected = profiles.Profiles.Single(p => p.Name == "UM");
            Screen.Pump();
            AssertLightOrange(texts);
        }

        await ShowAsync(downloads);
        downloads.Selected = downloads.Items.Single(i => i.FileName == "RUIM.rar");
        Screen.Pump();
        AssertLightOrange(["Não deu para ler: está protegido por senha."]);
        await ShowAsync(Mods);
        foreach (var (id, texts) in new Dictionary<string, string[]>
        {
            [Alfa] = ["4 avisos sobre os arquivos do mod", "Parece ser só tabela velha, e não intenção do autor. Desligue para ficar com o conteúdo atual do jogo."],
            [Beta] = ["Hoje não tem efeito: no único arquivo dele, vale o 00_DELTA_P."],
            [Delta] = ["não está mais no jogo"],
        })
        {
            Mods.Selected = Mods.Items.Single(i => i.Mod.Id == id);
            await Screen.WaitAsync();
            AssertLightOrange(texts);
        }

        // O item escolhido é branco, e nele o laranja é escuro.
        Mods.Selected = Mods.Items.Single(i => i.Mod.Id == Beta);
        await Screen.WaitAsync();
        var onWhite = Screen.Drawn(Screen.Find<TextBlock>(t => t.Text == "sem efeito hoje" && t.FindAncestorOfType<ListBoxItem>()!.IsSelected)).Single().Color;
        Assert.True(HueOf(onWhite) is > 20 and < 40 && Contrast.Luminance(onWhite) < Contrast.Luminance(Orange), $"No item escolhido, \"sem efeito hoje\" saiu em {onWhite}.");

        void AssertLightOrange(string[] texts) => Assert.All(texts, wanted =>
        {
            var colors = Screen.All<TextBlock>(t => TextOf(t) == wanted && t.FindAncestorOfType<ListBoxItem>()?.IsSelected != true).SelectMany(Screen.Drawn).Select(run => run.Color).Distinct().ToList();
            Assert.True(colors.Count > 0 && colors.TrueForAll(IsLightOrange), $"\"{wanted}\" saiu em {(colors.Count == 0 ? "lugar nenhum" : string.Join(", ", colors))}.");
        });
    }

    /// <summary>Entre o amarelo e o vermelho, e com mais luz que a cor de destaque.</summary>
    private static bool IsLightOrange(Color color) => HueOf(color) is > 20 and < 40 && Contrast.Luminance(color) > Contrast.Luminance(Orange);

    /// <summary>As marcas das escolhas que não têm halo: o mesmo lugar é olhado no que está escolhido e num vizinho dele.</summary>
    [AvaloniaTheory(Timeout = 60000)]
    [InlineData("a tela aberta, no topo")]
    [InlineData("a aba")]
    [InlineData("o filtro, na coluna deles")]
    [InlineData("a opção")]
    [InlineData("o item de uma lista que abre")]
    public async Task Cada_outra_escolha_tem_uma_marca_branca(string what)
    {
        await StartAsync();
        Screen.Window.Height = 1600;
        if (what == "a opção")
        {
            await ShowAsync(Merge);
            await Shell.MergeAsync([.. _kit.Mods.Where(m => m.Id is Alfa or Beta)]);
            Merge.Conflicts[0].Options[0].IsChosen = true;
        }
        if (what == "o filtro, na coluna deles") await ShowAsync(PageOf<DownloadsViewModel>());
        if (what == "o item de uma lista que abre") Screen.Find<ComboBox>().IsDropDownOpen = true;
        await Screen.WaitAsync();

        var (chosen, other) = what switch
        {
            "a tela aberta, no topo" => Pick<TabStripItem>(IsPage, i => i.IsSelected),
            "a aba" or "o filtro, na coluna deles" => Pick<TabStripItem>(i => !IsPage(i), i => i.IsSelected),
            "a opção" => Pick<RadioButton>(_ => true, r => r.IsChecked == true),
            _ => Pick<ComboBoxItem>(_ => true, i => i.IsSelected),
        };

        Assert.True(ShareOfWhite(chosen) > 0.9, $"Só {ShareOfWhite(chosen):0%} da marca é branca.");
        Assert.True(ShareOfWhite(other) == 0, $"{ShareOfWhite(other):0%} do lugar da marca é branco sem a escolha.");
        // Numa aba e num filtro, o nome também muda de cor.
        if (chosen is TabStripItem) Assert.Equal((true, false), (IsNameWhite(chosen), IsNameWhite(other)));
        // Só a lista que abre tem um item branco inteiro, como as de mods e de downloads. Em volta dele não há o azul do halo.
        if (chosen is ComboBoxItem && AreaOf(chosen) is var item)
        {
            var bluest = Contrast.ColorsAt(Screen.Window, PointsIn(new Rect(item.X, item.Y - 2, item.Width, 1)).Concat(PointsIn(new Rect(item.X, item.Bottom + 1, item.Width, 1)))).MaxBy(c => c.B - c.R);
            Assert.True(bluest.B - bluest.R < 25, $"Em volta do item há {bluest}.");
        }

        (Control Chosen, Control Other) Pick<T>(Func<T, bool> where, Func<T, bool> isChosen)
            where T : Control => Screen.All(where).ToList() is var all ? (all.First(isChosen), all.First(c => !isChosen(c))) : default;

        static bool IsNameWhite(Control tab) => InkOf(tab.GetVisualDescendants().OfType<TextBlock>().First()) == Colors.White;

        double ShareOfWhite(Control control)
        {
            var colors = Contrast.ColorsAt(Screen.Window, PointsIn(MarkOf(control)));
            return (double)colors.Count(c => Distance(c, Colors.White) <= 3) / colors.Count;
        }

        Rect MarkOf(Control control) => control switch
        {
            // O traço da esquerda, o de baixo, da largura do nome, e o lado da linha ou do item em que não há nada escrito.
            TabStripItem { DataContext: DownloadFilter } => AreaOf(control) is var area ? new Rect(area.X, area.Center.Y - 10, 2, 20) : default,
            TabStripItem tab => AreaOf(tab).Deflate(new Thickness(tab.Padding.Left, 0, tab.Padding.Right, 0)) is var area ? new Rect(area.X + 2, area.Bottom - 4, area.Width - 4, 2) : default,
            RadioButton => AreaOf(control) is var area ? new Rect(area.X + 3, area.Y + 6, 7, area.Height - 12) : default,
            _ => AreaOf(control) is var area ? new Rect(area.Right - 12, area.Y + 4, 8, area.Height - 8) : default,
        };
    }

    private static bool IsPage(TabStripItem tab) => tab.FindAncestorOfType<TabStrip>()!.Classes.Contains("pages");

    /// <summary>Além do traço, a tela aberta tem o nome em branco, e as outras, em cinza. O ponto e a contagem são o que há de laranja no topo.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task O_topo_tem_a_tela_aberta_em_branco_e_a_atencao_em_laranja()
    {
        await StartAsync();
        foreach (var page in new[] { Mods, Shell.Pages[^2] })
        {
            await ShowAsync(page);
            var tabs = Screen.All<TabStripItem>(IsPage).ToList();
            Assert.Equal(6, tabs.Count);
            Assert.All(tabs, tab =>
            {
                var name = tab.GetVisualDescendants().OfType<TextBlock>().Single();
                Assert.Equal(Screen.ColorOf(tab.DataContext == page ? "StrongTextBrush" : "TabTextBrush"), Assert.Single(Screen.Drawn(name)).Color);
            });
        }

        var dot = Screen.Find<PathIcon>(i => i.Classes.Contains("dot"));
        Assert.IsType<PackagesViewModel>(dot.DataContext);
        Assert.InRange(HueOf(Contrast.ColorsAt(Screen.Window, [AreaOf(dot).Center]).Single()), 10, 40);
        Assert.Equal(Orange, Assert.Single(Screen.Drawn(Screen.Find<TextBlock>(t => t.Classes.Contains("count")))).Color);
    }

    /// <summary>A cor da caixa é a que ela soma ao que está atrás: o fundo é azulado, e a caixa, translúcida.</summary>
    [AvaloniaTheory(Timeout = 60000)]
    [InlineData("aviso", 20, 40)]
    [InlineData("erro", -20, 20)]
    [InlineData("recado", 200, 220)]
    public async Task Cada_caixa_de_recado_tem_a_cor_dela(string kind, int from, int to)
    {
        await StartAsync();
        if (kind != "aviso") Shell.Notice = new Notice("RECADO", IsError: kind == "erro");
        Screen.Pump();
        var text = Screen.Find<TextBlock>(t => t.Text == (kind == "aviso" ? Mods.FoldersText : "RECADO"));
        var box = text.FindAncestorOfType<ContentControl>()!;
        var points = AreaOf(box) is var area ? PointsIn(new Rect(area.X + 3, area.Y + 6, 6, area.Height - 12)) : [];
        var with = Contrast.ColorsAt(Screen.Window, points);
        box.Opacity = 0;
        var without = Contrast.ColorsAt(Screen.Window, points);

        Assert.InRange(TurnOf(Screen.Drawn(text).First().Color), from, to);
        var turns = with.Zip(without).Select(pair => TurnOf(Color.FromRgb(More(pair.First.R, pair.Second.R), More(pair.First.G, pair.Second.G), More(pair.First.B, pair.Second.B)))).ToList();
        Assert.True(turns.Min() >= from && turns.Max() <= to, $"A caixa soma cores de {turns.Min():0}° a {turns.Max():0}°, como {with[0]} no lugar de {without[0]}.");

        static byte More(byte with, byte without) => (byte)Math.Max(0, with - without);

        // O vermelho fica dos dois lados do zero.
        static double TurnOf(Color color) => HueOf(color) is var hue && hue > 300 ? hue - 360 : hue;
    }

    /// <summary>
    /// O grupo desligado fica apagado só no que está escrito. Com o cartão inteiro mais transparente, a borda do planeta aparecia mais
    /// atrás dele, e o texto deixava de dar para ler.
    /// </summary>
    [AvaloniaFact(Timeout = 60000)]
    [Triggers("ModDetailView", "Classes.off")]
    public async Task Num_grupo_desligado_o_texto_fica_mais_apagado_e_o_cartao_igual()
    {
        await StartAsync();
        Screen.Window.Height = 1600;
        Mods.Selected = Mods.Items.Single(i => i.Mod.Id == Alfa);
        await Screen.WaitAsync();
        var group = Mods.Detail!.Groups.Single(g => g.Group.Changes.Contains(Execution));
        (group.IsOpen, group.ShowsChanges) = (true, true);
        Screen.Pump();
        // A linha dele na lista e, ao lado, o que ele faz.
        var card = Screen.All<Border>(b => b.DataContext == group && b.Classes.Contains("card")).Single();
        var side = Screen.All<Border>(b => b.DataContext == group && b.Classes.Contains("group") && b != card).Single();

        var (textsOn, cardOn) = await LookAsync(true);
        var (textsOff, cardOff) = await LookAsync(false);

        var (before, after) = cardOn.Zip(cardOff).MaxBy(pair => Distance(pair.First, pair.Second));
        Assert.True(Distance(before, after) <= 1, $"O cartão passou de {before} a {after}.");
        Assert.Equal(textsOn.Select(t => t.Text), textsOff.Select(t => t.Text));
        Assert.True(textsOn.Count > 8, $"Só {textsOn.Count} textos foram vistos.");
        Assert.All(textsOn.Zip(textsOff), pair =>
        {
            var ((text, on), (_, off)) = pair;
            // O que já era da cor do texto de apoio não tem como ficar mais apagado e ainda dar para ler.
            Assert.True(on < 0.5 ? off <= on + 0.01 : off < 0.7 * on, $"\"{text}\" passou de {on:0.00} a {off:0.00} de luz");
        });

        // De cada texto, a luz do ponto mais claro. O da chave muda junto com ela, e os botões e os campos continuam a funcionar.
        async Task<(List<(string Text, double Light)> Texts, IReadOnlyList<Color> Card)> LookAsync(bool isOn)
        {
            group.IsOn = isOn;
            await Screen.WaitAsync();
            await Task.Delay(200, TestContext.Current.CancellationToken);
            Screen.Pump();
            var texts = new[] { card, side }.SelectMany(b => b.GetVisualDescendants()).OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Bounds.Width > 0 && TextOf(t) != "" && t.FindAncestorOfType<TextBox>() is null && t.FindAncestorOfType<Button>() is null or (ToggleButton and not ToggleSwitch)).ToList();
            return ([.. texts.Select(t => (TextOf(t), Contrast.ColorsAt(Screen.Window, PointsIn(AreaOf(t))).Max(Contrast.Luminance)))], Contrast.ColorsAt(Screen.Window, AreaOf(card) is var area ? PointsIn(new Rect(area.X + 3, area.Y + 4, 6, area.Height - 8)) : []));
        }
    }

    /// <summary>
    /// Selecionar só troca as cores. Para isso o Avalonia refaz cada trecho, e ele precisa voltar igual: na árvore, um número tem outra
    /// letra e é maior, e um valor é em negrito. O que está escrito é comparado ponto por ponto, antes e depois.
    /// </summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Selecionar_um_texto_nao_mexe_nas_letras()
    {
        await StartAsync();
        Screen.Window.Height = 2000;
        Mods.Selected = Mods.Items.Single(i => i.Mod.Id == Alfa);
        await Screen.WaitAsync();
        foreach (var group in Mods.Detail!.Groups) (group.IsOpen, group.ShowsChanges) = (true, true);
        Shell.Notice = new Notice("RECADO", IsError: true);
        Screen.Pump();
        foreach (var arrow in Screen.All<ToggleButton>(b => b.Classes.Contains("chevron")).ToList()) arrow.IsChecked = true;
        Screen.Pump();

        var field = Screen.Find<TextPresenter>(f => f.Text == Mods.Detail.PackageName);
        // Sem nada selecionado, o cursor aparece em cima da primeira letra.
        field.CaretBrush = Brushes.Transparent;
        var moved = LookAt([.. Screen.All<SelectableTextBlock>()]).Concat(LookAt([field])).ToList();
        Screen.Window.Height = 1200;
        foreach (var text in Screen.All<SelectableTextBlock>().ToList()) text.SelectAll();
        Screen.Save("0-selecionado");

        Assert.Superset(new HashSet<string> { "number", "key", "value" }, moved.Where(m => m.Part.Run is not null).SelectMany(m => m.Part.Run!.Classes).ToHashSet());
        Assert.True(moved.TrueForAll(m => m.Share < 0.02), string.Join('\n', moved.Where(m => m.Share >= 0.02).Select(m => $"\"{m.Part.Text}\": {m.Share:0%} do que está escrito mudou de lugar")));

        // Em que parte dos pontos bem cobertos de tinta, antes ou depois, não há quase nenhuma na outra vez.
        List<(Contrast.Part Part, double Share)> LookAt(List<Control> texts)
        {
            foreach (var text in texts) Contrast.SetSelected(text, false);
            Screen.Pump();
            var parts = texts.SelectMany(t => Contrast.PartsOf(t, Screen.Window)).ToList();
            var points = parts.SelectMany(p => p.Points).ToList();
            var (plain, behind) = (Contrast.ColorsAt(Screen.Window, points), Contrast.ColorsBehind(Screen.Window, texts, points));
            foreach (var text in texts) Contrast.SetSelected(text, true);
            var selected = Contrast.ColorsAt(Screen.Window, points);
            foreach (var text in texts) Contrast.SetSelected(text, false);

            var highlight = Screen.ColorOf("TextControlSelectionHighlightColor");
            var (found, start) = (new List<(Contrast.Part, double)>(), 0);
            foreach (var part in parts)
            {
                var before = InkIn(i => Distance(plain[start + i], behind[start + i]), part.Points.Count);
                var after = InkIn(i => Distance(selected[start + i], highlight), part.Points.Count);
                found.Add((part, (double)before.Zip(after).Count(pair => pair is (> 0.7, < 0.2) or (< 0.2, > 0.7)) / before.Count(ink => ink > 0.7)));
                start += part.Points.Count;
            }
            return found;
        }

        static List<double> InkIn(Func<int, int> distance, int count)
        {
            var distances = Enumerable.Range(0, count).Select(distance).ToList();
            return [.. distances.Select(d => (double)d / distances.Max())];
        }
    }

    private async Task StartAsync()
    {
        System.IO.File.WriteAllText(SettingsFile, """{ "language": "pt-BR" }""");
        await FillAsync();
        await OpenAsync(LanguageCollection.All);
    }

    private Rect AreaOf(Control control) => new Rect(control.Bounds.Size).TransformToAABB(control.TransformToVisual(Screen.Window)!.Value);

    private static List<Point> PointsIn(Rect area) =>
        [.. Enumerable.Range((int)Math.Round(area.Y), (int)Math.Round(area.Height)).SelectMany(y => Enumerable.Range((int)Math.Round(area.X), (int)Math.Round(area.Width)).Select(x => new Point(x, y)))];

    private static double HueOf(Color color) => color.ToHsv().H;

    private static int Distance(Color a, Color b) => Contrast.Distance(a, b);
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using SbModKit.App.ViewModels;
using SbModKit.Core.Domain;

namespace SbModKit.Tests.Interface;

/// <summary>A tela dos arquivos baixados, com downloads inventados, parecidos com os de verdade.</summary>
public class DownloadsScreenTests
{
    private const string Hair = "/Game/Art/Character/PC/00_HR/EVE_HR_11/Materials/MI_EVE_HR_11_TypeA";

    private static readonly ModPackage Orange = Hairs("Orange");

    private static FakeKit Kit()
    {
        var kit = new FakeKit();
        var dead = Samples.Mod("Smooth Combat/DeadEnemy_NoSlowMo_P", "/Game/Local/Data/CharacterDeadTable");
        var shield = Samples.Mod("ESE-Shield/ESE-Shield_P", Samples.Effects);
        kit.Mods.AddRange([dead, shield, Samples.Mod("AiO/Eve-All-in-One-Mod_P", Samples.Effects, Samples.Skills) with { Fingerprint = "versão antiga" }, Orange]);
        kit.Downloads.AddRange(
        [
            Samples.Download(
                "Smooth Combat - No Slow Motion-3115-1-1-1779743574.zip", 5,
                dead with { Id = "DeadEnemy_NoSlowMo_P" }, Samples.Mod("BetaBurst_NoSlowMo_P", "/Game/Art/Show/CH_P_EVE_01/Skill/P_Eve_Sword_Beta_ChainStab1_Ex")),
            Samples.Download("Eve All-in-One Mod-1234-1-3-1775820800.7z", 18, Samples.Mod("Eve-All-in-One-Mod_P", Samples.Effects, Samples.Skills)),
            Samples.Download("Kasim's Signature Hair Colors-578-1-0-1750412901.zip", 6, [.. new[] { "Blue", "Green", "Purple", "Red" }.Select(Hairs), Orange]) with
            {
                Others = [new ArchivedFile("Colors/Blue/pic.png", 1_250_000, null), new ArchivedFile("Extra v2.0", 125_730_065, null) { IsArchive = true }],
            },
            Samples.Download("Luz 3972 4 2026-10-17T18-42Z GexC8iZpo.zip", 7, Samples.Script("Luz") with { Files = ["main.lua", "config.lua"] }),
            Samples.Download("StellarTool-0.6.10.zip", 4) with { Note = "é um programa (StellarTool.exe).", Others = [new ArchivedFile("StellarTool.exe", 4_495_872, null)] },
            Samples.Download("Cortado-9-1-0-1755820800.rar", 3) with { Problem = Message.Raw("está incompleto ou corrompido. Baixe-o de novo.") },
        ]);
        kit.Ignored.AddRange(["baixando.zip.crdownload", "Extraídos/"]);
        return kit;
    }

    private static ModPackage Hairs(string color) => Samples.Mod($"Kasim's Signature Colors/{color}/KasimSignature{color}_P") with
    {
        Fingerprint = "f-" + color,
        Assets = [new ProvidedAsset(Hair, "x", 3, "MaterialInstanceConstant", true, 1000, false)],
    };

    private static async Task<(ShellViewModel Shell, DownloadsViewModel Downloads, FakeKit Kit, FakePlatform Platform)> OpenAsync(FakeKit? kit = null)
    {
        kit ??= Kit();
        var platform = new FakePlatform(_ => kit);
        var shell = new ShellViewModel(platform);
        await shell.StartAsync();
        var downloads = shell.Pages.OfType<DownloadsViewModel>().Single();
        shell.Page = downloads;
        await downloads.ShowAsync();
        return (shell, downloads, kit, platform);
    }

    [AvaloniaFact]
    [Triggers("DownloadsView", "ShowFolderCommand")]
    public async Task Mostra_o_que_ha_em_cada_arquivo_baixado()
    {
        var kit = Kit();
        var platform = new FakePlatform(_ => kit);
        var shell = new ShellViewModel(platform);
        using var screen = new Screen(shell);
        await shell.StartAsync();
        screen.Pump();
        // Só quem abre a tela espera pela leitura dos downloads.
        Assert.Empty(kit.DownloadScans);

        screen.Click(screen.Find<TabStripItem>(i => i.DataContext is DownloadsViewModel));
        var downloads = Assert.IsType<DownloadsViewModel>(shell.Page);
        Assert.Equal([false], kit.DownloadScans);
        Assert.Equal("6 arquivos em /baixados; 1 não instalado; 1 que não deu para ler", downloads.Summary);
        screen.Click(screen.Find<ListBoxItem>(i => i.DataContext is DownloadItem { Title: "Kasim's Signature Hair Colors" }));
        Assert.Equal("Kasim's Signature Hair Colors", downloads.Detail?.Item.Title);
        var blue = downloads.Detail!.Mods.Single(m => m.Name == "KasimSignatureBlue_P");
        screen.Click(screen.Find<ToggleButton>(b => b.DataContext == blue && b is not CheckBox));
        Assert.True(blue.IsOpen);
        screen.Find<TextBlock>(t => t.Text == "O que há nele");
        // Embaixo da lista, o que ficou de fora dela. No cartão de baixo, em que pasta vai cada tipo.
        var (list, ignored) = (screen.AreaOf(screen.Find<ListBox>(l => l.DataContext == downloads)), screen.AreaOf(screen.Find<TextBlock>(t => t.Text == "Ficaram de fora, porque não são zip, 7z nem rar: baixando.zip.crdownload, Extraídos/")));
        Assert.True(ignored.Top >= list.Bottom && ignored.X >= list.X && ignored.X < list.Right, $"{ignored} não está embaixo da lista, em {list}.");
        var folders = screen.Find<TextBlock>(t => t.Text == @"Ao instalar, mods em pak vão em SB\Content\Paks\~mods.");
        Assert.Contains(folders.GetVisualAncestors(), a => a is Border border && border.Classes.Contains("footer"));
        screen.Save("10-downloads");
        screen.Click(screen.Button("Abrir a pasta"));
        Assert.Equal(["/baixados"], platform.Shown);

        // O último da lista só é desenhado depois de rolar até ele.
        screen.Find<ListBox>(l => l.DataContext == downloads).ScrollIntoView(downloads.Items.Single(i => i.Title == "Cortado"));
        screen.Pump();
        screen.Click(screen.Find<ListBoxItem>(i => i.DataContext is DownloadItem { Title: "Cortado" }));
        screen.Save("10b-downloads-que-nao-deu-para-ler");
        screen.AssertNoBindingErrors();
    }

    /// <summary>Numa janela larga, os filtros ficam à vista, com quantos downloads cada um deixa. Numa estreita, numa lista que abre.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Cada_filtro_diz_quantos_downloads_deixa()
    {
        var kit = Kit();
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        using var screen = new Screen(shell);
        await shell.StartAsync();
        var downloads = shell.Pages.OfType<DownloadsViewModel>().Single();
        shell.Page = downloads;
        await screen.WaitAsync();

        Assert.Empty(screen.All<ComboBox>(c => c.DataContext == downloads));
        Assert.Equal(["6", "1", "3", "0", "2", "2"], downloads.Filters.Select(f => f.Count));
        // Cada um diz o que é, ao lado da lista.
        var list = screen.AreaOf(screen.Find<ListBox>(l => l.DataContext == downloads));
        Assert.All(downloads.Filters, f =>
        {
            screen.Find<TextBlock>(t => t.DataContext == f && t.Text == f.Text);
            var tab = screen.AreaOf(screen.Find<TabStripItem>(t => t.DataContext == f));
            Assert.True(tab.Right <= list.X && tab.Y < list.Bottom, $"{f.Text} está em {tab}, e a lista, em {list}.");
        });
        for (var i = downloads.Filters.Count - 1; i >= 0; i--)
        {
            var filter = downloads.Filters[i];
            screen.Click(screen.Find<TabStripItem>(t => t.DataContext == filter));
            Assert.Equal((i, filter.Count), (downloads.Filter, $"{downloads.Items.Count}"));
            screen.Find<TextBlock>(t => t.DataContext == filter && t.Text == filter.Count);
        }
        // A conta é a da pasta inteira, e a busca não a muda.
        downloads.Query = "deadenemy";
        screen.Pump();
        Assert.Single(downloads.Items);
        Assert.Equal(["6", "1", "3", "0", "2", "2"], screen.All<TabStripItem>(t => t.DataContext is DownloadFilter).Select(t => t.GetVisualDescendants().OfType<TextBlock>().Single(b => b.Classes.Contains("number")).Text));
        downloads.Query = "";
        screen.Pump();

        (screen.Window.Width, screen.Window.Height) = (960, 600);
        screen.Pump();
        Assert.Empty(screen.All<TabStripItem>(t => t.DataContext is DownloadFilter));
        var box = screen.Find<ComboBox>(c => c.DataContext == downloads);
        Assert.Equal(downloads.Filters, box.Items);
        box.SelectedIndex = 4;
        screen.Pump();
        Assert.Equal((4, 2), (downloads.Filter, downloads.Items.Count));
        downloads.Selected = downloads.Items[0];
        screen.Save("10n-downloads-estreita");
        screen.AssertNoBindingErrors();
    }

    /// <summary>O nome quebra em linhas no espaço que há, sem sair da janela nem ir para cima do que está em volta.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Um_nome_comprido_quebra_em_linhas_no_cabecalho()
    {
        const string Long = "Traje de Noite com Asas, sem Jaqueta e em Alta Resolução, para a Eve e para a Kaya";
        var kit = Kit();
        kit.Downloads.Add(Samples.Download($"{Long}-1234-1-0-1750412901.zip", 5, Hairs("Pink")));
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        using var screen = new Screen(shell);
        await shell.StartAsync();
        var downloads = shell.Pages.OfType<DownloadsViewModel>().Single();
        shell.Page = downloads;
        await screen.WaitAsync();
        downloads.Selected = downloads.Items.Single(i => i.Title == Long);
        foreach (var width in new[] { 1280, 960 })
        {
            (screen.Window.Width, screen.Window.Height) = (width, 600);
            screen.Pump();
            screen.Save($"10o-download-com-nome-comprido-{width}");
            var name = screen.Find<SelectableTextBlock>(t => t.Text == Long && t.Classes.Contains("title"));
            Assert.True(name.TextLayout.TextLines.Count > 1);
            screen.AssertApart(screen.Find<ListBox>(l => l.DataContext == downloads), name, screen.Find<SelectableTextBlock>(t => t.DataContext == downloads.Detail && t.Text == downloads.Detail!.Item.FileName), screen.Button("Abrir a pasta"));
            screen.AssertBesideList(downloads, name);
            // O nome tem a largura toda, porque os botões ficam no rodapé: ao lado, eles o apertariam.
            var footer = screen.Find<Border>(b => b.Classes.Contains("footer"));
            Assert.Contains(footer, screen.Button("Abrir a pasta").GetVisualAncestors());
            Assert.Equal(footer.Bounds.Width, name.GetVisualParent<Control>()!.Bounds.Width, 1.0);
        }
    }

    /// <summary>
    /// Num download com vários mods, o que já está no jogo tem uma marca no lugar da caixa de marcar. Com um mod só, não há o que marcar, e
    /// a etiqueta basta.
    /// </summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task O_mod_que_ja_esta_instalado_tem_uma_marca_no_lugar_da_caixa()
    {
        var kit = Kit();
        kit.Downloads.Add(Samples.Download("Sozinho-1234-1-0-1750412901.zip", 5, kit.Mods.Single(m => m.Name == "KasimSignatureOrange_P")));
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        using var screen = new Screen(shell);
        await shell.StartAsync();
        var downloads = shell.Pages.OfType<DownloadsViewModel>().Single();
        shell.Page = downloads;
        await screen.WaitAsync();
        downloads.Selected = downloads.Items.Single(d => d.Title.StartsWith("Kasim", StringComparison.Ordinal));
        screen.Pump();
        screen.Save("10p-downloads-marca-de-ja-instalado");

        // Na lista de downloads, o desenho é o do tipo dos mods de cada um, ou uma caixa se ele não traz nenhum.
        Assert.Equal(
            ["Eve All-in-One Mod: TableIcon", "Kasim's Signature Hair Colors: LookIcon", "Luz: ScriptIcon", "Smooth Combat - No Slow Motion: TableIcon", "Sozinho: LookIcon", "StellarTool-0.6.10: BoxIcon"],
            screen.All<SbModKit.App.Views.HexIcon>(h => h.DataContext is DownloadItem { IsUnreadable: false }).Select(h => $"{((DownloadItem)h.DataContext!).Title}: {Screen.NameOf(h)}").Order(StringComparer.Ordinal));
        // O título da lista de mods diz quantos são e quantos já estão no jogo.
        Assert.Equal("O que há nele | 5 mods em pak · 1 de 5 instalado", string.Join(" | ", screen.Find<SbModKit.App.Views.SectionTitle>(t => t.DataContext == downloads.Detail).GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Text?.Length > 0).Select(t => t.Text)));
        Assert.Equal(["Blue: caixa", "Green: caixa", "Orange: marca", "Purple: caixa", "Red: caixa"], Marks().Order());
        var mark = screen.Find<Avalonia.Controls.Shapes.Path>(p => p.Classes.Contains("check") && p.DataContext is DownloadedModItem);
        Assert.Equal("instalado", ToolTip.GetTip(mark));
        Assert.True(mark.Bounds.Width > 5 && mark.Bounds.Height > 5, $"A marca saiu com {mark.Bounds}.");

        downloads.Selected = downloads.Items.Single(d => d.Title == "Sozinho");
        screen.Pump();
        Assert.Equal("instalado", Assert.Single(downloads.Detail!.Mods).State);
        Assert.Empty(Marks());
        screen.AssertNoBindingErrors();

        IEnumerable<string> Marks() => downloads.Detail!.Mods.SelectMany(m => new[]
        {
            screen.All<CheckBox>(c => c.DataContext == m).Any() ? "caixa" : null,
            screen.All<Avalonia.Controls.Shapes.Path>(p => p.DataContext == m && p.Classes.Contains("check")).Any() ? "marca" : null,
        }.OfType<string>().Select(what => $"{m.Name.Replace("KasimSignature", "").Replace("_P", "")}: {what}"));
    }

    [AvaloniaFact]
    public async Task Script_com_outra_configuracao_e_teclas_em_comum()
    {
        static ScriptConfig Config(string cfg, string main) =>
            SbModKit.Scanner.ScriptConfigReader.Read([("Luz.cfg", System.Text.Encoding.UTF8.GetBytes(cfg)), ("Scripts/main.lua", System.Text.Encoding.UTF8.GetBytes(main))]);
        var kit = new FakeKit();
        var light = Samples.Script("CharacterLightControl") with { Name = "CharacterLightControl", Fingerprint = "minha", Config = Config("Enabled=1\nTemperature=7500\nAnglePitch=-10", "RegisterKeyBind(Key.F9, function() end)\nRegisterKeyBind(Key.F10, function() end)") };
        kit.Mods.Add(light);
        kit.Downloads.AddRange(
        [
            Samples.Download("CharacterLightControl 3972 4 2026-10-17T18-42Z GexC8iZpo.zip", 7, light with { Fingerprint = "do autor", Config = Config("Enabled=0\nTemperature=6500\nAnglePitch=0", "RegisterKeyBind(Key.F9, function() end)\nRegisterKeyBind(Key.F10, function() end)") }),
            Samples.Download("UltraViolence-2.1.1.zip", 8, Samples.Script("UltraViolenceBlood") with { Name = "UltraViolenceBlood", Config = Config("", "-- SETTINGS\nlocal TOGGLE = Key.F10\nRegisterKeyBind(TOGGLE, function() end)\nRegisterKeyBind(Key.F11, function() end)") }),
        ]);
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        using var screen = new Screen(shell);
        await shell.StartAsync();
        screen.Pump();
        screen.Click(screen.Find<TabStripItem>(i => i.DataContext is DownloadsViewModel));
        var downloads = Assert.IsType<DownloadsViewModel>(shell.Page);

        Assert.Equal([("UltraViolence-2.1.1", true), ("CharacterLightControl", false)], downloads.Items.Select(d => (d.Title, d.HasSharedKeys)));
        // A situação é laranja nos dois lugares: na lista e, depois de escolhido, também no cartão do mod.
        Assert.Equal([true], AreOrange("instalado, com outra configuração"));
        screen.Click(screen.Find<ListBoxItem>(i => i.DataContext is DownloadItem { Title: "CharacterLightControl" }));
        var mod = Assert.Single(downloads.Detail!.Mods);
        Assert.Equal("instalado, com outra configuração", mod.State);
        Assert.Equal([true, true], AreOrange(mod.State));
        Assert.Contains("só a configuração muda, em 3 valores: Enabled, Temperature e AnglePitch", mod.Difference);
        // Instalar por cima apagaria a configuração do usuário.
        Assert.Equal((false, null), (downloads.Detail.CanInstall, mod.Obstacle));
        screen.Click(screen.Find<ToggleButton>(b => b.DataContext == mod && b.IsVisible && ((b.Content as TextBlock)?.Text ?? "").Contains("configurações")));
        Assert.True(mod.IsConfigOpen);
        screen.Save("10e-downloads-configuracao-do-script");

        screen.Click(screen.Find<ListBoxItem>(i => i.DataContext is DownloadItem { Title: "UltraViolence-2.1.1" }));
        var blood = Assert.Single(downloads.Detail!.Mods);
        Assert.Equal("Teclas: F10 e F11.", blood.Keys);
        Assert.Equal("A tecla F10 também é usada pelo CharacterLightControl, que está ligado.", blood.SharedKeys);
        screen.Save("10f-downloads-teclas-em-comum");
        screen.AssertNoBindingErrors();

        IEnumerable<bool> AreOrange(string tag) => screen.All<TextBlock>(t => t.Text == tag).Select(t => Screen.Drawn(t).First().Color.ToHsv() is { H: > 20 and < 40, S: > 0.3 });
    }

    /// <summary>
    /// Num download com mais de um mod: se todos estão no jogo e basta um com outra configuração, a lista diz isso, em laranja. Se só parte
    /// está, a etiqueta conta quantos, azulada, ainda que o outro esteja no jogo com outro conteúdo.
    /// </summary>
    [AvaloniaFact(Timeout = 60000)]
    [Triggers("DownloadsView", "Classes.attention")]
    public async Task Com_varios_mods_a_etiqueta_da_lista_e_laranja_se_um_deles_so_muda_a_configuracao()
    {
        static ScriptConfig Config(string cfg) => SbModKit.Scanner.ScriptConfigReader.Read([("Luz.cfg", System.Text.Encoding.UTF8.GetBytes(cfg))]);
        var kit = new FakeKit();
        var (light, wind) = (Samples.Script("Luz") with { Name = "Luz", Fingerprint = "minha", Config = Config("Enabled=1") }, Samples.Script("Vento") with { Name = "Vento", Fingerprint = "vento" });
        var (dress, glove) = (Samples.Mod("Traje/Traje_P") with { Fingerprint = "traje" }, Samples.Mod("Luva/Luva_P") with { Fingerprint = "luva antiga" });
        kit.Mods.AddRange([light, wind, dress, glove]);
        kit.Downloads.AddRange(
        [
            Samples.Download("Todos-1-1-0-1750412901.zip", 5, light with { Fingerprint = "do autor", Config = Config("Enabled=0") }, wind),
            Samples.Download("Parte-2-1-0-1750412901.zip", 6, dress, glove with { Fingerprint = "luva nova" }),
        ]);
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        using var screen = new Screen(shell);
        await shell.StartAsync();
        var downloads = shell.Pages.OfType<DownloadsViewModel>().Single();
        shell.Page = downloads;
        await screen.WaitAsync();
        downloads.Selected = null;
        screen.Pump();

        Assert.Equal(
            ["Parte: 1 de 2 instalado, azul", "Todos: todos instalados, 1 com outra configuração, laranja"],
            screen.All<TextBlock>(t => t.DataContext is DownloadItem item && t.Text == item.State)
                .Select(t => $"{((DownloadItem)t.DataContext!).Title}: {t.Text}, {(Screen.Drawn(t).First().Color.ToHsv().H switch { > 20 and < 40 => "laranja", > 190 and < 230 => "azul", var hue => $"{hue:0}" })}").Order(StringComparer.Ordinal));
        screen.AssertNoBindingErrors();
    }

    [Fact]
    public async Task Os_mais_novos_vem_primeiro_com_a_situacao_de_cada_um()
    {
        var (_, downloads, _, _) = await OpenAsync();

        Assert.Equal(
            [
                ("Eve All-in-One Mod", "instalado com outro conteúdo", true), ("Luz", null, false), ("Kasim's Signature Hair Colors", "1 de 5 instalado", true),
                ("Smooth Combat - No Slow Motion", "1 de 2 instalado", false), ("StellarTool-0.6.10", "sem mods", false), ("Cortado", null, false),
            ],
            downloads.Items.Select(d => (d.Title, d.State, d.HasRivals)));
        Assert.Equal("5 mods em pak · de 20/06/2025 · 1,8 MB", downloads.Items[2].Subtitle);
        Assert.Equal("Ficaram de fora, porque não são zip, 7z nem rar: baixando.zip.crdownload, Extraídos/", downloads.Ignored);
    }

    [Fact]
    public async Task O_detalhe_diz_o_que_cada_mod_disputa()
    {
        var (_, downloads, _, _) = await OpenAsync();

        downloads.Selected = downloads.Items.Single(d => d.Title == "Eve All-in-One Mod");
        var aio = Assert.Single(downloads.Detail!.Mods);
        Assert.Equal("O Eve-All-in-One-Mod_P que está instalado tem outro conteúdo: é outra versão, ou é esta com algum arquivo mudado.", aio.Difference);
        // A versão antiga dele não conta: esta a substituiria.
        Assert.Equal("1 arquivo em comum com o ESE-Shield_P, que está ligado.", aio.Rivals);
        // Com um mod só, a situação está no cartão dele.
        Assert.Equal((null, "instalado com outro conteúdo"), (downloads.Detail.State, aio.State));
        Assert.Equal(@"Ao instalar, mods em pak vão em SB\Content\Paks\~mods.", downloads.Detail.Destinations);
        Assert.Equal((true, false, "Instalar…", null), (downloads.Detail.CanInstall, downloads.Detail.Chooses, downloads.Detail.InstallText, aio.Obstacle));

        downloads.Selected = downloads.Items.Single(d => d.Title.StartsWith("Kasim", StringComparison.Ordinal));
        var detail = downloads.Detail!;
        Assert.Equal("1 de 5 instalado.", detail.State);
        Assert.Equal("1,8 MB · publicado em 20/06/2025 · baixado em 06/12/2026 · mod 578 do Nexus", detail.Facts);
        var blue = detail.Mods.Single(m => m.Name == "KasimSignatureBlue_P");
        Assert.Equal("1 arquivo em comum com o KasimSignatureOrange_P, que está ligado.", blue.Rivals);
        Assert.Equal("Neste download, KasimSignatureGreen_P, KasimSignatureOrange_P, KasimSignaturePurple_P e mais 1 também trazem arquivos dele.", blue.Siblings);
        var orange = detail.Mods.Single(m => m.Name == "KasimSignatureOrange_P");
        Assert.Equal(("instalado", null), (orange.State, orange.Rivals));
        Assert.Equal("Extra v2.0 é outro arquivo compactado. Para ver o que há dentro dele, extraia-o para a pasta de downloads.", detail.Inner);
        Assert.Equal("Outros arquivos, que não são parte de nenhum mod (2)", detail.OthersHeader);

        downloads.Selected = downloads.Items.Single(d => d.Title == "Luz");
        var script = Assert.Single(downloads.Detail!.Mods);
        Assert.Equal((false, "2 arquivos", "main.lua\nconfig.lua"), (script.CanShow, script.FilesHeader, script.FilesText));
        Assert.Equal(@"Ao instalar, mods do UE4SS vão em SB\Binaries\Win64\ue4ss\Mods.", downloads.Detail.Destinations);

        downloads.Selected = downloads.Items.Single(d => d.Title == "StellarTool-0.6.10");
        Assert.Equal(("Não traz nenhum mod: é um programa (StellarTool.exe).", "Arquivos dentro dele (1)", null), (downloads.Detail!.Note, downloads.Detail.OthersHeader, downloads.Detail.State));
        downloads.Selected = downloads.Items.Single(d => d.Title == "Cortado");
        Assert.Equal("Não deu para ler: está incompleto ou corrompido. Baixe-o de novo.", downloads.Detail!.Problem);
    }

    [Fact]
    public async Task Busca_pelo_nome_do_mod_que_esta_dentro_e_filtra_pela_situacao()
    {
        var (_, downloads, _, _) = await OpenAsync();
        downloads.Selected = downloads.Items.Single(d => d.Title == "Luz");
        var detail = downloads.Detail;

        downloads.Query = "deadenemy";
        Assert.Equal(["Smooth Combat - No Slow Motion"], downloads.Items.Select(d => d.Title));
        // O que está aberto continua aberto.
        Assert.Same(detail, downloads.Detail);
        downloads.Query = "";
        Assert.Equal("Luz", downloads.Selected?.Title);

        Assert.Equal(["Luz"], In(1));
        Assert.Equal(["Eve All-in-One Mod", "Kasim's Signature Hair Colors", "Smooth Combat - No Slow Motion"], In(2));
        Assert.Empty(In(3));
        Assert.Equal(["Eve All-in-One Mod", "Kasim's Signature Hair Colors"], In(4));
        Assert.Equal(["StellarTool-0.6.10", "Cortado"], In(5));

        IEnumerable<string> In(int filter)
        {
            downloads.Filter = filter;
            return [.. downloads.Items.Select(d => d.Title)];
        }
    }

    [AvaloniaFact]
    [Triggers("DownloadsView", "ShowCommand")]
    public async Task Ver_o_que_muda_abre_o_mod_na_tela_de_mods()
    {
        var kit = Kit();
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        using var screen = new Screen(shell);
        await shell.StartAsync();
        var downloads = shell.Pages.OfType<DownloadsViewModel>().Single();
        shell.Page = downloads;
        screen.Pump();
        downloads.Selected = downloads.Items.Single(d => d.Title == "Smooth Combat - No Slow Motion");
        screen.Pump();

        screen.Click(screen.All<Button>(b => b.Content is "Ver o que muda").Single(b => b.DataContext is DownloadedModItem { Name: "BetaBurst_NoSlowMo_P" }));

        var mods = Assert.IsType<ModsViewModel>(shell.Page);
        Assert.Equal(("BetaBurst_NoSlowMo_P", "/baixados/Smooth Combat - No Slow Motion-3115-1-1-1779743574.zip"), (mods.Selected!.Name, mods.Selected.Mod.Folder));
        Assert.Equal("BetaBurst_NoSlowMo_P", mods.Detail!.Item.Name);
        Assert.Single(shell.LooseMods);
        screen.Save("10c-downloads-ver-o-que-muda");

        // Um que já está instalado é mostrado onde está, e não como um avulso. E voltar não lê a pasta de novo.
        shell.Page = downloads;
        screen.Pump();
        screen.Click(screen.All<Button>(b => b.Content is "Ver o que muda").Single(b => b.DataContext is DownloadedModItem { Name: "DeadEnemy_NoSlowMo_P" }));
        Assert.Equal("Smooth Combat/DeadEnemy_NoSlowMo_P", mods.Selected!.Mod.Id);
        Assert.Single(shell.LooseMods);
        Assert.Equal([false], kit.DownloadScans);
        screen.AssertNoBindingErrors();
    }

    [AvaloniaFact]
    [Triggers("DownloadsView", "ChangeFolderCommand")]
    public async Task Sem_saber_onde_ficam_os_downloads_pede_a_pasta_e_a_guarda()
    {
        var kit = Kit();
        kit.DownloadsFolder = null;
        var platform = new FakePlatform(_ => kit) { PickedFolder = "/meus/downloads" };
        var shell = new ShellViewModel(platform);
        using var screen = new Screen(shell);
        await shell.StartAsync();
        screen.Pump();
        screen.Click(screen.Find<TabStripItem>(i => i.DataContext is DownloadsViewModel));
        var downloads = Assert.IsType<DownloadsViewModel>(shell.Page);
        Assert.True(downloads.NeedsFolder);
        Assert.Empty(kit.DownloadScans);
        screen.Save("10d-downloads-sem-pasta");

        screen.Click(screen.Button("Escolher a pasta…"));

        Assert.False(downloads.NeedsFolder);
        Assert.Equal(["/meus/downloads"], platform.SavedDownloads);
        Assert.Equal(6, downloads.Items.Count);
        Assert.StartsWith("6 arquivos em /meus/downloads", downloads.Summary);
        screen.AssertNoBindingErrors();
    }

    [Fact]
    public async Task Olhar_de_novo_continua_no_mesmo_download_com_a_situacao_de_agora()
    {
        var (_, downloads, kit, _) = await OpenAsync();
        downloads.Selected = downloads.Items.Single(d => d.Title == "Smooth Combat - No Slow Motion");
        kit.Mods.Add(Samples.Mod("Smooth Combat/BetaBurst_NoSlowMo_P") with { Fingerprint = "f-BetaBurst_NoSlowMo_P" });

        await downloads.ReloadCommand.ExecuteAsync(null);

        Assert.Equal([false, true], kit.DownloadScans);
        Assert.Equal(("Todos instalados.", null), (downloads.Detail!.State, downloads.Detail.Destinations));
        Assert.Equal("Smooth Combat - No Slow Motion", downloads.Selected?.Title);
    }

    /// <summary>O nome é o da página do Nexus, se ela é conhecida, e o do arquivo sem a parte que o site acrescenta, se não é.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task O_leitor_de_tela_diz_o_nome_de_cada_download()
    {
        var kit = Kit();
        var named = kit.Downloads[1];
        kit.Downloads[1] = named with { Archive = named.Archive with { PageName = "All-in-One da Eve" } };
        var (shell, downloads, _, _) = await OpenAsync(kit);
        using var screen = new Screen(shell);
        await screen.WaitAsync();

        Assert.Equal(
            ["All-in-One da Eve", "Cortado", "Kasim's Signature Hair Colors", "Luz", "Smooth Combat - No Slow Motion", "StellarTool-0.6.10"],
            screen.SpokenIn(downloads).Order(StringComparer.Ordinal));
        screen.AssertNoBindingErrors();
    }

    [AvaloniaFact]
    public async Task No_tema_escuro()
    {
        var shell = new ShellViewModel(new FakePlatform(_ => Kit()));
        using var screen = new Screen(shell);
        await shell.StartAsync();
        var downloads = shell.Pages.OfType<DownloadsViewModel>().Single();
        shell.Page = downloads;
        screen.Pump();
        downloads.Selected = downloads.Items[0];
        screen.Save("9-escuro-downloads");
        screen.AssertDark();
        screen.AssertNoBindingErrors();
    }
}

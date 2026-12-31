using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.VisualTree;
using SbModKit.App.ViewModels;
using SbModKit.App.Views;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Workspace;

namespace SbModKit.Tests.Interface;

/// <summary>
/// As marcas que dizem o estado de cada coisa numa tela: a de quem está nele e a falta dela nos outros. Um texto certo não prova que a
/// marca está lá, e por isso cada uma é lida no que a janela desenha.
/// </summary>
public sealed partial class AppearanceTests
{
    private static readonly Color Blue = Color.Parse("#4AA3FF");

    /// <summary>O hexágono e o nome. Um mod aberto de um arquivo não está desligado: ele nem está no jogo.</summary>
    [AvaloniaFact(Timeout = 60000)]
    [Triggers("ModsView", "Classes.off")]
    public async Task Um_mod_desligado_tem_o_hexagono_avermelhado_e_o_nome_apagado()
    {
        await StartAsync();
        Screen.Window.Height = 1600;
        _kit.Loose = Samples.Mod("SOLTO/SOLTO_P", Samples.Effects) with { Enabled = false, EnabledSource = ModPackage.NotInstalled };
        _platform!.PickedMod = "SOLTO.zip";
        Screen.Click(Screen.Button("Abrir arquivo…"));
        await Screen.WaitAsync();
        var seen = new List<string>();
        for (var tab = 0; tab < 3; tab++)
        {
            Mods.Tab = tab;
            Mods.Selected = null;
            await Screen.WaitAsync();
            foreach (var row in Rows<ModItem>())
            {
                var item = (ModItem)row.DataContext!;
                var (face, edge, drawing) = LookOf(row.GetVisualDescendants().OfType<HexIcon>().Single());
                var isOff = item.Mod.Name is "GAMA_P" or "SHOW_P" or "AINDA_P" or "TECLA";
                seen.Add(item.Mod.Name);
                Assert.True(new[] { face, edge, drawing }.All(c => IsReddish(c) == isOff), $"O hexágono de {item.Mod.Name} saiu com o fundo {face}, o contorno {edge} e o desenho {drawing}.");
                Assert.Equal((item.Mod.Name, Color.Parse(isOff ? "#A3ADB4" : "#E8EDF0")), (item.Mod.Name, InkOf(NameOf(row))));
            }
        }
        Assert.Superset(new HashSet<string> { "GAMA_P", "SHOW_P", "AINDA_P", "TECLA", "SOLTO_P", "ALFA_P", "LUZ", "BLUEPRINT" }, seen.ToHashSet());

        // Escolhido, um desligado fica como qualquer outro: o hexágono escuro, com o desenho branco, no item branco.
        Mods.Tab = 0;
        foreach (var name in new[] { "ALFA_P", "GAMA_P" })
        {
            Mods.Selected = Mods.Items.Single(i => i.Mod.Name == name);
            await Screen.WaitAsync();
            var row = Rows<ModItem>().Single(r => r.IsSelected);
            var (face, _, drawing) = LookOf(row.GetVisualDescendants().OfType<HexIcon>().Single());
            Assert.Equal((Color.Parse("#1F262C"), Colors.White), (face, drawing));
            Assert.Equal(Color.Parse("#1D2226"), InkOf(NameOf(row)));
        }
        Screen.AssertNoBindingErrors();

        static bool IsReddish(Color color) => color.R - Math.Max(color.G, color.B) >= 12;
    }

    /// <summary>
    /// Numa janela larga, o que o grupo faz fica longe da linha dele, e é a marca que diz de qual é. Numa estreita, ele abre dentro da
    /// própria linha, e não há o que marcar.
    /// </summary>
    [AvaloniaFact(Timeout = 60000)]
    [Triggers("ModDetailView", "Classes.groups", "Classes.shown")]
    public async Task So_o_grupo_mostrado_ao_lado_e_um_cartao_azul_com_uma_seta()
    {
        await StartAsync();
        Screen.Window.Height = 1600;
        Mods.Selected = Mods.Items.Single(i => i.Mod.Id == Alfa);
        await Screen.WaitAsync();
        var groups = Mods.Detail!.Groups;
        Assert.True(groups.Count > 3);
        AssertMarked(null);

        foreach (var group in new[] { groups[1], groups[2] })
        {
            Screen.Click(HeaderOf(group));
            AssertMarked(group);
        }
        // A lista vai até o pé da tela, e o cartão de Gerar pacote fica ao lado dela, embaixo do que o grupo faz.
        var (list, package, side) = (AreaOf(Screen.Find<ScrollViewer>(s => s.Name == "Scroll")), AreaOf(Screen.Find<Border>(b => b.Name == "Package")), AreaOf(Screen.Find<GroupView>()));
        Assert.True(package.X >= list.Right && package.Y >= side.Y && Math.Abs(package.Bottom - list.Bottom) <= 1, $"A lista está em {list}, o cartão, em {package}, e o que o grupo faz, em {side}.");
        // Desligado, ele continua a ser o que está ao lado.
        groups[2].IsOn = false;
        await Screen.WaitAsync();
        AssertMarked(groups[2]);

        Screen.Window.Width = 960;
        Screen.Pump();
        Assert.Same(groups[2], Assert.Single(Screen.All<GroupView>()).DataContext);
        AssertMarked(null);
        Screen.AssertNoBindingErrors();

        void AssertMarked(GroupViewModel? shown)
        {
            // Fora da lista, o mouse não muda a cor de nada.
            Screen.Window.MouseMove(new Point(2, 2));
            Screen.Pump();
            foreach (var group in groups)
            {
                var card = Screen.Find<Border>(b => b.DataContext == group && b.Classes.Contains("card"));
                var area = AreaOf(card);
                var arrow = Contrast.ColorsAt(Screen.Window, PointsIn(new Rect(area.X - 14, area.Center.Y - 5, 10, 10))).Count(c => c == Colors.White);
                Assert.True(IsMarked(card) == (group == shown) && (group == shown ? arrow > 15 : arrow == 0), $"{group.Title}: o cartão {(IsMarked(card) ? "" : "não ")}está azul, e há {arrow} pontos brancos no lugar da seta, com {shown?.Title ?? "nenhum"} ao lado.");
            }
        }

        ToggleButton HeaderOf(GroupViewModel group) => Screen.Find<ToggleButton>(b => b.DataContext == group && b.Classes.Contains("header"));
    }

    [AvaloniaFact(Timeout = 60000)]
    [Triggers("DownloadsView", "Classes.chosen")]
    public async Task So_o_cartao_de_um_mod_marcado_em_Downloads_fica_azul()
    {
        await StartAsync();
        Screen.Window.Height = 1600;
        var downloads = PageOf<DownloadsViewModel>();
        await ShowAsync(downloads);
        downloads.Selected = downloads.Items.Single(i => i.FileName.StartsWith("NOVO", StringComparison.Ordinal));
        Screen.Pump();
        AssertMarked();

        Screen.Click(BoxOf("ROSA_P"));
        AssertMarked("ROSA_P");
        Screen.Click(BoxOf("AZUL_P"));
        AssertMarked("AZUL_P", "ROSA_P");
        Screen.Click(BoxOf("ROSA_P"));
        AssertMarked("AZUL_P");
        Screen.AssertNoBindingErrors();

        void AssertMarked(params string[] names)
        {
            var cards = Screen.All<Border>(b => b.DataContext is DownloadedModItem && b.Classes.Contains("card")).ToList();
            Assert.True(cards.Count >= 3);
            Assert.Equal(names, cards.Where(IsMarked).Select(c => ((DownloadedModItem)c.DataContext!).Name).Order(StringComparer.Ordinal));
        }

        CheckBox BoxOf(string name) => Screen.Find<CheckBox>(c => c.DataContext is DownloadedModItem mod && mod.Name == name);
    }

    /// <summary>Os botões que mostram algo embaixo, como os arquivos de um mod, dizem se aquilo está aberto.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task O_botao_do_que_esta_aberto_fica_azul()
    {
        await StartAsync();
        Screen.Window.Height = 1600;
        var downloads = PageOf<DownloadsViewModel>();
        await ShowAsync(downloads);
        downloads.Selected = downloads.Items.Single(i => i.FileName.StartsWith("LUZ", StringComparison.Ordinal));
        Screen.Pump();
        var mod = downloads.Detail!.Mods.Single();
        Assert.Equal((false, false), Blues());
        mod.IsOpen = true;
        Assert.Equal((true, false), Blues());
        (mod.IsOpen, mod.IsConfigOpen) = (false, true);
        Assert.Equal((false, true), Blues());

        (bool Files, bool Config) Blues()
        {
            Screen.Pump();
            return (IsBlue(mod.FilesHeader), IsBlue(mod.ConfigHeader!));
        }

        bool IsBlue(string text)
        {
            var area = AreaOf(Screen.Find<ToggleButton>(b => b.DataContext == mod && (b.Content as TextBlock)?.Text == text));
            var colors = Contrast.ColorsAt(Screen.Window, [new Point(area.X, area.Center.Y), new Point(area.X + 4, area.Center.Y)]);
            return (colors[0] == Blue, colors[1].B - colors[1].R > 32) switch
            {
                (true, true) => true,
                (false, false) => false,
                _ => throw new InvalidOperationException($"\"{text}\" tem o contorno {colors[0]} e o fundo {colors[1]}."),
            };
        }
    }

    /// <summary>A seta aponta para a direita no que está fechado e para baixo no que está aberto.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task A_seta_do_que_abre_vira_para_baixo()
    {
        await StartAsync();
        (Screen.Window.Width, Screen.Window.Height) = (960, 2000);
        Mods.Selected = Mods.Items.Single(i => i.Mod.Id == Alfa);
        await Screen.WaitAsync();
        var group = Mods.Detail!.Groups.Single(g => g.Group.Changes.Contains(Execution));
        Assert.Equal(">", ArrowOf("header", group));
        group.IsOpen = true;
        Screen.Pump();
        Assert.Equal("v", ArrowOf("header", group));

        // As mudanças, uma a uma, e um nó da árvore.
        Assert.Equal(">", ArrowOf("header", group, last: true));
        group.ShowsChanges = true;
        Screen.Pump();
        Assert.Equal("v", ArrowOf("header", group, last: true));
        var row = Screen.All<ToggleButton>(b => b.Classes.Contains("chevron")).Select(b => (OutlineRow)b.DataContext!).First(r => r.IsOpen);
        Assert.Equal("v", ArrowOf("chevron", row));
        row.IsOpen = false;
        Screen.Pump();
        Assert.Equal(">", ArrowOf("chevron", row));
        // Um que não abre não tem a seta.
        row.IsOpen = true;
        Screen.Pump();
        Assert.Equal(Screen.All<OutlineTextBlock>(t => t.DataContext is OutlineRow { CanOpen: true }).Count(), Screen.All<ToggleButton>(b => b.Classes.Contains("chevron")).Count());
        Assert.NotEmpty(Screen.All<OutlineTextBlock>(t => t.DataContext is OutlineRow { CanOpen: false }));

        string ArrowOf(string kind, object item, bool last = false)
        {
            var buttons = Screen.All<ToggleButton>(b => b.Classes.Contains(kind) && b.DataContext == item).ToList();
            var center = AreaOf((last ? buttons[^1] : buttons[0]).GetVisualDescendants().OfType<PathIcon>().First()).Center;
            var points = PointsIn(new Rect(center.X - 7, center.Y - 7, 14, 14));
            var colors = Contrast.ColorsAt(Screen.Window, points);
            var ink = points.Zip(colors).Where(p => Distance(p.Second, colors[0]) > 60).Select(p => p.First).ToList();
            Assert.True(ink.Count > 5, "Não há seta.");
            var (width, height) = (ink.Max(p => p.X) - ink.Min(p => p.X), ink.Max(p => p.Y) - ink.Min(p => p.Y));
            return height > width ? ">" : height < width ? "v" : "?";
        }
    }

    /// <summary>
    /// As etiquetas de cada linha, com a cor: a azulada informa, a laranja pede atenção, e a cinza é a de algo que não está no jogo. No item
    /// escolhido, que é branco, são as mesmas, em tons escuros. O nome do que não está no jogo também fica apagado, menos no escolhido.
    /// </summary>
    [AvaloniaTheory(Timeout = 60000)]
    [InlineData("Mods",
        "SOLTO_P | não instalado (azul)", "00_DELTA_P | 1 arquivo em comum (azul) | junção (azul)", "AINDA_P, apagado", "ALFA_P | 1 arquivo em comum (azul) | com aviso (laranja)", "GAMA_P, apagado",
        "OMEGA_P | junção (azul)", "SHOW_P, apagado", "TRAJE_P", "ZZ_BETA_P | 1 arquivo em comum (azul) | sem efeito hoje (laranja)")]
    [InlineData("Perfis", "DOIS", "RUIM | não dá para usar agora (laranja)", "AGORA | Em uso (azul)", "UM | falta 1 mod (laranja)")]
    public Task Cada_etiqueta_da_lista_tem_a_cor_do_que_diz(string where, params string[] expected) => AssertTagsAsync(where, expected);

    /// <inheritdoc cref="Cada_etiqueta_da_lista_tem_a_cor_do_que_diz" />
    [AvaloniaFact(Timeout = 60000)]
    [Triggers("DownloadsView", "Classes.attention")]
    public Task Cada_etiqueta_dos_downloads_tem_a_cor_do_que_diz() => AssertTagsAsync(
        "Downloads",
        "LUZ | instalado com outro conteúdo (laranja) | teclas em comum (laranja)", "BETA | instalado (azul)", "ALFA | instalado com outro conteúdo (laranja)", "NOVO | 1 de 3 instalado (azul)",
        "DENTRO | arquivos em comum (laranja)", "RUIM | não deu para ler (laranja)");

    /// <inheritdoc cref="Cada_etiqueta_da_lista_tem_a_cor_do_que_diz" />
    [AvaloniaFact(Timeout = 60000)]
    [Triggers("PackagesView", "Classes.attention", "Classes.off")]
    public Task Cada_etiqueta_dos_pacotes_tem_a_cor_do_que_diz() => AssertTagsAsync(
        "Pacotes",
        "OMEGA_P | Instalado (azul)", "MUDOU_P | Instalado (azul) | há versão mais nova (laranja)", "NOVO_P, apagado | Não instalado (cinza)", "VELHO_P, apagado | Não instalado (cinza) | para outra versão do jogo (laranja)",
        "PAROU_P | Instalação interrompida (laranja)");

    private async Task AssertTagsAsync(string where, params string[] expected)
    {
        await StartAsync();
        Screen.Window.Height = 1600;
        var page = Shell.Pages.Single(p => p.Title == where);
        await ShowAsync(page);
        if (page is ModsViewModel)
        {
            _kit.Loose = Samples.Mod("SOLTO/SOLTO_P", Samples.Effects) with { Enabled = false, EnabledSource = ModPackage.NotInstalled };
            _platform!.PickedMod = "SOLTO.zip";
            Screen.Click(Screen.Button("Abrir arquivo…"));
            await Screen.WaitAsync();
        }

        if (page is PackagesViewModel)
        {
            // Uma instalação que parou no meio e um pacote gerado de novo depois de instalado.
            _kit.Installations.Add(("/r/1", new InstallRecord { Package = "PAROU_P", StartedAt = Samples.Manifest("PAROU_P", PackageKind.Merge, Samples.Build, Alfa).CreatedAt, FinishedAt = null, Disabled = [], Steps = [] }));
            var installed = Samples.Manifest("MUDOU_P", PackageKind.Merge, Samples.Build, Alfa, Beta);
            _kit.Mods.Add(Samples.Mod("MUDOU_P", Samples.Skills));
            _kit.Packages.AddRange([new GeneratedPackage("/saida/MUDOU_P", installed with { CreatedAt = installed.CreatedAt.AddDays(1), Outputs = [new FileRecord("MUDOU_P.utoc", 10, "outro")] }, true, false), new GeneratedPackage("/jogo/~mods/MUDOU_P", installed, true, true)]);
            await page.ReloadCommand.ExecuteAsync(null);
        }
        if (page is ProfilesViewModel)
        {
            await _kit.SaveProfileAsync("AGORA", false, TestContext.Current.CancellationToken);
            AddBrokenProfile();
            await page.ReloadCommand.ExecuteAsync(null);
        }
        Screen.Pump();

        var list = Screen.Find<ListBox>(l => l.Name == "List");
        list.SelectedItem = null;
        await Screen.WaitAsync();
        var plain = Rows<object>().Where(r => r.FindAncestorOfType<ListBox>() == list).Select(r => (r.DataContext, Text: TagsIn(r, isSelected: false))).ToList();
        Assert.True(expected.SequenceEqual(plain.Select(r => r.Text)), string.Join('\n', plain.Select(r => $"\"{r.Text}\",")));
        foreach (var (item, text) in plain)
        {
            list.SelectedItem = item;
            await Screen.WaitAsync();
            Assert.Equal(text.Replace(", apagado", "", StringComparison.Ordinal), TagsIn(Rows<object>().Single(r => r.IsSelected && r.FindAncestorOfType<ListBox>() == list), isSelected: true));
        }
        Screen.AssertNoBindingErrors();

        string TagsIn(ListBoxItem row, bool isSelected)
        {
            var name = NameOf(row);
            var look = isSelected ? InkOf(name) == Color.Parse("#1D2226") ? "" : $", {InkOf(name)}" : InkOf(name) == Color.Parse("#A3ADB4") ? ", apagado" : "";
            return string.Join(" | ", new[] { TextOf(name) + look }.Concat(row.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("tag") && b.IsEffectivelyVisible).Select(t => TagOf(t, isSelected))));
        }
    }

    /// <summary>Um perfil editado à mão, que aponta para fora da pasta dos mods: não dá para usá-lo.</summary>
    private void AddBrokenProfile()
    {
        var folder = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(_kit.Game.Root)!, "perfis");
        System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "RUIM.json"), System.IO.File.ReadAllText(System.IO.Path.Combine(folder, "DOIS.json")).Replace("DOIS", "RUIM", StringComparison.Ordinal).Replace("\"GAMA/", "\"../GAMA/", StringComparison.Ordinal));
    }

    /// <summary>O mesmo no que está aberto ao lado da lista: os mods de uma junção, os de um download e o que um grupo faz.</summary>
    [AvaloniaFact(Timeout = 60000)]
    [Triggers("DownloadsView", "Classes.attention")]
    [Triggers("MergedModsView", "Classes.attention", "Classes.off")]
    public async Task Cada_etiqueta_do_que_esta_aberto_tem_a_cor_do_que_diz()
    {
        await StartAsync();
        Screen.Window.Height = 1600;
        Mods.Selected = Mods.Items.Single(i => i.Mod.Id == Delta);
        await Screen.WaitAsync();
        Assert.Equal(["desligado (cinza)", "ligado (azul)", "não está mais no jogo (laranja)"], Tags(b => b.DataContext is MergedMod));

        Mods.Selected = Mods.Items.Single(i => i.Mod.Id == Alfa);
        await Screen.WaitAsync();
        var group = Mods.Detail!.Groups.First(g => g.Group.Tags.Count > 0);
        group.IsOpen = true;
        Screen.Pump();
        var tags = Tags(b => b.FindAncestorOfType<GroupView>() is not null);
        Assert.NotEmpty(tags);
        Assert.All(tags, t => Assert.EndsWith("(azul)", t));
        // Num grupo desligado, elas ficam apagadas com o resto do texto, também no contorno.
        group.IsOn = false;
        await Screen.WaitAsync();
        Assert.Equal(tags.Select(t => t.Replace("(azul)", "(cinza)", StringComparison.Ordinal)), Tags(b => b.FindAncestorOfType<GroupView>() is not null));

        var downloads = PageOf<DownloadsViewModel>();
        await ShowAsync(downloads);
        foreach (var (start, expected) in new[] { ("NOVO", new[] { "não instalado (azul)", "não instalado (azul)", "instalado (azul)" }), ("ALFA", ["instalado com outro conteúdo (laranja)"]), ("LUZ", ["instalado com outro conteúdo (laranja)"]) })
        {
            downloads.Selected = downloads.Items.Single(i => i.FileName.StartsWith(start, StringComparison.Ordinal));
            Screen.Pump();
            Assert.Equal(expected.Order(StringComparer.Ordinal), Tags(b => b.DataContext is DownloadedModItem).Order(StringComparer.Ordinal));
        }
        Screen.AssertNoBindingErrors();

        List<string> Tags(Func<Border, bool> where) => [.. Screen.All<Border>(b => b.Classes.Contains("tag") && where(b)).Select(t => TagOf(t, isSelected: false))];
    }

    /// <summary>Em laranja, só o número que mais importa. No pacote, o que ele traz; no perfil, quantos mods ficariam ligados.</summary>
    [AvaloniaFact(Timeout = 60000)]
    [Triggers("PackagesView", "Classes.main")]
    public async Task So_o_numero_mais_importante_sai_em_laranja()
    {
        await StartAsync();
        // Um pacote com mudanças em tabelas e arquivos copiados e outro só com os copiados: neles, o que mais importa não é o mesmo.
        var (tables, copied) = (new ManifestAsset(Samples.Skills, AssetOrigin.Patched, [Alfa], 12), new ManifestAsset("/Game/Art/A", AssetOrigin.Copied, [Alfa], 1));
        for (var i = 0; i < _kit.Packages.Count; i++)
        {
            var package = _kit.Packages[i];
            _kit.Packages[i] = package with { Manifest = package.Manifest with { Assets = package.Manifest.Package == "NOVO_P" ? [tables, copied] : [copied] } };
        }
        var packages = PageOf<PackagesViewModel>();
        await ShowAsync(packages);
        await packages.ReloadCommand.ExecuteAsync(null);
        foreach (var (name, expected) in new[] { ("NOVO_P", "12 laranja | 1 branco | 12/09/2025 branco"), ("VELHO_P", "1 laranja | 01/06/2025 branco") })
        {
            packages.Selected = packages.Packages.Single(p => p.Name == name);
            Screen.Pump();
            Assert.Equal(expected, string.Join(" | ", Screen.All<TextBlock>(t => t.DataContext is PackageFigure && t.Classes.Contains("figure")).Select(t => $"{t.Text} {ColorOf(t)}")));
        }

        var profiles = PageOf<ProfilesViewModel>();
        await ShowAsync(profiles);
        profiles.Selected = profiles.Profiles.Single(p => p.Name == "UM");
        Screen.Pump();
        Assert.Equal(["4 branco", "1 laranja"], Screen.All<TextBlock>(t => t.DataContext is ProfileItem && t.Classes.Contains("count")).Select(t => $"{t.Text} {ColorOf(t)}"));

        static string ColorOf(TextBlock text) => InkOf(text) is var ink && ink == Orange ? "laranja" : ink.ToHsv().S < 0.1 ? "branco" : $"{ink}";
    }

    /// <summary>O que avisa, num grupo, só aparece no grupo de que trata, e a linha do efeito só é laranja quando o mod não tem nenhum.</summary>
    [AvaloniaFact(Timeout = 60000)]
    [Triggers("ModDetailView", "Classes.warn")]
    public async Task So_o_que_pede_atencao_num_mod_sai_em_laranja()
    {
        await StartAsync();
        Screen.Window.Height = 1600;
        foreach (var (id, isIdle) in new[] { (Beta, true), (Alfa, false) })
        {
            Mods.Selected = Mods.Items.Single(i => i.Mod.Id == id);
            await Screen.WaitAsync();
            var effect = Screen.Find<TextBlock>(t => t.Text == Mods.Selected!.Effect && t.FindAncestorOfType<ModDetailView>() is not null);
            Assert.True(IsLightOrange(InkOf(effect)) == isIdle, $"\"{effect.Text}\" saiu em {InkOf(effect)}.");
        }

        var groups = Mods.Detail!.Groups;
        Assert.Equal([groups.Single(g => g.Group.Changes.Contains(Parry))], Warned());
        // Desligada a linha nova, a mudança que a cita é desfeita, e o grupo dela diz isso.
        groups.Single(g => g.Group.Changes.Contains(Suit)).IsOn = false;
        await Screen.WaitAsync();
        Assert.Equal(groups.Where(g => g.Group.IsSuspect || g.Undone > 0), Warned());
        Assert.Equal(2, Warned().Count);

        // Entre as mudanças, uma a uma, só a que parece tabela velha tem a linha que diz isso.
        foreach (var (change, isSuspect) in new[] { (Parry, true), (Execution, false) })
        {
            var group = groups.Single(g => g.Group.Changes.Contains(change));
            (group.IsOpen, group.ShowsChanges) = (true, true);
            Screen.Pump();
            var orange = Screen.All<TextBlock>(t => t.DataContext is ChangeViewModel && t.FindAncestorOfType<GroupView>() is not null && Screen.Drawn(t).Any(run => IsLightOrange(run.Color))).Select(TextOf).ToList();
            Assert.Equal(isSuspect ? [((ChangeViewModel)group.Changes.Single()).Suspicion!] : [], orange);
        }
        Screen.AssertNoBindingErrors();

        List<GroupViewModel> Warned() => [.. Screen.All<TextBlock>(t => t.DataContext is GroupViewModel && t.FindAncestorOfType<GroupView>() is null && Screen.Drawn(t).Any(run => IsLightOrange(run.Color))).Select(t => (GroupViewModel)t.DataContext!)];
    }

    /// <summary>
    /// O mesmo em Downloads e em Perfis: só saem em laranja o que o mod disputaria com um que está ligado, os mods que faltam a um perfil
    /// e o que impede de usá-lo.
    /// </summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task So_o_que_pede_atencao_num_download_e_num_perfil_sai_em_laranja()
    {
        await StartAsync();
        Screen.Window.Height = 1600;
        var downloads = PageOf<DownloadsViewModel>();
        await ShowAsync(downloads);
        foreach (var (start, expected) in new Dictionary<string, string[]>
        {
            ["DENTRO"] = ["1 arquivo em comum com o 00_DELTA_P, que está ligado"],
            ["LUZ"] = ["A tecla F9 também é usada pelo OUTRA"],
            ["BETA"] = [],
        })
        {
            downloads.Selected = downloads.Items.Single(i => i.FileName.StartsWith(start, StringComparison.Ordinal));
            Screen.Pump();
            AssertWarned(expected, t => t.DataContext is DownloadedModItem);
        }

        AddBrokenProfile();
        var profiles = PageOf<ProfilesViewModel>();
        await ShowAsync(profiles);
        await profiles.ReloadCommand.ExecuteAsync(null);
        foreach (var (name, expected) in new Dictionary<string, string[]> { ["UM"] = ["Falta 1 mod: SAIU_P."], ["RUIM"] = ["O perfil RUIM aponta para fora de ~mods: ../GAMA/"], ["DOIS"] = [] })
        {
            profiles.Selected = profiles.Profiles.Single(p => p.Name == name);
            Screen.Pump();
            AssertWarned(expected, t => t.DataContext is ProfileItem && t.FindAncestorOfType<ListBoxItem>() is null);
        }

        // Cada texto em laranja começa com o esperado, e não há outro.
        void AssertWarned(string[] expected, Func<TextBlock, bool> where)
        {
            var warned = Screen.All<TextBlock>(t => where(t) && t.FindAncestorOfType<Border>()?.Classes.Contains("tag") != true && Screen.Drawn(t).Any(run => IsLightOrange(run.Color))).Select(TextOf).ToList();
            Assert.True(warned.Count == expected.Length && warned.Zip(expected).All(p => p.First.StartsWith(p.Second, StringComparison.Ordinal)), $"Em laranja: {string.Join("; ", warned)}");
        }
    }

    /// <summary>A palavra ao lado da chave de um mod: as duas estão no mesmo lugar, e só se vê a que vale.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task A_chave_do_mod_diz_se_ele_esta_ligado()
    {
        await StartAsync();
        foreach (var (name, isOn) in new[] { ("ALFA_P", true), ("GAMA_P", false) })
        {
            Mods.Selected = Mods.Items.Single(i => i.Mod.Name == name);
            await Screen.WaitAsync();
            await Task.Delay(200, TestContext.Current.CancellationToken);
            Screen.Pump();
            var words = Screen.Find<ToggleSwitch>(s => s.Name == "Power").GetVisualDescendants().OfType<TextBlock>().ToList();
            var (on, off) = (AreaOf(words.Single(w => w.Text == "Ligado")), AreaOf(words.Single(w => w.Text == "Desligado")));
            Assert.Equal(on.Right, off.Right, 1.0);
            // "Desligado" é mais comprido e começa antes: é ali que as duas se distinguem.
            Assert.Equal((true, !isOn), (HasInk(on), HasInk(off.WithWidth(on.X - off.X - 2))));
        }

        bool HasInk(Rect where) => Contrast.ColorsAt(Screen.Window, PointsIn(where)).Any(c => Contrast.Luminance(c) > 0.7);
    }

    /// <summary>
    /// Em Arquivos em Comum, a contagem de cada conjunto é laranja, clara nos cartões e escura no escolhido. O título de uma parte não é
    /// um cartão: em volta dele só há o fundo.
    /// </summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Os_conjuntos_tem_a_contagem_em_laranja_e_os_titulos_nao_sao_cartoes()
    {
        await StartAsync();
        var shared = PageOf<SharedViewModel>();
        await ShowAsync(shared);
        Assert.True(Rows<SharedGroup>().Count() >= 3 && Rows<SharedHeading>().Any());
        foreach (var row in Rows<SharedGroup>().ToList())
        {
            var ink = InkOf(row.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("number")));
            Assert.True(row.IsSelected ? HueOf(ink) is > 20 and < 40 && Contrast.Luminance(ink) < Contrast.Luminance(Orange) : IsLightOrange(ink), $"A contagem saiu em {ink}, {(row.IsSelected ? "no escolhido" : "fora do escolhido")}.");
        }
        // O halo do escolhido chegaria ao título logo embaixo dele: aqui o escolhido é o último.
        shared.Selected = shared.Groups[^1];
        await Screen.WaitAsync();
        foreach (var row in Rows<object>().Where(r => r.DataContext is SharedGroup or SharedHeading && !r.IsSelected))
        {
            var area = AreaOf(row);
            var colors = Contrast.ColorsAt(Screen.Window, [new Point(area.Right - 12, area.Y - 2), new Point(area.Right - 12, area.Y), new Point(area.Right - 12, area.Y + 3)]);
            Assert.True(colors.Max(c => Distance(c, colors[0])) > 4 == row.DataContext is SharedGroup, $"{row.DataContext}: {string.Join(", ", colors)}");
        }
    }

    /// <summary>
    /// O desenho de Arquivos em Comum: o mod que vale é branco, com um anel, e as linhas dele são cheias, com um brilho azul. Um arquivo tem
    /// o contorno azul. Um mod que não vale é apagado, e as linhas dele, tracejadas. Em laranja fica o que os mods disputam num arquivo.
    /// </summary>
    [AvaloniaFact(Timeout = 60000)]
    [Triggers("DiagramView", "Classes.file", "Classes.loses", "Classes.muted", "Classes.warn", "Classes.wins")]
    public async Task O_desenho_separa_quem_vale_dos_arquivos_e_de_quem_nao_vale()
    {
        await StartAsync();
        var shared = PageOf<SharedViewModel>();
        await ShowAsync(shared);
        shared.Selected = shared.Groups.Single(g => g.CanMerge);
        await Screen.WaitAsync();
        var diagram = shared.Selected!.Diagram;
        Assert.Equal([DiagramLook.Winner, DiagramLook.File, DiagramLook.Loser], diagram.Nodes.Select(n => n.Look));
        var (winner, file, loser) = (IconOf(diagram.Nodes[0]), IconOf(diagram.Nodes[1]), IconOf(diagram.Nodes[2]));

        var (white, dark) = (LookOf(winner).Face, LookOf(winner).Drawing);
        Assert.True(white == Colors.White && Contrast.Luminance(dark) < 0.05, $"O que vale saiu em {white}, com o desenho em {dark}.");
        Assert.True(Distance(LookOf(file).Edge, Blue) <= 12, $"O contorno do arquivo saiu em {LookOf(file).Edge}.");
        var (_, edge, drawing) = LookOf(loser);
        Assert.True(edge.ToHsv().S < 0.2 && Contrast.Luminance(drawing) < 0.5 && Contrast.Luminance(LookOf(file).Drawing) > 0.7, $"O que não vale tem o contorno {edge} e o desenho {drawing}, e o arquivo, o desenho {LookOf(file).Drawing}.");

        // À esquerda de cada um, onde passaria o anel, que só o que vale tem, e o brilho em volta dele.
        Assert.Equal([true, false, false], new[] { winner, file, loser }.Select(HasRing));

        // A linha cheia é igual de ponta a ponta. Na tracejada há falhas, e nenhum ponto é branco.
        var strong = Line(AreaOf(winner).Center, AreaOf(file).Center, AreaOf(winner).Bottom + 12, AreaOf(file).Top - 4);
        Assert.True(strong.All(p => p.Ink == Colors.White && IsGlowing(p.Beside, p.Far)), $"A linha do que vale: {string.Join(", ", strong)}");
        var plate = AreaOf(Screen.Find<ContentPresenter>(p => diagram.Nodes[1].Equals(p.DataContext) && p.GetVisualParent() is DiagramPanel)).Bottom;
        var weak = Line(AreaOf(file).Center, AreaOf(loser).Center, plate + 3, AreaOf(loser).Top - 4);
        var lit = (double)weak.Count(p => Distance(p.Ink, p.Far) > 40) / weak.Count;
        Assert.True(lit is > 0.25 and < 0.85 && weak.TrueForAll(p => p.Ink != Colors.White && !IsGlowing(p.Beside, p.Far)), $"Na linha do que não vale, {lit:0%} está pintado: {string.Join(", ", weak)}");

        // Os nomes e o que há embaixo deles.
        Assert.Equal((Colors.White, Color.Parse("#E8EDF0"), Color.Parse("#A3ADB4")), (InkOf(TitleOf(0)), InkOf(TitleOf(1)), InkOf(TitleOf(2))));
        Assert.True(IsLightOrange(InkOf(NoteOf(1))), $"\"{NoteOf(1).Text}\" saiu em {InkOf(NoteOf(1))}.");
        Assert.Equal(Color.Parse("#A3ADB4"), InkOf(NoteOf(2)));
        Assert.Equal("Vale hoje (laranja)", TagOf(Screen.Find<Border>(b => b.DataContext is DiagramNode && b.Classes.Contains("tag")), isSelected: false));
        shared.Selected = shared.Groups.First(g => g.Diagram.Nodes.All(n => !n.IsDisputed));
        await Screen.WaitAsync();
        Assert.DoesNotContain(Screen.All<TextBlock>(t => t.DataContext is DiagramNode && t.FindAncestorOfType<DiagramView>() is not null && t.FindAncestorOfType<Border>()!.Classes.Contains("plate")), t => IsLightOrange(InkOf(t)));

        HexIcon IconOf(DiagramNode node) => Screen.Find<HexIcon>(h => node.Equals(h.DataContext) && h.FindAncestorOfType<DiagramView>() is not null);

        TextBlock TitleOf(int node) => Screen.Find<TextBlock>(t => diagram.Nodes[node].Equals(t.DataContext) && t.Text == diagram.Nodes[node].Title);

        TextBlock NoteOf(int node) => Screen.Find<TextBlock>(t => diagram.Nodes[node].Equals(t.DataContext) && t.Text == diagram.Nodes[node].Note);

        static bool IsGlowing(Color here, Color far) => here.B - here.R - (far.B - far.R) > 20;

        bool HasRing(HexIcon icon)
        {
            var area = AreaOf(icon);
            var colors = Contrast.ColorsAt(Screen.Window, PointsIn(new Rect(area.X - 12, area.Center.Y, 12, 1)));
            return (colors.Contains(Colors.White), colors.Any(c => c != Colors.White && IsGlowing(c, colors[0]))) switch
            {
                (true, true) => true,
                (false, false) => false,
                _ => throw new InvalidOperationException($"À esquerda de {icon.DataContext}: {string.Join(", ", colors)}"),
            };
        }

        // De cada altura, a linha, o que está encostado nela e o que está longe dela.
        List<(Color Ink, Color Beside, Color Far)> Line(Point from, Point to, double top, double bottom)
        {
            Assert.True(bottom - top > 15, $"Só há {bottom - top} pontos de linha.");
            var length = Math.Sqrt(Math.Pow(to.X - from.X, 2) + Math.Pow(to.Y - from.Y, 2));
            var side = new Vector((to.Y - from.Y) / length, (from.X - to.X) / length);
            var places = Enumerable.Range(0, (int)(bottom - top)).Select(y => top + y).Select(y => new Point(from.X + ((to.X - from.X) * (y - from.Y) / (to.Y - from.Y)), y)).ToList();
            var colors = new[] { 0.0, 2.5, 14.0 }.Select(d => Contrast.ColorsAt(Screen.Window, places.Select(p => p + (side * d)))).ToList();
            return [.. places.Select((_, i) => (colors[0][i], colors[1][i], colors[2][i]))];
        }
    }

    private IEnumerable<ListBoxItem> Rows<T>() => Screen.All<ListBoxItem>(i => i.DataContext is T);

    /// <summary>O primeiro texto de uma linha que não é um número, nem o que está escrito embaixo dele.</summary>
    private static TextBlock NameOf(ListBoxItem row) => row.GetVisualDescendants().OfType<TextBlock>().First(t => !t.Classes.Contains("muted") && !t.Classes.Contains("number"));

    /// <summary>A cor em que um texto de uma cor só saiu.</summary>
    private static Color InkOf(TextBlock text) => Assert.Single(Screen.Drawn(text).Select(run => run.Color).Distinct());

    /// <summary>O fundo de um hexágono, o contorno e o desenho de dentro, que é o ponto mais diferente do fundo.</summary>
    private (Color Face, Color Edge, Color Drawing) LookOf(HexIcon icon)
    {
        var area = AreaOf(icon);
        var scale = area.Width / 34;
        // O desenho não passa de 9,5 pontos do meio, e a ponta de cima do hexágono fica a 15.
        var face = Contrast.ColorsAt(Screen.Window, [new Point(area.Center.X, area.Center.Y - (12 * scale))]).Single();
        return (face, Farthest(new Rect(area.Center.X - (15 * scale), area.Center.Y - 3, 3 * scale, 6)), Farthest(new Rect(area.Center.X - (9 * scale), area.Center.Y - (9 * scale), 18 * scale, 18 * scale)));

        Color Farthest(Rect where) => Contrast.ColorsAt(Screen.Window, PointsIn(where)).MaxBy(c => Distance(c, face));
    }

    /// <summary>O cartão é azul e tem o contorno azul. Um sem o outro não é nem uma coisa nem outra.</summary>
    private bool IsMarked(Border card)
    {
        var area = AreaOf(card);
        var colors = Contrast.ColorsAt(Screen.Window, [new Point(area.X, area.Center.Y), new Point(area.X + 5, area.Center.Y)]);
        return (Distance(colors[0], Blue) <= 2, colors[1].B - colors[1].R > 35) switch
        {
            (true, true) => true,
            (false, false) => false,
            _ => throw new InvalidOperationException($"O cartão tem o contorno {colors[0]} e o fundo {colors[1]}."),
        };
    }

    /// <summary>O texto de uma etiqueta e a cor dela, a mesma no que está escrito e no contorno.</summary>
    private string TagOf(Border tag, bool isSelected)
    {
        var text = tag.GetVisualDescendants().OfType<TextBlock>().Single();
        var (area, ink) = (AreaOf(tag), InkOf(text));
        var colors = Contrast.ColorsAt(Screen.Window, [new Point(area.X, area.Center.Y), new Point(area.X + 3, area.Center.Y)]);
        // O contorno é translúcido: conta o que ele soma ao fundo, ou tira dele.
        var warmth = colors[0].R - colors[0].B - (colors[1].R - colors[1].B);
        var edge = warmth > 20 ? "laranja" : warmth < -20 ? "azul" : "cinza";
        var color = ink.ToHsv().S < 0.2 ? "cinza" : HueOf(ink) is > 20 and < 40 ? "laranja" : HueOf(ink) is > 200 and < 220 ? "azul" : $"{ink}";
        Assert.True(edge == color, $"\"{TextOf(text)}\" está em {color}, {ink}, com o contorno em {edge}, {colors[0]} em cima de {colors[1]}.");
        Assert.True(Contrast.Luminance(ink) > 0.4 == !isSelected, $"\"{TextOf(text)}\" está em {ink}.");
        return $"{TextOf(text)} ({color})";
    }
}

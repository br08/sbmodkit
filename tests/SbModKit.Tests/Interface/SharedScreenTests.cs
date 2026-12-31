using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using SbModKit.App.ViewModels;
using SbModKit.App.Views;
using SbModKit.Core.Domain;
using SbModKit.Merge;
using SbModKit.Workspace;

namespace SbModKit.Tests.Interface;

/// <summary>A tela de arquivos em comum com mods de LogicMods, que só podem ser comparados pelo conteúdo.</summary>
public class SharedScreenTests
{
    private const string Herald = "Herald of Goddess/Herald_of_Goddess_P";
    private const string Sprint = "LogicMods/Quick Sprint - 2.5 seconds/QuickSprintAnywhere";
    private const string OldHair = "Hair Fix/Stuck_Hair_Fixer_Old_P";
    private const string Hair = "LogicMods/Stuck_Hair_Fixer/Stuck_Hair_Fixer_P";
    private const string HairActor = "/Game/Mods/Stuck_Hair_Fixer_P/ModActor";
    private const string Aio = "AiO/Eve-All-in-One-Mod_P";
    private const string Med = "MED/Modified Execution Damage_P";

    private static readonly string[] Sprinting = ["/Game/Mods/QuickSprintAnywhere/ModActor", "/Game/Mods/QuickSprintAnywhere/ModSound", "/Game/Mods/QuickSprintAnywhere/ModUI"];

    [AvaloniaFact]
    public async Task Mod_de_LogicMods_e_comparado_pelo_conteudo_e_nao_se_junta()
    {
        var kit = new FakeKit();
        var herald = Blueprints(Samples.Mod(Herald), Sprinting);
        var sprint = Blueprints(Samples.Mod(Sprint), Sprinting) with { Kind = ModKind.LogicMod };
        var oldHair = Blueprints(Samples.Mod(OldHair), [HairActor]);
        var hair = Blueprints(Samples.Mod(Hair), [HairActor]) with { Kind = ModKind.LogicMod };
        var aio = Samples.Mod(Aio, Samples.Skills);
        var med = Samples.Mod(Med, Samples.Skills);
        kit.Mods.AddRange([herald, sprint, oldHair, hair, aio, med]);
        var parry = Samples.Set(Samples.Skills, "P_Eve_Parry", "CalculationValue", -1, -2);
        kit.Shared = new ConflictReport(
            [.. kit.Mods],
            [
                .. Sprinting.Select(b => new SharedAsset(b, [Herald, Sprint], ContentComparer.OutcomeOf(b, inGame: false, [(Herald, "h-" + b), (Sprint, "h-" + b)]))),
                new SharedAsset(HairActor, [OldHair, Hair], ContentComparer.OutcomeOf(HairActor, inGame: false, [(OldHair, "antigo"), (Hair, "novo")])),
                new SharedAsset(Samples.Skills, [Aio, Med], new MergeOutcome([], [Samples.Conflict(parry, Aio, parry with { Value = Samples.Node(-6) }, Med)])),
            ]);
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        using var screen = new Screen(shell);
        await shell.StartAsync();
        screen.Pump();

        // A lista de mods conta os arquivos em comum pela mesma regra.
        var mods = Assert.IsType<ModsViewModel>(shell.Page);
        mods.Tab = 1;
        Assert.Equal(3, mods.Items.Single(i => i.Mod.Id == Sprint).SharedFiles);
        Assert.Equal(1, mods.Items.Single(i => i.Mod.Id == Hair).SharedFiles);

        screen.Click(screen.Find<TabStripItem>(i => i.DataContext is SharedViewModel));
        var shared = Assert.IsType<SharedViewModel>(shell.Page);
        Assert.Equal(3, shared.Groups.Count);

        var same = shared.Groups.Single(g => g.Title == "Herald_of_Goddess_P × QuickSprintAnywhere (LogicMods)");
        Assert.False(same.CanMerge);
        Assert.Equal("Trazem exatamente o mesmo conteúdo: hoje tanto faz qual deles vale. Se você trocar o QuickSprintAnywhere por outra versão, a cópia do Herald_of_Goddess_P continua valendo.", same.Verdict);
        Assert.NotNull(same.Note);
        // Sem _P no fim do nome, o de LogicMods perde, embora a pasta dele venha antes (teste 11).
        Assert.Null(same.Doubt);
        Assert.All(same.Files, f => Assert.Equal("idêntico nos mods", f.Summary));

        var different = shared.Groups.Single(g => g.Title == "Stuck_Hair_Fixer_Old_P × Stuck_Hair_Fixer_P (LogicMods)");
        Assert.False(different.CanMerge);
        Assert.Equal("Hoje aparece a versão do Stuck_Hair_Fixer_P. Para usar a do Stuck_Hair_Fixer_Old_P, desligue o Stuck_Hair_Fixer_P.", different.Verdict);
        Assert.Equal("cada um tem a sua versão do arquivo", Assert.Single(different.Files).Summary);

        // Só o cartão dos mods que dá para juntar tem o botão, e só ele não tem a nota.
        var tables = shared.Groups.Single(g => g.CanMerge);
        Assert.Null(tables.Note);
        Assert.Equal("Hoje só o Eve-All-in-One-Mod_P tem efeito nestes arquivos. Dá para juntar decidindo 1 conflito.", tables.Verdict);
        Assert.Null(tables.Doubt);
        // O que a frase manda desligar é de LogicMods, e nos outros dois cartões ela não manda desligar nada.
        Assert.DoesNotContain(shared.Groups, g => g.CanTurnOff);
        var visible = screen.All<Button>(b => b.Content is "Juntar estes mods").Where(b => b.IsEffectivelyVisible).ToList();
        Assert.Same(tables, Assert.Single(visible).DataContext);
        screen.Find<TextBlock>(t => t.DataContext == tables && t.Text == "Dá para juntar");
        screen.Save("2-arquivos-em-comum-logicmods");

        shared.Selected = same;
        screen.Pump();
        screen.Find<TextBlock>(t => t.DataContext == same && t.Text == "O conteúdo é o mesmo");
        Assert.Equal(["Vale hoje | Herald_of_Goddess_P", "ModActor | idêntico", "ModSound | idêntico", "ModUI | idêntico", "QuickSprintAnywhere (LogicMods) | não vale"], Drawing(screen));
        // A frase e a nota estão na janela, e não há o que desligar.
        foreach (var text in new[] { same.Verdict, same.Note }) screen.Find<TextBlock>(t => t.DataContext == same && t.Text == text);
        Assert.Empty(screen.All<TextBlock>(t => t.Text?.StartsWith("Desligar o ", StringComparison.Ordinal) == true));
        screen.AssertNoBindingErrors();
    }

    [AvaloniaFact]
    public async Task Diz_qual_mod_vale_hoje_pela_ordem_alfabetica()
    {
        const string mesh = "/Game/Art/Character/PC/CH_P_EVE_25/CH_P_EVE_25";
        const string sound = "/Game/Sound/Eve/Voice";
        var kit = new FakeKit();
        var first = Blueprints(Samples.Mod("1_SBPRX/Suit_P"), [mesh]);
        var cape = Blueprints(Samples.Mod("Suit Cape Removal/Suit(Type2)_P"), [mesh]);
        var voiceA = Blueprints(Samples.Mod("Voice/VoiceA_P"), [sound]);
        var voiceB = Blueprints(Samples.Mod("Voice/VoiceB_P"), [sound]);
        var g = Blueprints(Samples.Mod("MR09/MR09G_P"), ["/Game/Art/X"]);
        var gr = Blueprints(Samples.Mod("MR09/MR09GR_P"), ["/Game/Art/X"]);
        var i = Blueprints(Samples.Mod("Eva/イ_P"), ["/Game/Art/Y"]);
        var vu = Blueprints(Samples.Mod("Eva/ヴ_P"), ["/Game/Art/Y"]);
        kit.Mods.AddRange([first, cape, voiceA, voiceB, g, gr, i, vu]);
        kit.Shared = new ConflictReport(
            [.. kit.Mods],
            [
                new SharedAsset(mesh, [first.Id, cape.Id], ContentComparer.OutcomeOf(mesh, inGame: true, [(first.Id, "a"), (cape.Id, "b")])),
                new SharedAsset(sound, [voiceA.Id, voiceB.Id], ContentComparer.OutcomeOf(sound, inGame: true, [(voiceA.Id, "igual"), (voiceB.Id, "igual")])),
                new SharedAsset("/Game/Art/X", [g.Id, gr.Id], ContentComparer.OutcomeOf("/Game/Art/X", inGame: true, [(g.Id, "a"), (gr.Id, "b")])),
                new SharedAsset("/Game/Art/Y", [i.Id, vu.Id], ContentComparer.OutcomeOf("/Game/Art/Y", inGame: true, [(i.Id, "a"), (vu.Id, "b")])),
            ]);
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        await shell.StartAsync();
        var shared = shell.Pages.OfType<SharedViewModel>().Single();
        shell.Page = shared;
        await shared.ShowAsync();

        Assert.Equal("Hoje aparece a versão do Suit_P. Para usar a do Suit(Type2)_P, desligue o Suit_P.", shared.Groups.Single(x => x.Title.StartsWith("Suit_P")).Verdict);
        Assert.Equal("Trazem exatamente o mesmo conteúdo: hoje tanto faz qual deles vale. Se você trocar o VoiceB_P por outra versão, a cópia do VoiceA_P continua valendo.", shared.Groups.Single(x => x.Title.StartsWith("VoiceA_P")).Verdict);
        // O _ vem antes das letras, como o teste 11 mostrou no jogo.
        Assert.Equal("Hoje aparece a versão do MR09G_P. Para usar a do MR09GR_P, desligue o MR09G_P.", shared.Groups.Single(x => x.Title.StartsWith("MR09G_P")).Verdict);
        var unsure = shared.Groups.Single(x => x.Title.StartsWith("イ_P"));
        Assert.Equal("Só a versão de um deles aparece no jogo. Para escolher qual, desligue o outro.", unsure.Verdict);
        Assert.StartsWith("Não dá para saber qual deles vale hoje: os nomes diferem num caractere", unsure.Doubt);

        // Há um botão para o que a frase manda fazer, e só quando ela diz qual mod desligar.
        Assert.Equal(["Desligar o Suit_P…", "Desligar o MR09G_P…"], shared.Groups.Where(x => x.CanTurnOff).Select(x => x.TurnOffText).OrderDescending());
        Assert.False(unsure.TurnOffCommand.CanExecute(null));
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task O_desenho_mostra_quem_vale()
    {
        const string ribbon = "/Game/Art/2B/Ribbon_Inst";
        const string small = "/Game/Art/2B/Ribbon_Small_Inst";
        string[] ids = ["2B/HideRibbon_P", "2B/HideSkirt_P", "2B/Materials_P"];
        var kit = new FakeKit();
        kit.Mods.AddRange(ids.Select(id => Blueprints(Samples.Mod(id), [ribbon, small])));
        kit.Shared = new ConflictReport(
            [.. kit.Mods],
            [
                new SharedAsset(ribbon, ids, ContentComparer.OutcomeOf(ribbon, inGame: true, [.. ids.Select(id => (id, "de " + id))])),
                new SharedAsset(small, ids, ContentComparer.OutcomeOf(small, inGame: true, [.. ids.Select(id => (id, "igual"))])),
            ]);
        var (screen, shared) = await OpenAsync(kit);
        using var _ = screen;

        // Já aberto no primeiro conjunto, sem precisar escolher.
        var group = Assert.Single(shared.Groups);
        Assert.Same(group, shared.Selected);
        Assert.Equal(["Vale hoje | HideRibbon_P", "Ribbon_Inst | cada um tem a sua", "Ribbon_Small_Inst | idêntico", "HideSkirt_P | não vale", "Materials_P | não vale"], Drawing(screen));
        screen.Find<TextBlock>(t => t.DataContext == group && t.Text == "Só um deles aparece no jogo");
        // Uma parte só, que não é a de uma página: a lista não tem título.
        Assert.Equal([group], shared.Rows);
        Assert.Equal([("Ribbon_Inst", true), ("Ribbon_Small_Inst", false)], OrangeNotes(screen));

        // De cima para baixo: o que vale hoje, os arquivos e os que não valem.
        var (top, files, bottom) = (HexOf("HideRibbon_P"), new[] { HexOf("Ribbon_Inst"), HexOf("Ribbon_Small_Inst") }, new[] { HexOf("HideSkirt_P"), HexOf("Materials_P") });
        Assert.True(files.All(f => f.Top > top.Bottom && bottom.All(b => b.Top > f.Bottom)), $"{top}, {string.Join(", ", files)}, {string.Join(", ", bottom)}");
        Assert.Equal(files[0].Top, files[1].Top, 1.0);
        Assert.Equal(bottom[0].Top, bottom[1].Top, 1.0);

        screen.Save("2c-arquivos-em-comum-desenho");
        // Só as linhas do que vale são cheias, e chegam aos dois arquivos.
        Assert.Equal([("HideRibbon_P", "Ribbon_Inst"), ("HideRibbon_P", "Ribbon_Small_Inst")], group.Diagram.Links.Where(l => l.IsStrong).Select(l => (l.From.Title, l.To.Title)));
        Assert.Equal(
            [("HideSkirt_P", "Ribbon_Inst"), ("HideSkirt_P", "Ribbon_Small_Inst"), ("Materials_P", "Ribbon_Inst"), ("Materials_P", "Ribbon_Small_Inst")],
            group.Diagram.Links.Where(l => !l.IsStrong).Select(l => (l.From.Title, l.To.Title)));
        foreach (var file in files)
        {
            var middle = Contrast.ColorsAt(screen.Window, [new Point((top.Center.X + file.Center.X) / 2, (top.Center.Y + file.Center.Y) / 2)]).Single();
            Assert.True(Contrast.Luminance(middle) > 0.8, $"No meio do caminho até {file}, a cor é {middle}.");
        }

        // Ao lado do desenho, o que acontece ao desligar o que vale.
        var next = screen.Find<Border>(b => b.DataContext is DiagramNode node && node == group.Next && b.Classes.Contains("card"));
        Assert.Equal("HideSkirt_P | passa a valer nos 2 arquivos", TextsIn(next));
        var drawing = AreaOf(screen.Find<DiagramPanel>());
        Assert.All(new Control[] { next, screen.Find<TextBlock>(t => t.Text == "Se você desligar este mod") }, c => Assert.True(AreaOf(c).X >= drawing.Right && AreaOf(c).Y < drawing.Bottom, $"{AreaOf(c)} não está ao lado do desenho, em {drawing}."));
        var button = screen.Find<TextBlock>(t => t.Text == "Desligar o HideRibbon_P…");
        Assert.True(AreaOf(next).Bottom <= AreaOf(button).Top, $"{AreaOf(next)} não está em cima do botão, em {AreaOf(button)}.");
        screen.Find<TextBlock>(t => t.Text == "Nada é apagado: dá para ligá-lo de novo em Mods.");
        screen.Find<TextBlock>(t => t.Text == "Mods com arquivos em comum");
        screen.Save("2c-arquivos-em-comum-desenho");
        screen.Window.Width = 960;
        screen.Window.Height = 600;
        screen.Save("2d-arquivos-em-comum-estreita");
        var (words, below) = (AreaOf(screen.Find<StackPanel>(s => s.Name == "Words")), AreaOf(screen.Find<DiagramPanel>()));
        Assert.True(words.Bottom <= below.Top && words.X < below.Right && below.X < words.Right, $"O texto, em {words}, não está em cima do desenho, em {below}.");
        var room = AreaOf(screen.Find<ScrollViewer>(s => s.Name == "Scroll"));
        Assert.All(screen.All<HexIcon>(h => h.DataContext is DiagramNode), h => Assert.InRange(AreaOf(h).Center.X, room.X, room.Right));
        screen.AssertNoBindingErrors();

        Rect HexOf(string title) => AreaOf(screen.Find<HexIcon>(h => h.DataContext is DiagramNode node && node.Title == title));

        Rect AreaOf(Control control) => new Rect(control.Bounds.Size).TransformToAABB(control.TransformToVisual(screen.Window)!.Value);
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task O_que_nao_cabe_no_desenho_vira_uma_contagem()
    {
        var ids = Enumerable.Range(1, 9).Select(i => $"Mod{i}/Mod{i}_P").ToArray();
        var paths = Enumerable.Range(1, 8).Select(i => $"/Game/Art/Arquivo{i}").ToArray();
        var kit = new FakeKit();
        kit.Mods.AddRange(ids.Select(id => Blueprints(Samples.Mod(id), paths)));
        kit.Shared = new ConflictReport([.. kit.Mods], [.. paths.Select(p => new SharedAsset(p, ids, ContentComparer.OutcomeOf(p, inGame: true, [.. ids.Select(id => (id, id))])))]);
        var (screen, shared) = await OpenAsync(kit);
        using var _ = screen;

        // Seis de cada, contando o mod que vale, no alto.
        var nodes = shared.Selected!.Diagram.Nodes;
        Assert.Equal(["Mod1_P"], nodes.Where(n => n.Row == 0).Select(n => n.Title));
        Assert.Equal(["Arquivo1", "Arquivo2", "Arquivo3", "Arquivo4", "Arquivo5", "Arquivo6", "e mais 2 arquivos"], nodes.Where(n => n.Row == 1).Select(n => n.Title));
        Assert.Equal(["Mod2_P", "Mod3_P", "Mod4_P", "Mod5_P", "Mod6_P", "e mais 3 mods"], nodes.Where(n => n.Row == 2).Select(n => n.Title));
        Assert.All(nodes, n => screen.Find<TextBlock>(t => n.Equals(t.DataContext) && t.Text == n.Title));
        // As contagens são só texto, sem um hexágono.
        Assert.Equal(nodes.Count - 2, screen.All<HexIcon>(h => h.DataContext is DiagramNode && h.FindAncestorOfType<DiagramView>() is not null).Count());

        // Nada fica em cima de nada. Os pares são pela posição na lista: duas peças no mesmo lugar têm áreas iguais.
        var pieces = screen.All<ContentPresenter>(p => p.DataContext is DiagramNode && p.GetVisualParent() is DiagramPanel).Select(p => (((DiagramNode)p.DataContext!).Title, p.Bounds)).ToList();
        Assert.Equal(nodes.Count, pieces.Count);
        Assert.Empty(pieces.SelectMany((a, i) => pieces.Skip(i + 1).Where(b => a.Bounds.Intersects(b.Bounds)).Select(b => $"{a.Title}, em {a.Bounds}, fica em cima de {b.Title}, em {b.Bounds}")));
        screen.Save("2e-arquivos-em-comum-muitos");
        screen.AssertNoBindingErrors();
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task Sem_o_conteudo_para_comparar_o_desenho_diz_isso()
    {
        string[] ids = ["Voz/A_P", "Voz/B_P"];
        var kit = new FakeKit();
        kit.Mods.AddRange(ids.Select(id => Blueprints(Samples.Mod(id), ["/Game/Sound/Voz"])));
        kit.Shared = new ConflictReport([.. kit.Mods], [new SharedAsset("/Game/Sound/Voz", ids, ContentComparer.OutcomeOf("/Game/Sound/Voz", inGame: true, [(ids[0], "a"), (ids[1], null)]))]);
        var (screen, _) = await OpenAsync(kit);
        using var window = screen;

        Assert.Equal(["Vale hoje | A_P", "Voz | não deu para comparar", "B_P | não vale"], Drawing(screen));
        screen.Find<TextBlock>(t => t.Text == "não deu para comparar o conteúdo");
        Assert.Equal([("Voz", true)], OrangeNotes(screen));
        screen.AssertNoBindingErrors();
    }

    /// <summary>Sem saber qual vale, nenhum fica no alto, e nenhuma linha é cheia.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Sem_saber_quem_vale_o_desenho_nao_escolhe_um()
    {
        string[] ids = ["Eva/イ_P", "Eva/ヴ_P"];
        var kit = new FakeKit();
        kit.Mods.AddRange(ids.Select(id => Blueprints(Samples.Mod(id), ["/Game/Art/Y"])));
        kit.Shared = new ConflictReport([.. kit.Mods], [new SharedAsset("/Game/Art/Y", ids, ContentComparer.OutcomeOf("/Game/Art/Y", inGame: true, [(ids[0], "a"), (ids[1], "b")]))]);
        var (screen, shared) = await OpenAsync(kit);
        using var _ = screen;

        var group = shared.Selected!;
        Assert.Equal(["Y | cada um tem a sua", "イ_P | não dá para saber", "ヴ_P | não dá para saber"], Drawing(screen));
        Assert.Equal([1, 2, 2], group.Diagram.Nodes.Select(n => n.Row));
        var (file, mods) = (screen.AreaOf(screen.Find<HexIcon>(h => h.DataContext is DiagramNode { Row: 1 })), screen.All<HexIcon>(h => h.DataContext is DiagramNode { Row: 2 }).Select(screen.AreaOf).ToList());
        Assert.Equal(2, mods.Count);
        Assert.All(mods, m => Assert.True(m.Top > file.Bottom && m.Top == mods[0].Top, $"{file}, {string.Join(", ", mods)}"));
        Assert.DoesNotContain(group.Diagram.Links, l => l.IsStrong);
        Assert.Null(group.Next);
        // Embaixo da frase, por que não dá para saber. Na lista, o nome de um deles.
        var (verdict, doubt) = (screen.Find<TextBlock>(t => t.Text == group.Verdict), screen.Find<TextBlock>(t => t.Text?.StartsWith("Não dá para saber qual deles vale hoje: os nomes diferem num caractere", StringComparison.Ordinal) == true));
        Assert.True(screen.AreaOf(doubt).Top >= screen.AreaOf(verdict).Bottom, $"{screen.AreaOf(doubt)} não está embaixo de {screen.AreaOf(verdict)}.");
        Assert.Contains(group.Name, new[] { "イ_P", "ヴ_P" });
        Assert.Empty(screen.All<TextBlock>(t => t.Text?.StartsWith("Desligar o ", StringComparison.Ordinal) == true));
        Assert.Empty(screen.All<TextBlock>(t => t.Text is "Vale hoje" or "não vale" or "Se você desligar este mod"));
        screen.AssertNoBindingErrors();
    }

    /// <summary>Os da mesma página do Nexus ficam juntos, com o nome dela; antes de todos, os que dá para juntar.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task A_lista_junta_os_conjuntos_da_mesma_pagina()
    {
        var kit = new FakeKit();
        kit.Mods.AddRange([Of("2B/Leotard_P", "YoRHa"), Of("2B/Ribbon_P", "YoRHa"), Of("2B/Skirt_P", "YoRHa"), Of("Dress/Dress_P", "Dress"), Of("Dress/Gloves_P", "Dress"), Samples.Mod(Aio, Samples.Skills), Samples.Mod(Med, Samples.Skills)]);
        var parry = Samples.Set(Samples.Skills, "P_Eve_Parry", "CalculationValue", -1, -2);
        kit.Shared = new ConflictReport(
            [.. kit.Mods],
            [
                Asset("/Game/Art/A", "2B/Leotard_P", "Dress/Dress_P"), Asset("/Game/Art/B", "2B/Leotard_P", "2B/Ribbon_P"), Asset("/Game/Art/C", "2B/Ribbon_P", "2B/Skirt_P"),
                Asset("/Game/Art/D", "Dress/Dress_P", "Dress/Gloves_P"),
                new SharedAsset(Samples.Skills, [Aio, Med], new MergeOutcome([], [Samples.Conflict(parry, Aio, parry with { Value = Samples.Node(-6) }, Med)])),
            ]);
        var (screen, shared) = await OpenAsync(kit);
        using var _ = screen;

        var list = screen.Find<ListBox>(l => l.DataContext == shared);
        Assert.Equal(
            [
                "Dá para juntar", "Eve-All-in-One-Mod_P | × Modified Execution Damage_P | 1", "YoRHa", "Leotard_P | × Ribbon_P | 1", "Ribbon_P | × Skirt_P | 1", "Dress",
                "Dress_P | × Gloves_P | 1", "Outros conjuntos",
                "YoRHa (Leotard_P) | × Dress (Dress_P) | 1",
            ],
            shared.Rows.Select(r => TextsIn(list.ContainerFromItem(r)!)));
        Assert.Same(shared.Rows[1], shared.Selected);
        screen.Button("Juntar estes mods");

        // Um título não se escolhe, e as setas passam por cima dele.
        Assert.All(shared.Rows, r => Assert.Equal(r is SharedGroup, list.ContainerFromItem(r)!.IsEnabled));
        list.ContainerFromItem(shared.Selected!)!.Focus();
        screen.Window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
        screen.Pump();
        Assert.Equal("Leotard_P", shared.Selected!.Name);

        // Lido de novo, o mesmo conjunto continua escolhido.
        await shared.ReloadCommand.ExecuteAsync(null);
        Assert.Equal("Leotard_P", shared.Selected!.Name);
        screen.Save("2f-arquivos-em-comum-paginas");
        screen.AssertNoBindingErrors();

        ModPackage Of(string id, string page) => Blueprints(Samples.Costume(id), ["/Game/Art/A", "/Game/Art/B", "/Game/Art/C", "/Game/Art/D"]) with { Archive = new SourceArchive(page + ".zip", null, 7) { PageName = page } };

        SharedAsset Asset(string path, params string[] mods) => new(path, mods, ContentComparer.OutcomeOf(path, inGame: true, [.. mods.Select(m => (m, m))]));
    }

    /// <summary>Uma parte só, mas de uma página do Nexus: o nome dela aparece, porque diz de onde os mods vieram.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Uma_parte_so_tem_titulo_se_e_a_de_uma_pagina()
    {
        string[] ids = ["2B/Leotard_P", "2B/Ribbon_P"];
        var kit = new FakeKit();
        kit.Mods.AddRange(ids.Select(id => Blueprints(Samples.Costume(id), ["/Game/Art/A"]) with { Archive = new SourceArchive("YoRHa.zip", null, 7) { PageName = "YoRHa" } }));
        kit.Shared = new ConflictReport([.. kit.Mods], [new SharedAsset("/Game/Art/A", ids, ContentComparer.OutcomeOf("/Game/Art/A", inGame: true, [.. ids.Select(id => (id, id))]))]);
        var (screen, shared) = await OpenAsync(kit);
        using var _ = screen;

        var list = screen.Find<ListBox>(l => l.DataContext == shared);
        Assert.Equal(["YoRHa", "Leotard_P | × Ribbon_P | 1"], shared.Rows.Select(r => TextsIn(list.ContainerFromItem(r)!)));
        screen.AssertNoBindingErrors();
    }

    /// <summary>Os mods saem na ordem da lista: o que vale primeiro, embora ele não seja o primeiro do conjunto. Os títulos das partes também têm nome.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task O_leitor_de_tela_diz_os_mods_de_cada_conjunto()
    {
        string[] ids = ["2B/Ribbon_P", "2B/Leotard_P"];
        var kit = new FakeKit();
        kit.Mods.AddRange(ids.Select(id => Blueprints(Samples.Costume(id), ["/Game/Art/A"]) with { Archive = new SourceArchive("YoRHa.zip", null, 7) { PageName = "YoRHa" } }));
        kit.Shared = new ConflictReport([.. kit.Mods], [new SharedAsset("/Game/Art/A", ids, ContentComparer.OutcomeOf("/Game/Art/A", inGame: true, [.. ids.Select(id => (id, id))]))]);
        var (screen, shared) = await OpenAsync(kit);
        using var _ = screen;

        Assert.StartsWith("YoRHa (Ribbon_P)", shared.Selected!.Title, StringComparison.Ordinal);
        Assert.Equal(["YoRHa", "Leotard_P × Ribbon_P"], screen.SpokenIn(shared));
        screen.AssertNoBindingErrors();
    }

    /// <summary>Os mods mudam linhas diferentes da mesma tabela: a frase diz que não há o que decidir.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Sem_conflitos_a_frase_diz_que_da_para_juntar_assim_mesmo()
    {
        var kit = new FakeKit();
        kit.Mods.AddRange([Samples.Mod(Aio, Samples.Skills), Samples.Mod(Med, Samples.Skills)]);
        var (parry, damage) = (Samples.Set(Samples.Skills, "P_Eve_Parry", "CalculationValue", -1, -2), Samples.Set(Samples.Skills, "P_Eve_Execution", "Damage", 100, 150));
        kit.Shared = new ConflictReport([.. kit.Mods], [new SharedAsset(Samples.Skills, [Aio, Med], new MergeOutcome([new MergedChange(parry, [Aio]), new MergedChange(damage, [Med])], []))]);
        var (screen, shared) = await OpenAsync(kit);
        using var _ = screen;

        Assert.Equal(("Dá para juntar", "Hoje só o Eve-All-in-One-Mod_P tem efeito nestes arquivos. Dá para juntar sem nenhum conflito."), (shared.Selected!.Headline, shared.Selected.Verdict));
        screen.Find<TextBlock>(t => t.Text == shared.Selected.Verdict);
        screen.Button("Juntar estes mods");
        Assert.Equal([("SkillResultTable", false)], OrangeNotes(screen));
        screen.AssertNoBindingErrors();
    }

    /// <summary>De cada arquivo do desenho, se o que está escrito embaixo do nome dele saiu em laranja.</summary>
    private static IEnumerable<(string File, bool IsOrange)> OrangeNotes(Screen screen) =>
        screen.All<TextBlock>(t => t.DataContext is DiagramNode { Row: 1 } node && t.Text == node.Note && t.FindAncestorOfType<DiagramView>() is not null)
            .Select(t => (((DiagramNode)t.DataContext!).Title, Screen.Drawn(t).All(run => run.Color.ToHsv() is { H: > 20 and < 40, S: > 0.3 })));

    /// <summary>O que está escrito em cada peça do desenho, na ordem dele.</summary>
    private static IEnumerable<string> Drawing(Screen screen) => screen.All<ContentPresenter>(p => p.DataContext is DiagramNode && p.GetVisualParent() is DiagramPanel).Select(TextsIn);

    private static string TextsIn(Visual visual) => string.Join(" | ", visual.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text)).Select(t => t.Text));

    private static async Task<(Screen Screen, SharedViewModel Shared)> OpenAsync(FakeKit kit)
    {
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        var screen = new Screen(shell);
        await shell.StartAsync();
        shell.Page = shell.Pages.OfType<SharedViewModel>().Single();
        await screen.WaitAsync();
        return (screen, (SharedViewModel)shell.Page);
    }

    private static ModPackage Blueprints(ModPackage mod, IEnumerable<string> paths) =>
        mod with { Assets = [.. paths.Select(p => new ProvidedAsset(p, p, 1, "Blueprint", false, 1000, false, "h-" + p))] };
}

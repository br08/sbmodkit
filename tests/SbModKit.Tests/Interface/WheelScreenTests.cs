using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using SbModKit.App.ViewModels;
using SbModKit.App.Views;
using SbModKit.Core.Domain;
using SbModKit.Merge;
using SbModKit.Tests.Localization;
using SbModKit.Workspace;

namespace SbModKit.Tests.Interface;

/// <summary>A roda em que se decidem os conflitos de uma junção, com linhas de mods de verdade.</summary>
[Collection(LanguageCollection.Name)]
public class WheelScreenTests : IDisposable
{
    private const string Aio = "AiO/Eve-All-in-One-Mod_P";
    private const string Med = "MED/Modified Execution Damage_P";
    private const string Ese = "ESE-Shield_P";

    /// <summary>Sete na tabela dos golpes, como no caso real, e um na dos efeitos.</summary>
    private static readonly string[] Rows =
    [
        "P_Eve_Sword_Normal_Guard2_1_JustParry1", "P_Eve_Sword_JustEvade_StrongAttackCombo1_1_Hit1", "P_Eve_Sword_JustEvade_StrongAttackCombo1_1_Hit2",
        "P_Eve_Sword_Beta_ChainStabCombo1_1_Hit1", "P_Eve_Sword_Beta_ChainStabCombo1_1_Hit2", "P_Eve_Sword_Beta_ChainStabCombo1_Ex_Hit1", "P_Eve_Sword_Burst_FinishAttack1_Hit1",
    ];

    private static readonly Change Overlap = Samples.Set(Samples.Effects, "breakFX", "OverlapType", "EffectOverlap_Change", "EffectOverlap_Unique");

    private readonly FakeKit _kit = new();
    private Screen? _screen;
    private FakePlatform _platform = null!;
    private ShellViewModel _shell = null!;

    private Screen Screen => _screen!;

    private MergeViewModel Merge { get; set; } = null!;

    public void Dispose() => _screen?.Dispose();

    private async Task OpenAsync(Func<MergeRequest, MergePlan>? plan = null)
    {
        _kit.Mods.AddRange([Samples.Mod(Aio, Samples.Effects, Samples.Skills), Samples.Mod(Med, Samples.Skills), Samples.Mod(Ese, Samples.Effects)]);
        _kit.Plan = plan ?? (request => Samples.Plan(
            request,
            [.. Enumerable.Range(0, 11).Select(i => new MergedChange(Samples.Set(Samples.Skills, $"Linha{i}", "CalculationValue", 1, 2), [Aio])), new MergedChange(Samples.Set(Samples.Effects, "Outra", "LifeTime", 1, 2), [Ese])],
            [.. Rows.Select((row, i) => Samples.Set(Samples.Skills, row, "CalculationValue", -1, -2 - i)).Select(c => Samples.Conflict(c, Aio, c with { Value = Samples.Node(-60) }, Med)), Samples.Conflict(Overlap, Aio, Overlap with { Value = Samples.Node("EffectOverlap_Change2") }, Ese)]));
        _platform = new FakePlatform(_ => _kit);
        var shell = _shell = new ShellViewModel(_platform);
        _screen = new Screen(shell);
        await shell.StartAsync();
        await shell.MergeAsync([.. _kit.Mods]);
        Merge = Assert.IsType<MergeViewModel>(shell.Page);
        Screen.Pump();
    }

    private void Press(PhysicalKey key)
    {
        Screen.Window.KeyPressQwerty(key, RawInputModifiers.None);
        Screen.Window.KeyReleaseQwerty(key, RawInputModifiers.None);
        Screen.Pump();
    }

    private ListBoxItem SpokeOf(ConflictViewModel conflict) => Screen.Find<ListBoxItem>(i => i.DataContext == conflict);

    private static HexIcon HexOf(ListBoxItem spoke) => spoke.GetVisualDescendants().OfType<HexIcon>().Single();

    private IEnumerable<Button> TurnsTo(string name) => Screen.All<Button>(b => b.IsEffectivelyVisible && AutomationProperties.GetName(b) == name);

    private Button Turn(string name) => TurnsTo(name).Single();

    /// <summary>O título à esquerda, que é o nome do conflito aberto.</summary>
    private string? OpenTitle => Screen.All<HaloTextBlock>(t => t.IsEffectivelyVisible).Single().Text;

    [AvaloniaTheory(Timeout = 120000)]
    [InlineData(false)]
    [InlineData(true)]
    [Triggers("WheelView", "Classes.decided", "Classes.open")]
    public async Task Decidir_todos_libera_o_pacote(bool byKeyboard)
    {
        await OpenAsync();
        Assert.Equal(["SkillResultTable", "EffectTable"], Merge.Wheels.Select(w => w.Title));
        Assert.Equal("0 de 8 conflitos decididos", Merge.Progress);
        Assert.Empty(TurnsTo("Roda anterior"));
        Screen.Save("roda-comeco");

        foreach (var (wheel, place) in Merge.Wheels.ToList().Select((w, i) => (w, i)))
        {
            if (place > 0)
            {
                if (byKeyboard) Press(PhysicalKey.D);
                else Screen.Click(Turn("Próxima roda"));
            }
            Assert.Same(wheel, Merge.Wheel);
            foreach (var (conflict, i) in wheel.Conflicts.Select((c, i) => (c, i)))
            {
                if (byKeyboard)
                {
                    if (i > 0) Press(PhysicalKey.ArrowRight);
                }
                else
                {
                    Screen.Click(SpokeOf(conflict));
                }
                Assert.Same(conflict, Merge.Current);
                Assert.Equal(conflict.Title, OpenTitle);
                var spoke = SpokeOf(conflict);
                Assert.True(spoke.IsSelected);
                Assert.Equal([wheel.Conflicts.Count - 1, 1], Screen.All<ListBoxItem>(s => s.DataContext is ConflictViewModel).GroupBy(s => s.IsSelected).OrderBy(g => g.Key).Select(g => g.Count()).Prepend(wheel.Conflicts.Count == 1 ? 0 : -1).Where(n => n >= 0));
                var before = HexOf(spoke);
                var (open, size) = (before.Data, before.Bounds.Width);

                if (byKeyboard) Press(PhysicalKey.Digit2);
                else Screen.Click(Screen.Find<RadioButton>(r => r.DataContext == conflict.Options[1]));

                Assert.Same(conflict.Options[1], conflict.Options.Single(o => o.IsChosen));
                // Decidido, o hexágono muda de desenho e de tamanho, e não só de cor.
                Assert.NotSame(open, HexOf(spoke).Data);
                Assert.True(HexOf(spoke).Bounds.Width > size);
                if (place == 0 && i == 3) Screen.Save("roda-no-meio");
                Assert.Equal(Merge.Remaining == 0, Screen.Button("Gerar pacote").IsEffectivelyEnabled);
            }
        }

        Assert.Equal("8 de 8 conflitos decididos", Merge.Progress);
        if (byKeyboard) Press(PhysicalKey.A);
        else Screen.Click(Turn("Roda anterior"));
        Assert.Same(Merge.Wheels[0], Merge.Wheel);
        Screen.Save("roda-fim");
        Screen.Click(Screen.Button("Gerar pacote"));
        Assert.Equal(8, Assert.Single(_kit.Merges).Choices.Count);
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact(Timeout = 60000)]
    [Triggers("MergeView", "GoToNextWheelCommand", "PreviousWheelCommand")]
    public async Task Os_botoes_ao_lado_trocam_de_roda()
    {
        await OpenAsync();
        // Arrumada na altura que há, ela não pede para rolar.
        var scroll = Screen.Find<ScrollViewer>(s => s.Name == "WheelScroll");
        Assert.True(scroll.Extent.Height <= scroll.Viewport.Height, $"{scroll.Extent.Height} de {scroll.Viewport.Height}");

        Screen.Click(Turn("Próxima roda"));
        Assert.Same(Merge.Wheels[1], Merge.Wheel);
        Assert.Equal("breakFX", OpenTitle);
        Assert.True(SpokeOf(Merge.Current!).IsSelected);
        Assert.Empty(TurnsTo("Próxima roda"));
        Screen.Save("roda-ultima");

        Screen.Click(Turn("Roda anterior"));
        Assert.Same(Merge.Wheels[0], Merge.Wheel);
        Assert.Empty(TurnsTo("Roda anterior"));
        Assert.True(SpokeOf(Merge.Current!).IsSelected);
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task N_vai_ao_proximo_sem_decisao()
    {
        await OpenAsync();
        foreach (var conflict in Merge.Wheels[0].Conflicts.Skip(1)) conflict.Options[0].IsChosen = true;
        Screen.Pump();
        Assert.Same(Merge.Wheels[0].Conflicts[0], Merge.Current);

        Press(PhysicalKey.N);
        Assert.Same(Merge.Wheels[1], Merge.Wheel);
        Assert.Same(Merge.Wheels[1].Conflicts[0], Merge.Current);
        Assert.Equal("breakFX", OpenTitle);

        // Depois do último, volta ao começo; sem nada a decidir, a tecla não faz nada.
        Press(PhysicalKey.N);
        Assert.Same(Merge.Wheels[0].Conflicts[0], Merge.Current);
        Assert.Contains(Merge.Shortcuts, k => k.Key == "N");
        Merge.Prefer(Aio);
        Screen.Pump();
        Assert.DoesNotContain(Merge.Shortcuts, k => k.Key == "N");
        Press(PhysicalKey.N);
        Assert.Same(Merge.Wheels[0].Conflicts[0], Merge.Current);
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task O_numero_de_outro_valor_leva_o_cursor_ao_campo()
    {
        await OpenAsync();
        var conflict = Merge.Current!;

        Press(PhysicalKey.Digit4);
        Screen.Pump();
        var box = Assert.IsType<TextBox>(Screen.Window.FocusManager!.GetFocusedElement());
        Assert.Same(conflict.Options[3], box.DataContext);
        // No campo, um número é o que se digita, e não a tecla de uma opção.
        Screen.Window.KeyTextInput("-1");
        Press(PhysicalKey.Digit1);
        Assert.True(conflict.Options[3].IsChosen);
        Assert.Equal(Choice.Typed("-1"), conflict.Choice);
        Screen.Save("roda-outro-valor");
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task Arquivos_inteiros_e_nenhum_conflito()
    {
        string[] files = ["/Game/Art/A", "/Game/Art/B", "/Game/Art/C"];
        await OpenAsync(request =>
        {
            var outcomes = files.Select(f => ContentComparer.OutcomeOf(f, inGame: true, [(Aio, "a-" + f), (Med, "b-" + f)])).ToList();
            return Samples.Plan(request, [], request.Mods.Count == 3 ? [.. outcomes.SelectMany(o => o.Conflicts)] : []) with
            {
                Outcome = request.Mods.Count == 3 ? new MergeOutcome([], [.. outcomes.SelectMany(o => o.Conflicts)]) : new MergeOutcome([new MergedChange(Overlap, [Aio])], []),
            };
        });

        var wheel = Assert.Single(Merge.Wheels);
        Assert.Equal("Arquivos inteiros", wheel.Title);
        Assert.Equal(["A", "B", "C"], wheel.Conflicts.Select(c => c.Title));
        Assert.Equal("A", OpenTitle);
        Screen.Save("roda-arquivos-inteiros");

        Press(PhysicalKey.Escape);
        Assert.False(Merge.IsReviewing);
        Merge.Candidates.Single(c => c.Item.Mod.Id == Ese).IsChosen = false;
        Screen.Click(Screen.Button("Comparar"));
        await Screen.WaitAsync();
        wheel = Assert.Single(Merge.Wheels);
        Assert.Equal(("Nenhum conflito", 1), (wheel.Title, wheel.Dots));
        Assert.Empty(wheel.Conflicts);
        Assert.Equal("Nenhum conflito", OpenTitle);
        Assert.True(Screen.Button("Gerar pacote").IsEffectivelyEnabled);
        Screen.Save("roda-nenhum-conflito");
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task As_decisoes_ficam()
    {
        await OpenAsync();
        var conflicts = Merge.Conflicts;
        conflicts[0].Options[1].IsChosen = true;
        conflicts[2].Options[3].Typed = "-7";
        conflicts[7].Options[0].IsChosen = true;
        var decided = Decisions();
        Assert.Equal(3, decided.Count);
        Screen.Pump();
        Screen.Click(SpokeOf(Merge.Wheels[0].Conflicts[2]));
        var open = Merge.Current!.Conflict.Id;

        Press(PhysicalKey.D);
        Press(PhysicalKey.A);
        Assert.Equal(open, Merge.Current!.Conflict.Id);
        Assert.Equal(decided, Decisions());

        Screen.Click(Screen.Find<TabStripItem>(i => i.DataContext is ModsViewModel));
        Screen.Click(Screen.Find<TabStripItem>(i => i.DataContext is MergeViewModel));
        Assert.Equal(open, Merge.Current!.Conflict.Id);
        Assert.Equal(decided, Decisions());
        Assert.True(SpokeOf(Merge.Current).IsSelected);

        using (LanguageCollection.Use(Language.Current))
        {
            var portuguese = Language.Current;
            await _shell.ChangeLanguageAsync(Language.English);
            await Screen.WaitAsync();
            Assert.Equal("3 of 8 conflicts decided", Merge.Progress);
            Assert.Equal(open, Merge.Current!.Conflict.Id);
            Assert.Equal(decided, Decisions());
            await _shell.ChangeLanguageAsync(portuguese);
            await Screen.WaitAsync();
        }

        Press(PhysicalKey.Escape);
        Screen.Click(Screen.Button("Comparar"));
        await Screen.WaitAsync();
        Assert.Equal(open, Merge.Current!.Conflict.Id);
        Assert.Equal(decided, Decisions());
        Assert.Equal("-7", Merge.Conflicts[2].Options[3].Typed);

        List<string> Decisions() => [.. Merge.Conflicts.Where(c => c.IsDecided).Select(c => $"{c.Conflict.Id}: {c.Choice}")];
    }

    [AvaloniaFact(Timeout = 60000)]
    [Triggers("MergeView", "AcceptSuggestionsCommand", "AddFileCommand", "BackCommand", "PreferCommand")]
    public async Task Os_botoes_decidem_o_que_falta_de_uma_vez()
    {
        await OpenAsync(request => Samples.Plan(
            request,
            [],
            [.. Rows.Take(3).Select(row => Samples.Set(Samples.Skills, row, "CalculationValue", -1, -2)).Select((c, i) => new Conflict(c.Path, c.Vanilla, [Samples.Side(c, Aio), Samples.Side(c with { Value = Samples.Node(-60), Suspicion = i == 1 ? new Suspicion(SuspicionReason.OldVersion, Message.Raw("x")) : null }, Med)]) { CanKeepVanilla = true })]));
        Assert.Contains(Screen.All<SectionTitle>(t => t.IsEffectivelyVisible), t => t.Text == "Nos 3 que faltam");

        Screen.Click(Screen.Button("Aceitar as sugestões"));
        Assert.Equal([false, true, false], Merge.Conflicts.Select(c => c.IsDecided));
        Assert.Equal(Choice.Of(Aio), Merge.Conflicts[1].Choice);
        Assert.False(Screen.Button("Aceitar as sugestões").IsEffectivelyEnabled);
        Screen.Click(Screen.Find<Button>(b => b.DataContext is RivalChoice { Text: "Usar Modified Execution Damage_P" }));
        // O que já estava decidido fica como estava.
        Assert.Equal([Choice.Of(Med), Choice.Of(Aio), Choice.Of(Med)], Merge.Conflicts.Select(c => c.Choice));
        Assert.DoesNotContain(Screen.All<Button>(b => b.DataContext is RivalChoice), b => b.IsEffectivelyVisible);

        Screen.Click(Screen.Button("← Escolher outros mods"));
        Assert.False(Merge.IsReviewing);
        _kit.Loose = Samples.Mod("Baixado_P", Samples.Skills) with { Enabled = false, EnabledSource = ModPackage.NotInstalled };
        _platform.PickedMod = "/baixados/Baixado.zip";
        Screen.Click(Screen.Button("Adicionar arquivo…"));
        await Screen.WaitAsync();
        Assert.True(Merge.Candidates.Single(c => c.Item.Name == "Baixado_P").IsChosen);
        Screen.AssertNoBindingErrors();
    }

    /// <summary>O botão com este texto, também com a tecla dele dentro; nulo se ele não está à vista.</summary>
    private Button? Seen(string text) => Screen.All<Button>(b => b.IsEffectivelyVisible && b.GetSelfAndVisualDescendants().OfType<TextBlock>().Any(t => t.Text == text)).SingleOrDefault();

    /// <summary>Desfazer deixa o conflito como ele chegou, sem mexer nos outros, também com o que foi digitado.</summary>
    [AvaloniaTheory(Timeout = 60000)]
    [InlineData("tecla")]
    [InlineData("teclado numérico")]
    [InlineData("mouse")]
    [Triggers("MergeView", "UndoDecisionCommand")]
    public async Task Desfazer_uma_decisao_so_mexe_nela(string how)
    {
        await OpenAsync();
        var conflict = Merge.Current!;
        var spoke = SpokeOf(conflict);
        var (drawing, size) = (HexOf(spoke).Data, HexOf(spoke).Bounds.Width);
        Assert.Null(Seen("Desfazer decisão"));
        var place = Screen.AreaOf(Screen.Find<RadioButton>(r => r.DataContext == conflict.Options[0]));
        // Sem nada a desfazer, a tecla não faz nada.
        Undo(byMouse: false);
        Assert.Equal("0 de 8 conflitos decididos", Merge.Progress);

        Merge.Prefer(Aio);
        Merge.Prefer(Ese);
        Screen.Pump();
        Assert.Equal(0, Merge.Remaining);
        Assert.True(Screen.Button("Gerar pacote").IsEffectivelyEnabled);
        Assert.NotSame(drawing, HexOf(spoke).Data);
        // O botão aparece sem empurrar as opções para baixo.
        Assert.Equal(place, Screen.AreaOf(Screen.Find<RadioButton>(r => r.DataContext == conflict.Options[0])));
        Screen.Save("roda-desfazer");

        Undo(byMouse: how == "mouse");
        Assert.Equal("7 de 8 conflitos decididos", Merge.Progress);
        Assert.Equal([conflict], Merge.Conflicts.Where(c => !c.IsDecided));
        Assert.Same(conflict, Merge.Current);
        Assert.All(Screen.All<RadioButton>(r => r.DataContext is OptionViewModel), r => Assert.False(r.IsChecked));
        Assert.Equal((drawing, size), (HexOf(spoke).Data, HexOf(spoke).Bounds.Width));
        Assert.Null(Seen("Desfazer decisão"));
        Assert.False(Screen.Button("Gerar pacote").IsEffectivelyEnabled);
        Assert.Contains(Merge.Shortcuts, k => k.Key == "N");

        // O valor digitado sai do campo; escolher essa opção de novo não o traz de volta.
        Press(PhysicalKey.Digit4);
        Screen.Window.KeyTextInput("-10");
        Press(PhysicalKey.Digit0);
        Assert.Equal(Choice.Typed("-10"), conflict.Choice);
        Press(PhysicalKey.Escape);
        Undo(byMouse: how == "mouse");
        Press(PhysicalKey.Digit4);
        Assert.Equal("", Screen.Find<TextBox>(b => b.DataContext == conflict.Options[3]).Text ?? "");
        Assert.False(conflict.IsDecided);
        Press(PhysicalKey.Escape);
        // Uma opção marcada sem valor ainda não decide nada, e também se desfaz.
        Undo(byMouse: true);
        Assert.DoesNotContain(conflict.Options, o => o.IsChosen);

        Press(PhysicalKey.Digit2);
        Assert.Equal(0, Merge.Remaining);
        Assert.Same(conflict.Options[1], conflict.Options.Single(o => o.IsChosen));
        Screen.AssertNoBindingErrors();

        void Undo(bool byMouse)
        {
            if (byMouse) Screen.Click(Seen("Desfazer decisão")!);
            else Press(how == "teclado numérico" ? PhysicalKey.NumPad0 : PhysicalKey.Digit0);
        }
    }

    [AvaloniaFact(Timeout = 60000)]
    [Triggers("MergeView", "ClearDecisionsCommand")]
    public async Task Limpar_as_decisoes_deixa_todos_por_decidir()
    {
        await OpenAsync();
        Assert.Null(Seen("Limpar decisões"));
        // Uma só, em outra roda, já basta para o botão aparecer.
        Merge.Wheels[1].Conflicts[0].Options[0].IsChosen = true;
        Screen.Pump();
        Assert.NotNull(Seen("Limpar decisões"));
        Merge.Conflicts[2].Options[3].Typed = "-7";
        Merge.Prefer(Aio);
        Screen.Click(SpokeOf(Merge.Wheels[0].Conflicts[2]));
        var open = Merge.Current;
        Assert.Equal("8 de 8 conflitos decididos", Merge.Progress);
        Screen.Save("roda-limpar");

        Screen.Click(Seen("Limpar decisões")!);
        Assert.Equal("0 de 8 conflitos decididos", Merge.Progress);
        Assert.All(Merge.Conflicts.SelectMany(c => c.Options), o => Assert.Equal((false, ""), (o.IsChosen, o.Typed)));
        Assert.Same(open, Merge.Current);
        Assert.Null(Seen("Limpar decisões"));
        Assert.Null(Seen("Desfazer decisão"));
        Assert.False(Screen.Button("Gerar pacote").IsEffectivelyEnabled);
        Assert.Contains(Screen.All<SectionTitle>(t => t.IsEffectivelyVisible), t => t.Text == "Nos 8 que faltam");

        // Comparar de novo os mesmos mods não as traz de volta.
        Press(PhysicalKey.Escape);
        Screen.Click(Screen.Button("Comparar"));
        await Screen.WaitAsync();
        Assert.Equal("0 de 8 conflitos decididos", Merge.Progress);
        Press(PhysicalKey.Digit1);
        Assert.Equal("1 de 8 conflitos decididos", Merge.Progress);
        Screen.AssertNoBindingErrors();
    }

    /// <summary>Numa janela pequena, a próxima roda some da borda, e a que está à vista continua inteira, com os botões ao lado.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Numa_janela_pequena_a_roda_encolhe_e_a_proxima_some()
    {
        await OpenAsync();
        var next = Screen.Find<WheelFace>(f => f.Classes.Contains("next"));
        Assert.True(next.IsEffectivelyVisible);
        var before = Screen.Find<WheelFace>(f => f.Classes.Contains("now")).Bounds.Width;

        Screen.Window.Width = 960;
        Screen.Window.Height = 600;
        Screen.Pump();
        Screen.Save("roda-960");

        Assert.False(next.IsEffectivelyVisible);
        var face = Screen.Find<WheelFace>(f => f.Classes.Contains("now"));
        Assert.InRange(face.Bounds.Width, WheelLayout.Smallest, before - 1);
        Assert.True(Turn("Próxima roda").IsEffectivelyVisible);
        var area = Screen.AreaOf(face);
        // Inteira na janela, e no pedaço dela que se vê sem rolar.
        var scroll = Screen.Find<ScrollViewer>(s => s.Name == "WheelScroll");
        Assert.True(new Rect(Screen.Window.ClientSize).Contains(area) && Screen.AreaOf(scroll).Contains(area), $"A roda está em {area}, e o lugar dela, em {Screen.AreaOf(scroll)}.");
        Assert.True(scroll.Extent.Height <= scroll.Viewport.Height, $"Com a legenda, a roda de {face.Bounds.Width} pede {scroll.Extent.Height}, e há {scroll.Viewport.Height}.");
        Assert.All(Screen.All<ListBoxItem>(s => s.DataContext is ConflictViewModel), s => Assert.True(area.Contains(Screen.AreaOf(s))));

        // Os botões de voltar atrás cabem ao lado dos textos, sem os quebrar.
        var (left, count) = (Screen.Find<ScrollViewer>(s => s.Name == "AnswersScroll"), Screen.Find<TextBlock>(t => t.Text == Merge.Progress));
        var line = count.Bounds.Height;
        Merge.Prefer(Aio);
        Screen.Pump();
        Screen.Save("roda-960-decidida");
        Assert.Equal(line, count.Bounds.Height);
        Screen.AssertApart(count, Seen("Limpar decisões")!);
        Screen.AssertApart(Screen.Find<SectionTitle>(t => t.Text == "Qual vale").GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == "Qual vale"), Seen("Desfazer decisão")!);
        Assert.True(Screen.AreaOf(left).Contains(Screen.AreaOf(Seen("Desfazer decisão")!)));
    }

    /// <summary>Quem mandou juntar outros mods e não chegou a vê-los comparados continua na revisão de antes, com as decisões dela.</summary>
    [AvaloniaTheory(Timeout = 60000)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Uma_comparacao_que_nao_termina_deixa_a_revisao_como_estava(bool isCanceled)
    {
        await OpenAsync();
        Screen.Click(Screen.Find<RadioButton>(r => r.DataContext == Merge.Current!.Options[1]));
        var (wheels, open) = (Merge.Wheels.ToList(), Merge.Current);

        _kit.PlanGate = new TaskCompletionSource();
        if (!isCanceled) _kit.PlanGate.SetException(new WorkspaceException("Não deu para comparar."));
        var comparing = _shell.MergeAsync([_kit.Mods[0], _kit.Mods[1]]);
        if (isCanceled)
        {
            Screen.Pump();
            Assert.False(comparing.IsCompleted);
            _shell.CancelRunningCommand.Execute(null);
        }
        await comparing;
        Screen.Pump();
        Assert.Equal(isCanceled ? "Cancelado." : "Não deu para comparar.", _shell.Notice?.Text);

        Assert.True(Merge.IsReviewing);
        Assert.Equal(wheels, Merge.Wheels);
        Assert.Same(open, Merge.Current);
        Assert.Equal("1 de 8 conflitos decididos", Merge.Progress);
        Screen.Click(SpokeOf(Merge.Wheels[0].Conflicts[1]));
        Screen.Click(Screen.Find<RadioButton>(r => r.DataContext == Merge.Current!.Options[0]));
        Assert.Equal("2 de 8 conflitos decididos", Merge.Progress);
        Assert.False(Screen.Button("Gerar pacote").IsEffectivelyEnabled);

        // Quando dá certo, as decisões da outra junção não passam para esta.
        _kit.PlanGate = null;
        await _shell.MergeAsync([_kit.Mods[0], _kit.Mods[1]]);
        Screen.Pump();
        Assert.Equal("0 de 8 conflitos decididos", Merge.Progress);
    }

    /// <summary>Na roda só se vê um desenho: o nome e a situação de cada conflito são o que o leitor de tela diz.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task O_leitor_de_tela_diz_o_nome_e_a_situacao_de_cada_conflito()
    {
        await OpenAsync();
        var spoke = SpokeOf(Merge.Current!);
        Assert.Equal("Bloqueio Perfeito, falta decidir", Spoken(spoke));
        Screen.Click(Screen.Find<RadioButton>(r => r.DataContext == Merge.Current!.Options[0]));
        Assert.Equal("Bloqueio Perfeito, decidido", Spoken(spoke));
        Assert.All(Merge.Wheel!.Conflicts.Skip(1), c => Assert.Equal($"{c.Title}, falta decidir", Spoken(SpokeOf(c))));

        static string? Spoken(Control control)
        {
            var peer = ControlAutomationPeer.CreatePeerForElement(control);
            Assert.True(peer.IsControlElement());
            return peer.GetName();
        }
    }

    [AvaloniaTheory(Timeout = 60000)]
    [InlineData("pt-BR", "Bloqueio Perfeito", "Dano de equilíbrio das habilidades")]
    [InlineData("en", "Perfect Parry", "Balance damage of the skills")]
    public async Task O_conflito_aberto_diz_o_golpe_do_que_se_trata_e_o_endereco(string language, string move, string about)
    {
        using var _ = LanguageCollection.Use(LanguageCollection.All.Find(language)!);
        const string known = "P_Eve_Sword_Normal_Guard2_1_JustParry1";
        const string unknown = "N_P_Eve_SkillTree_Novo_StaminaDamage";
        await OpenAsync(request => Samples.Plan(request, [], [.. new[] { known, unknown }.Select(row => Samples.Set(Samples.Skills, row, "CalculationValue", -1, -2)).Select(c => Samples.Conflict(c, Aio, c with { Value = Samples.Node(-60) }, Med))]));

        Assert.Equal(move, OpenTitle);
        Assert.Contains(Left(), t => t.StartsWith("SkillResultTable", StringComparison.Ordinal) && t.Contains(known, StringComparison.Ordinal));
        Assert.DoesNotContain(about, Left());

        Screen.Click(SpokeOf(Merge.Wheel!.Conflicts[1]));
        Assert.Equal(unknown, OpenTitle);
        Assert.Contains(Left(), t => t.StartsWith("SkillResultTable", StringComparison.Ordinal) && t.Contains(unknown, StringComparison.Ordinal));
        Assert.Contains(about, Left());

        List<string> Left() => [.. Screen.Find<ContentControl>(c => c.Name == "Conflict").GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "")];
    }

    /// <summary>Cada golpe tem o nome escrito uma vez, sem encostar em nada; o que não cabe some, e continua no título.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Os_nomes_em_volta_da_roda_saem_uma_vez_e_so_se_couberem()
    {
        await OpenAsync();
        Assert.Equal(Merge.Wheel!.Conflicts.Select(c => c.Title).Distinct().Order(), Names().Order());
        Assert.True(Names().Count < Merge.Wheel.Conflicts.Count);

        var tooLong = "M_" + string.Concat(Enumerable.Repeat("Comprido_", 9));
        await OpenAgainAsync([Rows[0], tooLong]);
        Assert.Equal(["Bloqueio Perfeito"], Names());
        Screen.Click(SpokeOf(Merge.Wheel.Conflicts[1]));
        Assert.Equal(tooLong, OpenTitle);

        // Numa roda cheia, nem todos cabem.
        await OpenAgainAsync([.. Enumerable.Range(0, 12).Select(i => $"M_Naytiba_Investida{i}_Hit")]);
        Assert.InRange(Names().Count, 1, 11);
        Screen.Save("roda-nomes");

        List<string> Names()
        {
            Screen.Pump();
            var plates = Screen.Find<WheelNames>().GetVisualDescendants().OfType<Border>().ToList();
            Screen.AssertApart([.. plates, .. Screen.All<HexIcon>(h => h.DataContext is ConflictViewModel)]);
            return [.. plates.Select(p => ((TextBlock)p.Child!).Text!)];
        }

        async Task OpenAgainAsync(IReadOnlyList<string> rows)
        {
            _kit.Plan = request => Samples.Plan(request, [], [.. rows.Select(row => Samples.Set(Samples.Skills, row, "CalculationValue", -1, -2)).Select(c => Samples.Conflict(c, Aio, c with { Value = Samples.Node(-60) }, Med))]);
            await _shell.MergeAsync([.. _kit.Mods]);
        }
    }

    /// <summary>O conflito aberto se vê na roda por um anel branco em volta dele e por um setor laranja atrás.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task O_conflito_aberto_tem_um_anel_e_um_setor_laranja()
    {
        await OpenAsync();
        foreach (var open in new[] { 0, 3 })
        {
            Screen.Click(SpokeOf(Merge.Wheel!.Conflicts[open]));
            // O mouse em cima clareia o fundo do hexágono.
            Screen.Window.MouseMove(new Point(2, 2));
            Screen.Pump();
            var marks = Merge.Wheel.Conflicts.Select((c, i) => (Ring: RingOf(SpokeOf(c)), Sector: SectorAt(i))).ToList();
            var said = string.Join('\n', marks.Select((m, i) => $"{i}: {m}"));
            Assert.All(marks, (m, i) => Assert.True(m == (i == open, i == open), $"Com o {open} aberto:\n{said}"));
        }

        // No alto e embaixo do hexágono, na linha do anel.
        bool RingOf(ListBoxItem spoke)
        {
            var area = Screen.AreaOf(spoke);
            return Contrast.ColorsAt(Screen.Window, [new Point(area.Center.X, area.Y + 1.2), new Point(area.Center.X, area.Bottom - 1.2)]).All(c => Contrast.Distance(c, Screen.ColorOf("StrongTextBrush")) < 60);
        }

        // Entre o centro e o hexágono, em que nenhum nome passa.
        bool SectorAt(int index)
        {
            var face = Screen.AreaOf(Screen.Find<WheelFace>(f => f.Classes.Contains("now")));
            var (angle, reach) = (WheelLayout.AngleOf(index, Merge.Wheel!.Conflicts.Count), face.Width / 2 * 0.5);
            return Contrast.ColorsAt(Screen.Window, [face.Center + new Vector(Math.Sin(angle) * reach, -Math.Cos(angle) * reach)]).All(c => c.R > c.B);
        }
    }

    /// <summary>Uma tabela que não cabe numa roda só: cada uma diz qual é, e todas contam as mudanças da tabela inteira.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task O_centro_diz_que_roda_e_e_o_que_se_junta_sozinho()
    {
        // Nomes que não cabem na roda, para nenhum passar por cima dos pontos.
        var name = string.Concat(Enumerable.Repeat("Comprido_", 9));
        await OpenAsync(request => Samples.Plan(
            request,
            [
                .. Enumerable.Range(0, 30).Select(i => new MergedChange(Samples.Set(Samples.Skills, $"Linha{i}", "CalculationValue", 1, 2), [Aio])),
                .. Enumerable.Range(0, 5).Select(i => new MergedChange(Samples.Set(Samples.Skills, $"Igual{i}", "CalculationValue", 1, 2), [Aio, Med])),
            ],
            [.. Enumerable.Range(0, 30).Select(i => Samples.Set(Samples.Skills, $"M_{name}{i}", "CalculationValue", -1, -2)).Select(c => Samples.Conflict(c, Aio, c with { Value = Samples.Node(-60) }, Med))]));

        foreach (var part in new[] { "1 de 3", "2 de 3", "3 de 3" })
        {
            Assert.Equal(["SkillResultTable", part, "30 sozinhas", "5 iguais"], Screen.Find<StackPanel>(p => p.Name == "Center").GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));
            Assert.Equal(24, DrawnDots());
            if (part == "1 de 3") Screen.Save("roda-1-de-3");
            Press(PhysicalKey.D);
        }

        // Os pontos à vista, ao longo dos dois círculos em que eles ficam: cada um é um trecho claro.
        int DrawnDots()
        {
            var face = Screen.AreaOf(Screen.Find<WheelFace>(f => f.Classes.Contains("now")));
            return new[] { 20, 27 }.Sum(inside =>
            {
                var reach = (face.Width / 2) - 12 - inside;
                var steps = (int)(2 * Math.PI * reach);
                var isDot = Contrast.ColorsAt(Screen.Window, Enumerable.Range(0, steps).Select(i => 2 * Math.PI * i / steps).Select(a => face.Center + new Vector(Math.Sin(a) * reach, -Math.Cos(a) * reach)))
                    .Select(c => Contrast.Distance(c, Screen.ColorOf("WheelDotBrush")) < 40).ToList();
                return isDot.Where((d, i) => d && !isDot[(i + steps - 1) % steps]).Count();
            });
        }
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task So_os_arquivos_sem_conflito_estao_entre_os_que_se_juntam_sozinhos()
    {
        await OpenAsync(request => Samples.Plan(
            request,
            [new MergedChange(Samples.Set(Samples.Skills, "Linha", "CalculationValue", 1, 2), [Aio]), new MergedChange(Samples.Set("/Game/Local/Data/CharacterTable", "Eve", "MaxHP", 1, 2), [Med])],
            Samples.Conflict(Overlap, Aio, Overlap with { Value = Samples.Node("EffectOverlap_Change2") }, Ese),
            Samples.Conflict(Samples.Set(Samples.Skills, Rows[0], "CalculationValue", -1, -2), Aio, Samples.Set(Samples.Skills, Rows[0], "CalculationValue", -1, -60), Med)));

        var files = Screen.Find<Expander>(e => e.Name == "FilesAlone");
        Assert.Equal("1 arquivo se junta sozinho", files.Header);
        files.IsExpanded = true;
        Screen.Pump();
        Assert.Equal(["CharacterTable"], files.GetVisualDescendants().OfType<TextBlock>().Where(t => t.DataContext is SharedFile file && t.Text == file.Name).Select(t => t.Text));
    }

    [AvaloniaTheory(Timeout = 60000)]
    [InlineData(PhysicalKey.ArrowRight, 1)]
    [InlineData(PhysicalKey.ArrowDown, 1)]
    [InlineData(PhysicalKey.ArrowLeft, 6)]
    [InlineData(PhysicalKey.ArrowUp, 6)]
    public async Task As_setas_passam_ao_vizinho_e_dao_a_volta(PhysicalKey key, int first)
    {
        await OpenAsync();
        var conflicts = Merge.Wheel!.Conflicts;
        Press(key);
        Assert.Same(conflicts[first], Merge.Current);
        Assert.True(SpokeOf(conflicts[first]).IsSelected);
        for (var i = 1; i < conflicts.Count; i++) Press(key);
        Assert.Same(conflicts[0], Merge.Current);
    }
}

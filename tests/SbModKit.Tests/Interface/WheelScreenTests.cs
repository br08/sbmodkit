using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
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

    /// <summary>Numa janela pequena, a próxima roda some da borda, e a que está à vista continua inteira, com os botões ao lado.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Numa_janela_pequena_a_roda_encolhe_e_a_proxima_some()
    {
        await OpenAsync();
        var next = Screen.Find<WheelFace>(f => f.Classes.Contains("next"));
        Assert.True(next.IsEffectivelyVisible);

        Screen.Window.Width = 960;
        Screen.Window.Height = 600;
        Screen.Pump();
        Screen.Save("roda-960");

        Assert.False(next.IsEffectivelyVisible);
        var face = Screen.Find<WheelFace>(f => f.Classes.Contains("now"));
        Assert.True(face.Bounds.Width >= WheelLayout.Smallest);
        Assert.True(Turn("Próxima roda").IsEffectivelyVisible);
        var area = Screen.AreaOf(face);
        Assert.True(area.Right <= 960 && area.X >= 0, $"A roda vai de {area.X} a {area.Right}.");
        Assert.All(Screen.All<ListBoxItem>(s => s.DataContext is ConflictViewModel), s => Assert.True(area.Contains(Screen.AreaOf(s))));
    }
}

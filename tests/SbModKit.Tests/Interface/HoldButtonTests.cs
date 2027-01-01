using System.Reflection;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using SbModKit.App.Views;
using SbModKit.Tests.Localization;
using SbModKit.Tests.Support;
using Arc = Avalonia.Controls.Shapes.Arc;
using Shape = Avalonia.Controls.Shapes.Path;

namespace SbModKit.Tests.Interface;

/// <summary>"Segure para…": o botão de cada confirmação que muda a pasta do jogo.</summary>
public sealed class HoldButtonTests : AllScreens
{
    /// <summary>Longe do fim: dá tempo de soltar, por mais lenta que a máquina esteja.</summary>
    private static readonly TimeSpan Long = TimeSpan.FromMinutes(1);

    private IAsyncRelayCommand Confirm => Shell.Dialog?.ConfirmCommand ?? Shell.SwitchDialog?.ConfirmCommand ?? Shell.DeleteDialog!.ConfirmCommand;

    private HoldButton Button => Screen.Find<HoldButton>(b => ReferenceEquals(b.Command, Confirm));

    [AvaloniaFact(Timeout = 120000)]
    public async Task Um_clique_nao_confirma_nada()
    {
        await StartAsync();
        foreach (var (what, open) in Dialogs())
        {
            var before = DiskMods.Snapshot(_kit.Game.Root);
            await ShowAsync(open);
            var button = Screen.Find<Button>(b => ReferenceEquals(b.Command, Confirm));
            Assert.True(button.IsEffectivelyEnabled, what);

            Screen.Click(button);
            await Screen.WaitAsync();

            Assert.False(Shell.IsFree, $"Um clique confirmou: {what}.");
            Assert.Equal(before, DiskMods.Snapshot(_kit.Game.Root));
            CloseDialogs();
        }
    }

    /// <summary>Com o jogo aberto, a janela continua ali depois do anel cheio: se segurar valesse de novo, haveria outra confirmação.</summary>
    [AvaloniaTheory(Timeout = 60000)]
    [InlineData(null)]
    [InlineData(PhysicalKey.Enter)]
    [InlineData(PhysicalKey.Space)]
    public async Task Segurar_ate_o_fim_confirma_uma_vez(PhysicalKey? key)
    {
        await StartAsync();
        await ShowAsync("instalar um download");
        var button = Button;
        Assert.Equal(TimeSpan.FromSeconds(1), button.HoldTime);
        var times = 0;
        button.Click += (_, _) => times++;
        _platform!.IsGameRunning = true;

        var started = TimeProvider.System.GetTimestamp();
        Press(button, key);
        while (times == 0)
        {
            await TickAsync();
            if (key is null && button.Sweep > 220 && !File.Exists(Path.Combine(Screen.Folder, "58-segurando.png"))) Screen.Save("58-segurando");
            // Uma tecla segurada se repete.
            if (key is { } held) Screen.Window.KeyPressQwerty(held, RawInputModifiers.None);
        }
        Assert.InRange(TimeProvider.System.GetElapsedTime(started), TimeSpan.FromSeconds(1), TimeSpan.MaxValue);
        button.HoldTime = TimeSpan.FromMilliseconds(1);
        // O botão perde o teclado enquanto confere o jogo. Mesmo que ele volte, a tecla é a mesma de antes.
        await Screen.WaitAsync();
        if (key is not null) button.Focus();
        for (var i = 0; i < 15; i++)
        {
            await TickAsync();
            if (key is { } held) Screen.Window.KeyPressQwerty(held, RawInputModifiers.None);
        }
        Assert.Equal((1, 0), (times, _kit.Installed.Count));
        Release(button, key);
        await Screen.WaitAsync();
        Assert.Equal((1, 0.0), (times, button.Sweep));

        // Fechado o jogo, segurar de novo instala, uma vez.
        _platform.IsGameRunning = false;
        Press(button, key);
        while (times == 1) await TickAsync();
        Release(button, key);
        await Screen.WaitAsync();
        Assert.Equal(2, times);
        Assert.Single(_kit.Installed);
        Assert.True(Shell.IsFree);
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaTheory(Timeout = 60000)]
    [InlineData("soltar o mouse", false)]
    [InlineData("soltar a tecla", true)]
    [InlineData("sair de cima", false)]
    [InlineData("ir para outra janela", false)]
    [InlineData("passar o teclado a outro lugar", true)]
    [InlineData("mudar uma opção", false)]
    [InlineData("abrir outro plano", false)]
    public async Task Soltar_antes_nao_faz_nada(string how, bool withKeyboard)
    {
        await StartAsync();
        await ShowAsync("instalar um pacote");
        var before = DiskMods.Snapshot(_kit.Game.Root);
        var button = Button;
        button.HoldTime = Long;
        var times = 0;
        button.Click += (_, _) => times++;
        var ring = button.GetVisualDescendants().OfType<Arc>().Single();

        Press(button, withKeyboard ? PhysicalKey.Enter : null);
        while (button.Sweep == 0) await TickAsync();
        Assert.Equal((button.Sweep, true), (ring.SweepAngle, ring.IsEffectivelyVisible));

        switch (how)
        {
            case "soltar o mouse" or "soltar a tecla":
                Release(button, withKeyboard ? PhysicalKey.Enter : null);
                break;
            case "sair de cima":
                Screen.Window.MouseMove(Screen.CenterOf(button) - new Point(0, button.Bounds.Height));
                break;
            case "ir para outra janela":
                Deactivate();
                break;
            case "passar o teclado a outro lugar":
                Screen.Window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
                break;
            case "abrir outro plano":
                button.Command = new AsyncRelayCommand(() => Task.CompletedTask);
                break;
            default:
                Shell.Dialog!.IsRename = true;
                Assert.False(button.IsEffectivelyEnabled);
                break;
        }

        Assert.Equal(0, button.Sweep);
        await Screen.WaitAsync();
        // Dali em diante, um instante bastaria: se ainda contasse, confirmaria.
        button.HoldTime = TimeSpan.FromMilliseconds(1);
        for (var i = 0; i < 10; i++) await TickAsync();
        Assert.Equal((0, 0.0, 0.0), (times, button.Sweep, ring.SweepAngle));
        Assert.False(Shell.IsFree);
        Assert.Equal(before, DiskMods.Snapshot(_kit.Game.Root));
        Screen.AssertNoBindingErrors();
    }

    /// <summary>Solta em outra janela, a tecla não avisa esta. Ao voltar, apertá-la vale como da primeira vez.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task A_tecla_solta_em_outra_janela_vale_de_novo()
    {
        await StartAsync();
        await ShowAsync("instalar um download");
        var button = Button;
        button.HoldTime = Long;
        Press(button, PhysicalKey.Enter);
        while (button.Sweep == 0) await TickAsync();
        Deactivate();
        Assert.Equal(0, button.Sweep);

        Press(button, PhysicalKey.Enter);
        for (var i = 0; i < 10; i++) await TickAsync();
        Assert.True(button.Sweep > 0);
    }

    /// <summary>Quem deu só um clique ainda não teve como avisar que soltou: o tempo em que a janela esteve parada não conta.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Com_a_janela_travada_o_tempo_nao_conta()
    {
        await StartAsync();
        await ShowAsync("instalar um download");
        var button = Button;
        Press(button, key: null);
        Thread.Sleep(button.HoldTime + TimeSpan.FromMilliseconds(200));
        await TickAsync();

        Assert.InRange(button.Sweep, 1, 180);
        Release(button, key: null);
        await Screen.WaitAsync();
        Assert.False(Shell.IsFree);
        Assert.Empty(_kit.Installed);
    }

    [AvaloniaFact(Timeout = 120000)]
    [Triggers("ConfirmationCard", "Classes.error")]
    public async Task Com_o_jogo_aberto_nada_muda()
    {
        await StartAsync();
        _platform!.IsGameRunning = true;
        foreach (var (what, open) in Dialogs())
        {
            var before = DiskMods.Snapshot(_kit.Game.Root);
            await ShowAsync(open);
            // O aviso já está lá antes de segurar, e segurar assim mesmo diz que nada mudou.
            Assert.Equal("O Stellar Blade está aberto. Feche o jogo antes de confirmar.", Assert.Single(Errors()));

            await Screen.HoldAsync((string)Button.Content!);

            Assert.False(Shell.IsFree, $"A janela fechou: {what}.");
            Assert.Equal("O Stellar Blade está aberto, e nada foi mudado. Feche o jogo e confirme de novo.", Assert.Single(Errors()));
            Assert.Equal(before, DiskMods.Snapshot(_kit.Game.Root));
            CloseDialogs();
        }

    }

    /// <summary>O aviso acompanha o jogo com a confirmação aberta, sem ninguém tocar nela, e não tira da tela o recado de outra coisa.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task O_aviso_do_jogo_aberto_aparece_e_some_sozinho()
    {
        const string Warning = "O Stellar Blade está aberto. Feche o jogo antes de confirmar.";
        await StartAsync();
        Shell.GameCheckInterval = TimeSpan.FromMilliseconds(20);
        await ShowAsync("instalar um download");
        Assert.Empty(Errors());

        _platform!.IsGameRunning = true;
        await UntilAsync(() => Errors().Any());
        Assert.Equal(Warning, Assert.Single(Errors()));
        Screen.Save("59-jogo-aberto-antes-de-segurar");

        Shell.Fail(new InvalidOperationException("OUTRO"));
        Screen.Pump();
        Assert.Equal(2, Errors().Count());
        Shell.Notice = null;

        // O de quem segurou continua enquanto o jogo está aberto, e sai com ele.
        await Screen.HoldAsync((string)Button.Content!);
        for (var i = 0; i < 5; i++) await TickAsync();
        Assert.Equal("O Stellar Blade está aberto, e nada foi mudado. Feche o jogo e confirme de novo.", Assert.Single(Errors()));
        _platform.IsGameRunning = false;
        await UntilAsync(() => !Errors().Any());

        // Fechada a confirmação, ninguém mais pergunta pelo jogo.
        CloseDialogs();
        await Task.Delay(100, TestContext.Current.CancellationToken);
        var asked = 0;
        _platform.WhenAsked = () => asked++;
        await Task.Delay(100, TestContext.Current.CancellationToken);
        Screen.Pump();
        Assert.Equal(0, asked);
        Screen.AssertNoBindingErrors();

        async Task UntilAsync(Func<bool> isDone)
        {
            while (!isDone()) await TickAsync();
        }
    }

    /// <summary>Os erros no cartão do botão.</summary>
    private IEnumerable<string?> Errors() => Screen.All<ContentControl>(c => c.Classes.Contains("notice") && c.Classes.Contains("error") && c.FindAncestorOfType<ConfirmationCard>() is not null)
        .Select(c => (c.Content as SelectableTextBlock)?.Text);

    [AvaloniaFact(Timeout = 60000)]
    public async Task O_leitor_de_tela_confirma_direto()
    {
        await StartAsync();
        await ShowAsync("instalar um download");

        var peer = ControlAutomationPeer.CreatePeerForElement(Button);
        Assert.Equal("Segure para instalar", peer.GetName());
        ((IInvokeProvider)peer).Invoke();
        await Screen.WaitAsync();

        Assert.True(Shell.IsFree);
        Assert.Single(_kit.Installed);
    }

    /// <summary>Só apagar não tem volta. Enquanto falta uma escolha, no lugar do anel há um cadeado.</summary>
    [AvaloniaFact(Timeout = 120000)]
    [Triggers("ConfirmationCard", "Classes.final")]
    public async Task So_o_botao_de_apagar_e_vermelho_e_o_bloqueado_tem_um_cadeado()
    {
        await StartAsync();
        foreach (var (what, open) in Dialogs())
        {
            await ShowAsync(open);
            Assert.Equal((what, what == "apagar um mod"), (what, IsRed()));
            Assert.Equal((what, true, false), (what, IsShown<Arc>(), IsShown<Shape>()));
            if (Shell.DeleteDialog is { } delete)
            {
                delete.AcceptsLoss = false;
                Screen.Pump();
                Assert.True(IsRed());
                Assert.Equal((false, true), (IsShown<Arc>(), IsShown<Shape>()));
            }
            CloseDialogs();
        }

        bool IsShown<T>()
            where T : Control => Button.GetVisualDescendants().OfType<T>().Any(c => c.IsEffectivelyVisible);

        // A cor em que o contorno saiu, no meio do lado esquerdo.
        bool IsRed()
        {
            var edge = Button.TranslatePoint(new Point(0.5, Button.Bounds.Height / 2), Screen.Window)!.Value;
            var color = Contrast.ColorsAt(Screen.Window, [edge])[0];
            return color.R > color.G + 60 && color.R > color.B + 60;
        }
    }

    private async Task StartAsync()
    {
        await FillAsync();
        await OpenAsync(LanguageCollection.All, "pt-BR");
    }

    private Task ShowAsync(string what) => ShowAsync(Dialogs().Single(d => d.What == what).Open);

    private async Task ShowAsync(Func<Task> open)
    {
        await open();
        // A pergunta sobre os mods que faltam vem antes da confirmação, e não muda nada.
        if (Shell.MissingDialog is { } missing) await missing.GoOnCommand.ExecuteAsync(null);
        if (Shell.DeleteDialog is { } delete) delete.AcceptsLoss = true;
        await Screen.WaitAsync();
    }

    private void Press(HoldButton button, PhysicalKey? key)
    {
        if (key is { } held)
        {
            button.Focus(NavigationMethod.Tab);
            Screen.Window.KeyPressQwerty(held, RawInputModifiers.None);
            return;
        }
        var center = Screen.CenterOf(button);
        Screen.Window.MouseMove(center);
        Screen.Window.MouseDown(center, MouseButton.Left);
    }

    private void Release(HoldButton button, PhysicalKey? key)
    {
        if (key is { } held) Screen.Window.KeyReleaseQwerty(held, RawInputModifiers.None);
        else Screen.Window.MouseUp(Screen.CenterOf(button), MouseButton.Left);
    }

    /// <summary>Outra janela passa à frente. Sem uma tela de verdade, só o aviso disso chega.</summary>
    private void Deactivate() =>
        ((EventHandler?)typeof(WindowBase).GetField("Deactivated", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Screen.Window))!.Invoke(Screen.Window, EventArgs.Empty);

    private async Task TickAsync()
    {
        await Task.Delay(20, TestContext.Current.CancellationToken);
        Screen.Pump();
    }
}

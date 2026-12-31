using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace SbModKit.App.Views;

/// <summary>
/// Um botão que só vale segurado até o fim, com o mouse, Enter ou Espaço: um clique não faz nada. Soltar, sair de cima dele, ir para
/// outra janela ou o botão ficar bloqueado cancela. Um leitor de tela, que não tem como segurar, o aciona direto: ele chama o
/// <see cref="Button.OnClick"/>, e só os caminhos do mouse e do teclado mudam aqui.
/// </summary>
public sealed class HoldButton : Button
{
    public static readonly DirectProperty<HoldButton, double> SweepProperty = AvaloniaProperty.RegisterDirect<HoldButton, double>(nameof(Sweep), b => b.Sweep);

    /// <summary>O máximo que conta de uma vez. Se a janela travar, quem deu só um clique ainda não tem como ter avisado que soltou.</summary>
    private static readonly TimeSpan LongestStep = TimeSpan.FromMilliseconds(50);

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(16) };

    /// <summary>As teclas apertadas na janela. Uma tecla segurada se repete, e só a primeira vez conta como apertar.</summary>
    private readonly HashSet<Key> _down = [];

    private bool _isRepeat;
    private TopLevel? _window;

    /// <summary>Quem segura: o ponteiro ou a tecla; nulo se ninguém.</summary>
    private object? _holder;

    private TimeSpan _held;
    private long _last;

    public HoldButton() => _timer.Tick += (_, _) => Advance();

    /// <summary>Quanto tempo é preciso segurar.</summary>
    public TimeSpan HoldTime { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>Quanto do anel já está cheio, em graus.</summary>
    public double Sweep
    {
        get;
        private set => SetAndRaise(SweepProperty, ref field, value);
    }

    protected override Type StyleKeyOverride => typeof(Button);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _window = TopLevel.GetTopLevel(this);
        // Antes de quem está com o teclado: a tecla que abriu a confirmação ainda pode estar apertada.
        _window?.AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel, handledEventsToo: true);
        _window?.AddHandler(KeyUpEvent, OnWindowKeyUp, RoutingStrategies.Tunnel, handledEventsToo: true);
        if (_window is WindowBase window) window.Deactivated += OnDeactivated;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Stop();
        _window?.RemoveHandler(KeyDownEvent, OnWindowKeyDown);
        _window?.RemoveHandler(KeyUpEvent, OnWindowKeyUp);
        if (_window is WindowBase window) window.Deactivated -= OnDeactivated;
        _window = null;
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e) => _isRepeat = !_down.Add(e.Key);

    private void OnWindowKeyUp(object? sender, KeyEventArgs e)
    {
        _down.Remove(e.Key);
        if (_holder is Key key && key == e.Key) Stop();
    }

    private void OnDeactivated(object? sender, EventArgs e)
    {
        // Dali em diante, a janela não fica sabendo do que é solto.
        _down.Clear();
        Stop();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Space)) return;
        e.Handled = true;
        if (!_isRepeat) Start(e.Key);
    }

    protected override void OnKeyUp(KeyEventArgs e) => e.Handled |= e.Key is Key.Enter or Key.Space;

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (e.Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed) return;
        e.Handled = true;
        Start(e.Pointer);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_holder is IPointer && !new Rect(Bounds.Size).Contains(e.GetPosition(this))) Stop();
    }

    // Soltar o mouse também passa por aqui.
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_holder is IPointer) Stop();
    }

    // Um botão que fica bloqueado também perde o teclado.
    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        Stop();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        // Outro comando é outro plano: o que se segurava era o de antes.
        if (change.Property == CommandProperty) Stop();
    }

    private void Start(object holder)
    {
        if (_holder is not null || !IsEffectivelyEnabled) return;
        _holder = holder;
        _held = TimeSpan.Zero;
        _last = Stopwatch.GetTimestamp();
        _timer.Start();
    }

    private void Stop()
    {
        _timer.Stop();
        _holder = null;
        Sweep = 0;
    }

    private void Advance()
    {
        var now = Stopwatch.GetTimestamp();
        var step = Stopwatch.GetElapsedTime(_last, now);
        _last = now;
        _held += step < LongestStep ? step : LongestStep;
        if (_held < HoldTime)
        {
            Sweep = 360 * (_held / HoldTime);
            return;
        }
        Stop();
        OnClick();
    }
}

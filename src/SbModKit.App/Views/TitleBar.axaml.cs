using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace SbModKit.App.Views;

/// <summary>A barra de título que a janela desenha no lugar da do Windows.</summary>
public sealed partial class TitleBar : UserControl
{
    private Window? _window;

    public TitleBar() => InitializeComponent();

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _window = TopLevel.GetTopLevel(this) as Window;
        _window?.PropertyChanged += OnWindowChanged;
        ShowState();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _window?.PropertyChanged -= OnWindowChanged;
        _window = null;
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>
    /// Ao apertar um botão, o Avalonia prende o mouse à janela, e o Windows então conta o soltar como um clique dentro dela. O menu da
    /// janela só abre se o botão direito for solto na barra de título: por isso ela solta o mouse já ao apertar.
    /// </summary>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.GetCurrentPoint(this).Properties.IsRightButtonPressed) e.Pointer.Capture(null);
    }

    /// <summary>A janela também é maximizada sem o botão, como ao ser encaixada no alto da tela.</summary>
    private void OnWindowChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Window.WindowStateProperty) ShowState();
    }

    private void ShowState()
    {
        var isMaximized = _window?.WindowState == WindowState.Maximized;
        MaximizeShape.Data = (Geometry?)this.FindResource(isMaximized ? "RestoreIcon" : "MaximizeIcon");
        AutomationProperties.SetName(Maximize, isMaximized ? Tr("Restore##window") : Tr("Maximize"));
    }

    private void OnMinimize(object? sender, RoutedEventArgs e) => _window?.WindowState = WindowState.Minimized;

    private void OnMaximize(object? sender, RoutedEventArgs e) => _window?.WindowState = _window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnClose(object? sender, RoutedEventArgs e) => _window?.Close();
}

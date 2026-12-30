using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using SbModKit.App.ViewModels;

namespace SbModKit.App.Views;

public sealed partial class MainWindow : Window
{
    private ShellViewModel? _shell;

    public MainWindow()
    {
        InitializeComponent();
        CreateView();
        // Um botão ou uma lista marcam o clique como tratado, e ele também conta.
        AddHandler(PointerPressedEvent, OnAnyPressed, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    private void CreateView() => Content = new ShellView();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        _shell?.LanguageChanged -= CreateView;
        _shell = DataContext as ShellViewModel;
        _shell?.LanguageChanged += CreateView;
    }

    /// <summary>
    /// Q e E passam de aba, e as outras teclas são as que o rodapé mostra. Com uma confirmação aberta ou algo em andamento, nenhuma
    /// vale: o Esc de uma confirmação é do botão dela. Num campo, Esc sai dele.
    /// </summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.KeyModifiers != KeyModifiers.None || _shell is not { IsFree: true, Page: { } page }) return;
        if (e.Key == Key.Escape && e.Source is TextBox) LeaveField();
        else if (IsTakenBy(e.Source)) return;
        else if (e.Key is Key.Q or Key.E) _shell.TurnPage(e.Key == Key.E ? 1 : -1);
        else if (page.Shortcuts.FirstOrDefault(s => s.Key == e.Key.ToString()) is { } shortcut)
        {
            if (shortcut.Command.CanExecute(shortcut.Parameter)) shortcut.Command.Execute(shortcut.Parameter);
        }
        else return;
        e.Handled = true;
    }

    /// <summary>Quem está com o teclado usa a tecla para outra coisa: um campo, para escrever, e uma lista ou um menu aberto, para escolher.</summary>
    private static bool IsTakenBy(object? source) => source is Visual visual && visual.GetSelfAndVisualAncestors().Any(v => v is TextBox or ComboBox { IsDropDownOpen: true } or PopupRoot or OverlayPopupHost);

    /// <summary>
    /// Um clique fora do campo sai dele, para as teclas voltarem a valer. O Avalonia só troca o cursor de lugar quando se clica em algo
    /// que o aceita, e um texto ou um lugar vazio não aceitam. O menu do próprio campo, como o de colar, não conta.
    /// </summary>
    private void OnAnyPressed(object? sender, PointerPressedEventArgs e)
    {
        if (FocusManager?.GetFocusedElement() is TextBox && !IsTakenBy(e.Source)) LeaveField();
    }

    private void LeaveField() => FocusManager?.Focus(null);

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (_shell?.CanClose() == false) e.Cancel = true;
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _shell?.Closed();
        base.OnClosed(e);
    }
}

using Avalonia.Controls;
using SbModKit.App.ViewModels;

namespace SbModKit.App.Views;

public sealed partial class MainWindow : Window
{
    private ShellViewModel? _shell;

    public MainWindow()
    {
        InitializeComponent();
        CreateView();
    }

    private void CreateView() => Content = new ShellView();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        _shell?.LanguageChanged -= CreateView;
        _shell = DataContext as ShellViewModel;
        _shell?.LanguageChanged += CreateView;
    }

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

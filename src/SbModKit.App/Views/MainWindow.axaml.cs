using Avalonia.Controls;
using SbModKit.App.ViewModels;

namespace SbModKit.App.Views;

public sealed partial class MainWindow : Window
{
    public MainWindow() => InitializeComponent();

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (DataContext is ShellViewModel shell && !shell.CanClose()) e.Cancel = true;
        base.OnClosing(e);
    }
}

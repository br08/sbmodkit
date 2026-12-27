using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using SbModKit.App.Services;
using SbModKit.App.ViewModels;
using SbModKit.App.Views;

namespace SbModKit.App;

public sealed class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow();
            var shell = new ShellViewModel(new DesktopPlatform(() => window));
            window.DataContext = shell;
            window.Opened += (_, _) => _ = shell.StartAsync();
            window.Deactivated += (_, _) => shell.Left();
            window.Activated += (_, _) => _ = shell.ReturnedAsync();
            desktop.MainWindow = window;
        }
        base.OnFrameworkInitializationCompleted();
    }
}

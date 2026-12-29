using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using SbModKit.App.Services;
using SbModKit.App.ViewModels;
using SbModKit.App.Views;
using SbModKit.Workspace;

namespace SbModKit.App;

public sealed class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // Antes da janela: os textos dela são lidos quando ela é criada.
            var languages = LanguageSetting.Load();
            Language.Current = languages.Chosen;
            var window = new MainWindow();
            var shell = new ShellViewModel(new DesktopPlatform(() => window, languages));
            window.DataContext = shell;
            window.Opened += (_, _) => _ = shell.StartAsync();
            window.Deactivated += (_, _) => shell.Left();
            window.Activated += (_, _) => _ = shell.ReturnedAsync();
            desktop.MainWindow = window;
        }
        base.OnFrameworkInitializationCompleted();
    }
}

using Avalonia.Controls;
using Avalonia.Input;
using SbModKit.App.ViewModels;

namespace SbModKit.App.Views;

public sealed partial class PackagesView : UserControl
{
    private PackagesViewModel? _packages;

    public PackagesView() => InitializeComponent();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        _packages?.NewestWanted -= ShowFirst;
        _packages = DataContext as PackagesViewModel;
        _packages?.NewestWanted += ShowFirst;
    }

    private void ShowFirst() => (List.Scroll as ScrollViewer)?.ScrollToHome();

    /// <summary>Abre o mod na tela Mods.</summary>
    private void OnItemDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: PackageItem package }) package.ShowModCommand.Execute(null);
    }

    private void OnNameDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: PackageItem { Rename: { IsOpen: false } rename } }) rename.StartCommand.Execute(null);
    }
}

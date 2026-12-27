using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using SbModKit.App.ViewModels;

namespace SbModKit.App.Views;

public sealed partial class PackagesView : UserControl
{
    private PackagesViewModel? _packages;

    public PackagesView() => InitializeComponent();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        _packages?.NewestWanted -= Scroller.ScrollToHome;
        _packages = DataContext as PackagesViewModel;
        _packages?.NewestWanted += Scroller.ScrollToHome;
    }

    /// <summary>Abre o mod na tela Mods. Dois cliques num botão ou no campo do nome continuam sendo só deles.</summary>
    private void OnItemDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is not Control { DataContext: PackageItem package } item || (e.Source as Visual)?.GetSelfAndVisualAncestors().TakeWhile(v => v != item).Any(v => v is Button or RenameView) == true) return;
        package.ShowModCommand.Execute(null);
    }
}

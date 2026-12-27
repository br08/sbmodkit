using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using SbModKit.App.ViewModels;

namespace SbModKit.App.Views;

public sealed partial class PackagesView : UserControl
{
    public PackagesView() => InitializeComponent();

    /// <summary>Abre o mod na tela Mods. Dois cliques num botão ou no campo do nome continuam sendo só deles.</summary>
    private void OnItemDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is not Control item || (e.Source as Visual)?.GetSelfAndVisualAncestors().TakeWhile(v => v != item).Any(v => v is Button or RenameView) == true) return;
        switch (item.DataContext)
        {
            case PackageItem package: package.ShowModCommand.Execute(null); break;
            case InstallationItem installation: installation.ShowModCommand.Execute(null); break;
        }
    }
}

using Avalonia.Controls;
using Avalonia.Input;
using SbModKit.App.ViewModels;

namespace SbModKit.App.Views;

public sealed partial class ModDetailView : UserControl
{
    public ModDetailView() => InitializeComponent();

    /// <summary>Abre o campo do nome. Com ele já aberto, o que foi digitado continua.</summary>
    private void OnNameDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is ModDetailViewModel { Rename: { IsOpen: false } rename }) rename.StartCommand.Execute(null);
    }

    /// <summary>Abre um dos mods que o pacote junta. O que não está mais no jogo não tem o que abrir.</summary>
    private void OnMergedModDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: MergedMod { Mod: { } mod } } && DataContext is ModDetailViewModel detail) detail.ShowSourceCommand.Execute(mod);
    }
}

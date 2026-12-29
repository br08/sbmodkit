using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using SbModKit.App.ViewModels;

namespace SbModKit.App.Views;

public sealed partial class ModDetailView : UserControl
{
    private string? _mod;

    public ModDetailView() => InitializeComponent();

    /// <summary>A mesma tela serve para todos os mods: sem isto, um abriria já rolado até onde o outro estava. Lido de novo, o mesmo mod fica onde está.</summary>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is not ModDetailViewModel { Item.Mod.Id: var mod } || mod == _mod) return;
        _mod = mod;
        Scroll.Offset = default;
    }

    /// <summary>Abre o campo do nome. Com ele já aberto, o que foi digitado continua.</summary>
    private void OnNameDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is ModDetailViewModel { Rename: { IsOpen: false } rename }) rename.StartCommand.Execute(null);
    }

    /// <summary>Com o grupo ao lado da lista, o clique o escolhe, e um segundo clique não o fecha: não haveria o que pôr no lugar.</summary>
    private void OnGroupClicked(object? sender, RoutedEventArgs e)
    {
        if (Side.IsVisible && sender is Control { DataContext: GroupViewModel group } && DataContext is ModDetailViewModel detail) detail.ShowOnly(group);
    }

    /// <summary>Abre um dos mods que o pacote junta. O que não está mais no jogo não tem o que abrir.</summary>
    private void OnMergedModDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: MergedMod { Mod: { } mod } } && DataContext is ModDetailViewModel detail) detail.ShowSourceCommand.Execute(mod);
    }
}

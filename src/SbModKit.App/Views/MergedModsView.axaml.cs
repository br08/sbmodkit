using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using SbModKit.App.ViewModels;

namespace SbModKit.App.Views;

/// <summary>Os mods de que um pacote é feito, um por linha, com o estado de cada um. Dois cliques abrem o mod.</summary>
public sealed partial class MergedModsView : UserControl
{
    public static readonly StyledProperty<IReadOnlyList<MergedMod>?> ModsProperty = AvaloniaProperty.Register<MergedModsView, IReadOnlyList<MergedMod>?>(nameof(Mods));

    public static readonly StyledProperty<ICommand?> CommandProperty = AvaloniaProperty.Register<MergedModsView, ICommand?>(nameof(Command));

    public MergedModsView() => InitializeComponent();

    public IReadOnlyList<MergedMod>? Mods
    {
        get => GetValue(ModsProperty);
        set => SetValue(ModsProperty, value);
    }

    /// <summary>Recebe o mod a abrir.</summary>
    public ICommand? Command
    {
        get => GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    private void OnDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: MergedMod { Mod: { } mod } }) Command?.Execute(mod);
    }
}

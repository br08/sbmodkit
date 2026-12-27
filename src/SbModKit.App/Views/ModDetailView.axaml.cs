using Avalonia.Controls;
using Avalonia.Input;
using SbModKit.App.ViewModels;

namespace SbModKit.App.Views;

public sealed partial class ModDetailView : UserControl
{
    public ModDetailView() => InitializeComponent();

    /// <summary>O mesmo que <b>Renomear…</b>. Com o campo já aberto, o que foi digitado nele continua.</summary>
    private void OnNameDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is ModDetailViewModel { Rename: { IsOpen: false } rename }) rename.StartCommand.Execute(null);
    }
}

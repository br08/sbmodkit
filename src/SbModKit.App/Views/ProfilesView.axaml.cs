using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace SbModKit.App.Views;

public sealed partial class ProfilesView : UserControl
{
    public ProfilesView() => InitializeComponent();

    /// <summary>Como em <see cref="RenameView"/>: ao abrir, o nome de agora já vem selecionado, e dá para digitar o novo.</summary>
    private void OnNameBoxChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != IsVisibleProperty || sender is not TextBox { IsVisible: true } box) return;
        Dispatcher.UIThread.Post(() =>
        {
            box.Focus();
            box.SelectAll();
        }, DispatcherPriority.Loaded);
    }
}

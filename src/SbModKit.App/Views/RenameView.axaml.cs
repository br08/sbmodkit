using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace SbModKit.App.Views;

public sealed partial class RenameView : UserControl
{
    public RenameView() => InitializeComponent();

    /// <summary>Ao abrir, o nome de agora já vem selecionado: dá para digitar o novo sem clicar no campo.</summary>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != IsVisibleProperty || !IsVisible) return;
        // O campo só aceita o foco depois de aparecer.
        Dispatcher.UIThread.Post(() =>
        {
            Box.Focus();
            Box.SelectAll();
        }, DispatcherPriority.Loaded);
    }
}

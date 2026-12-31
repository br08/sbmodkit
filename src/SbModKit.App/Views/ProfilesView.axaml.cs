using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using SbModKit.App.ViewModels;

namespace SbModKit.App.Views;

public sealed partial class ProfilesView : UserControl
{
    public ProfilesView() => InitializeComponent();

    /// <summary>O mesmo que o botão do perfil: abre a confirmação da troca.</summary>
    private void OnItemDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: ProfileItem { Tip: not null } profile }) profile.UseCommand.Execute(null);
    }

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

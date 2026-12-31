using Avalonia.Controls;
using SbModKit.App.ViewModels;

namespace SbModKit.App.Views;

public sealed partial class SharedView : UserControl
{
    public SharedView()
    {
        InitializeComponent();
        // A lista reaproveita os itens que saem da vista: o mesmo pode ser um título agora e um conjunto depois.
        List.ContainerPrepared += (_, e) => e.Container.Classes.Set("heading", List.Items[e.Index] is SharedHeading);
    }
}

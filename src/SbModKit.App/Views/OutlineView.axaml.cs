using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;
using SbModKit.App.ViewModels;

namespace SbModKit.App.Views;

public sealed partial class OutlineView : UserControl
{
    public OutlineView() => InitializeComponent();

    /// <summary>A linha inteira abre e fecha o nó, menos quando o usuário está selecionando o texto para copiar.</summary>
    private void OnRowTapped(object? sender, TappedEventArgs e)
    {
        if (sender is not Control { DataContext: OutlineRow { CanOpen: true } row } line) return;
        // A seta já faz isso sozinha.
        if (e.Source is Control source && source.FindAncestorOfType<ToggleButton>(includeSelf: true) is not null) return;
        if (line.GetVisualDescendants().OfType<SelectableTextBlock>().Any(t => !string.IsNullOrEmpty(t.SelectedText))) return;
        row.IsOpen = !row.IsOpen;
    }
}

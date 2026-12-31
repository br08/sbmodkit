using Avalonia;
using Avalonia.Controls;
using SbModKit.App.ViewModels;

namespace SbModKit.App.Views;

/// <summary>
/// Arruma o que há num <see cref="Diagram"/> em faixas, de cima para baixo, com as <see cref="DiagramLines"/> atrás.
/// </summary>
public sealed class DiagramPanel : Panel
{
    /// <summary>Com mais do que isto, a faixa passa para outra linha.</summary>
    private const int Across = 3;

    private const double WidestCell = 230;
    private const double LineGap = 14;
    private const double SmallestGap = 38;
    private const double LargestGap = 104;

    private readonly DiagramLines _lines = new() { ZIndex = -1, IsHitTestVisible = false };

    // Depois dos outros: os índices dos filhos de um painel são também os das coisas que ele desenha.
    public DiagramPanel()
    {
        VisualChildren.Add(_lines);
        // Sem isto, os estilos não chegariam a elas.
        LogicalChildren.Add(_lines);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsFinite(availableSize.Width) ? availableSize.Width : Across * WidestCell;
        var height = 0.0;
        foreach (var band in Bands())
        {
            var cell = CellOf(band, width);
            foreach (var child in band.SelectMany(line => line)) child.Measure(new Size(cell, double.PositiveInfinity));
            height += (height > 0 ? SmallestGap : 0) + HeightOf(band);
        }
        _lines.Measure(availableSize);
        return new Size(double.IsFinite(availableSize.Width) ? width : Math.Min(width, Across * WidestCell), height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var bands = Bands();
        var content = bands.Sum(HeightOf);
        var gap = bands.Count < 2 ? 0 : Math.Clamp((finalSize.Height - content) / (bands.Count - 1), SmallestGap, LargestGap);
        var y = Math.Max(0, (finalSize.Height - content - (gap * (bands.Count - 1))) / 2);
        foreach (var band in bands)
        {
            var cell = CellOf(band, finalSize.Width);
            foreach (var line in band)
            {
                var (x, height) = ((finalSize.Width - (cell * line.Count)) / 2, HeightOf(line));
                foreach (var child in line)
                {
                    child.Arrange(new Rect(x, y, cell, height));
                    x += cell;
                }
                y += height + LineGap;
            }
            y += gap - LineGap;
        }
        _lines.Arrange(new Rect(finalSize));
        _lines.InvalidateVisual();
        return finalSize;
    }

    /// <summary>As faixas, cada uma com as linhas dela: até três coisas numa, e quatro em duas de duas.</summary>
    private List<List<List<Control>>> Bands() =>
        [.. Children.Where(c => c.DataContext is DiagramNode).GroupBy(c => ((DiagramNode)c.DataContext!).Row).OrderBy(g => g.Key).Select(g => g.Chunk(g.Count() == 4 ? 2 : Across).Select(line => line.ToList()).ToList())];

    private static double CellOf(List<List<Control>> band, double width) => band[0].Count == 1 ? Math.Min(width, 2 * WidestCell) : Math.Min(width / band[0].Count, WidestCell);

    private static double HeightOf(List<List<Control>> band) => band.Sum(HeightOf) + (LineGap * (band.Count - 1));

    private static double HeightOf(List<Control> line) => line.Max(c => c.DesiredSize.Height);
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using SbModKit.App.ViewModels;

namespace SbModKit.App.Views;

/// <summary>As linhas de um <see cref="DiagramPanel"/>, de um hexágono a outro, o anel do mod que vale e os círculos do fundo. As cores estão no <c>Styles.axaml</c>.</summary>
public sealed class DiagramLines : Control
{
    public static readonly StyledProperty<IBrush?> StrongBrushProperty = AvaloniaProperty.Register<DiagramLines, IBrush?>(nameof(StrongBrush));

    public static readonly StyledProperty<IBrush?> HaloBrushProperty = AvaloniaProperty.Register<DiagramLines, IBrush?>(nameof(HaloBrush));

    public static readonly StyledProperty<IBrush?> LinkBrushProperty = AvaloniaProperty.Register<DiagramLines, IBrush?>(nameof(LinkBrush));

    public static readonly StyledProperty<IBrush?> RingBrushProperty = AvaloniaProperty.Register<DiagramLines, IBrush?>(nameof(RingBrush));

    static DiagramLines() => AffectsRender<DiagramLines>(StrongBrushProperty, HaloBrushProperty, LinkBrushProperty, RingBrushProperty);

    /// <summary>As linhas do mod que vale.</summary>
    public IBrush? StrongBrush
    {
        get => GetValue(StrongBrushProperty);
        set => SetValue(StrongBrushProperty, value);
    }

    public IBrush? HaloBrush
    {
        get => GetValue(HaloBrushProperty);
        set => SetValue(HaloBrushProperty, value);
    }

    /// <summary>As outras linhas.</summary>
    public IBrush? LinkBrush
    {
        get => GetValue(LinkBrushProperty);
        set => SetValue(LinkBrushProperty, value);
    }

    /// <summary>Os círculos do fundo, que são só enfeite.</summary>
    public IBrush? RingBrush
    {
        get => GetValue(RingBrushProperty);
        set => SetValue(RingBrushProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (this.GetVisualParent() is not DiagramPanel { DataContext: Diagram diagram } panel) return;
        var places = panel.Children.Where(c => c.DataContext is DiagramNode).Select(c => (Node: (DiagramNode)c.DataContext!, Icon: c.GetVisualDescendants().OfType<HexIcon>().FirstOrDefault(i => i.IsVisible)))
            .Where(c => c.Icon is not null).ToDictionary(c => c.Node, c => new Rect(c.Icon!.Bounds.Size).TransformToAABB(c.Icon.TransformToVisual(this)!.Value));
        if (places.Count == 0) return;

        var middle = new Point(Bounds.Width / 2, (places.Values.Min(p => p.Center.Y) + places.Values.Max(p => p.Center.Y)) / 2);
        var reach = Math.Min(places.Values.Max(p => p.Center.Y) - middle.Y, middle.X - 1);
        var ring = new Pen(RingBrush, 1, new DashStyle([4, 5], 0));
        foreach (var share in new[] { 0.42, 0.72, 1.0 }) context.DrawEllipse(null, ring, middle, reach * share, reach * share);

        var (halo, strong, weak) = (new Pen(HaloBrush, 6, lineCap: PenLineCap.Round), new Pen(StrongBrush, 2), new Pen(LinkBrush, 1.2, new DashStyle([5, 4], 0)));
        // As cheias por cima das outras.
        foreach (var link in diagram.Links.OrderBy(l => l.IsStrong))
        {
            if (!places.TryGetValue(link.From, out var from) || !places.TryGetValue(link.To, out var to)) continue;
            var way = to.Center - from.Center;
            var length = Math.Sqrt((way.X * way.X) + (way.Y * way.Y));
            if (length < 1) continue;
            // De borda a borda dos hexágonos: por dentro deles, a linha passaria por trás do desenho.
            var (start, end) = (from.Center + (way * (ReachOf(link.From, from) / length)), to.Center - (way * (ReachOf(link.To, to) / length)));
            if (link.IsStrong) context.DrawLine(halo, start, end);
            context.DrawLine(link.IsStrong ? strong : weak, start, end);
        }
        foreach (var (node, place) in places.Where(p => p.Key.IsWinner))
        {
            foreach (var pen in new[] { halo, strong }) context.DrawEllipse(null, pen, place.Center, ReachOf(node, place), ReachOf(node, place));
        }

        // O que vale tem um anel em volta.
        static double ReachOf(DiagramNode node, Rect place) => (place.Width / 2) + (node.IsWinner ? 7 : 0);
    }
}

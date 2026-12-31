using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using SbModKit.App.ViewModels;

namespace SbModKit.App.Views;

/// <summary>
/// O desenho de uma <see cref="WheelViewModel"/>, atrás dos conflitos dela: o aro, o setor do escolhido, as linhas entre os da mesma
/// família e um ponto por mudança que se junta sozinha. Na próxima roda, que só aparece na borda, saem os círculos, os pontos e os conflitos, sem desenho dentro. As
/// cores estão no <c>Styles.axaml</c>.
/// </summary>
public sealed class WheelFace : Control
{
    /// <summary>Um setor nunca passa disto, em radianos: com um conflito só, ele tomaria a roda inteira.</summary>
    private const double WidestSector = Math.PI / 3;

    public static readonly StyledProperty<IBrush?> FillProperty = AvaloniaProperty.Register<WheelFace, IBrush?>(nameof(Fill));

    public static readonly StyledProperty<IBrush?> RimProperty = AvaloniaProperty.Register<WheelFace, IBrush?>(nameof(Rim));

    public static readonly StyledProperty<IBrush?> GlowProperty = AvaloniaProperty.Register<WheelFace, IBrush?>(nameof(Glow));

    public static readonly StyledProperty<IBrush?> RingProperty = AvaloniaProperty.Register<WheelFace, IBrush?>(nameof(Ring));

    public static readonly StyledProperty<IBrush?> SectorProperty = AvaloniaProperty.Register<WheelFace, IBrush?>(nameof(Sector));

    public static readonly StyledProperty<IBrush?> HubProperty = AvaloniaProperty.Register<WheelFace, IBrush?>(nameof(Hub));

    public static readonly StyledProperty<IBrush?> DotProperty = AvaloniaProperty.Register<WheelFace, IBrush?>(nameof(Dot));

    public static readonly StyledProperty<IBrush?> FamilyProperty = AvaloniaProperty.Register<WheelFace, IBrush?>(nameof(Family));

    private WheelViewModel? _wheel;

    static WheelFace() => AffectsRender<WheelFace>(FillProperty, RimProperty, GlowProperty, RingProperty, SectorProperty, HubProperty, DotProperty, FamilyProperty);

    /// <summary>O fundo da roda; nulo na próxima, que não tem aro nem setor.</summary>
    public IBrush? Fill
    {
        get => GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public IBrush? Rim
    {
        get => GetValue(RimProperty);
        set => SetValue(RimProperty, value);
    }

    public IBrush? Glow
    {
        get => GetValue(GlowProperty);
        set => SetValue(GlowProperty, value);
    }

    /// <summary>Os círculos de dentro, que são só enfeite.</summary>
    public IBrush? Ring
    {
        get => GetValue(RingProperty);
        set => SetValue(RingProperty, value);
    }

    /// <summary>O setor do conflito escolhido.</summary>
    public IBrush? Sector
    {
        get => GetValue(SectorProperty);
        set => SetValue(SectorProperty, value);
    }

    public IBrush? Hub
    {
        get => GetValue(HubProperty);
        set => SetValue(HubProperty, value);
    }

    public IBrush? Dot
    {
        get => GetValue(DotProperty);
        set => SetValue(DotProperty, value);
    }

    public IBrush? Family
    {
        get => GetValue(FamilyProperty);
        set => SetValue(FamilyProperty, value);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        _wheel?.PropertyChanged -= OnWheelChanged;
        _wheel = DataContext as WheelViewModel;
        _wheel?.PropertyChanged += OnWheelChanged;
        InvalidateVisual();
    }

    private void OnWheelChanged(object? sender, PropertyChangedEventArgs e) => InvalidateVisual();

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (_wheel is not { } wheel) return;
        var side = Math.Min(Bounds.Width, Bounds.Height);
        var (middle, radius) = (new Point(Bounds.Width / 2, Bounds.Height / 2), side / 2);
        var isNext = Fill is null;
        // O brilho fica por fora do aro, e tudo cabe no quadrado.
        var rim = isNext ? radius - 1 : radius - 12;
        if (!isNext)
        {
            foreach (var (width, reach) in new[] { (22.0, rim), (14.0, rim), (7.0, rim) }) context.DrawEllipse(null, new Pen(Glow, width), middle, reach, reach);
            context.DrawEllipse(Fill, new Pen(Rim, 2), middle, rim, rim);
            context.DrawEllipse(null, new Pen(Rim, 1.2), middle, rim - 12, rim - 12);
            context.DrawEllipse(null, new Pen(Ring, 5, new DashStyle([0.5, 1.7, 1.6, 2.6, 0.3, 1.4], 0)), middle, rim - 6, rim - 6);
        }
        if (Sector is not null && wheel.Selected is { } selected) DrawSector(wheel.Conflicts.ToList().IndexOf(selected), wheel.Conflicts.Count);

        var ring = isNext ? new Pen(Ring, 1, new DashStyle([2, 4], 0)) : new Pen(Ring, 1);
        foreach (var share in isNext ? new[] { 1, 0.72, 0.44 } : [0.82, 0.54]) context.DrawEllipse(null, ring, middle, radius * share - 1, radius * share - 1);
        var family = new Pen(Family, 1.5);
        for (var i = 0; i < wheel.Conflicts.Count; i++)
        {
            var next = (i + 1) % wheel.Conflicts.Count;
            if (next != i && (next > i || wheel.Conflicts.Count > 2) && wheel.Conflicts[i].Title == wheel.Conflicts[next].Title) context.DrawLine(family, At(i), At(next));
        }
        // Dois círculos alternados, entre os hexágonos e o aro.
        for (var i = 0; i < wheel.Dots; i++)
        {
            var angle = WheelLayout.AngleOf((2 * i) + 1, 2 * wheel.Dots);
            var reach = isNext ? radius * (i % 2 == 0 ? 0.86 : 0.58) : rim - (i % 2 == 0 ? 20 : 27);
            var at = middle + new Vector(Math.Sin(angle) * reach, -Math.Cos(angle) * reach);
            context.DrawEllipse(Glow, null, at, 5.5, 5.5);
            context.DrawEllipse(Dot, null, at, 3.2, 3.2);
        }
        if (isNext)
        {
            for (var i = 0; i < wheel.Conflicts.Count; i++) DrawHexagon(At(i), 11);
        }
        else context.DrawEllipse(Hub, new Pen(Rim, 1, new DashStyle([6, 4], 0)), middle, radius * WheelLayout.Hub, radius * WheelLayout.Hub);

        Point At(int index)
        {
            var (x, y) = WheelLayout.PlaceOf(index, wheel.Conflicts.Count, side);
            return middle + new Vector(x, y);
        }

        void DrawHexagon(Point at, double size)
        {
            var shape = new StreamGeometry();
            using (var draw = shape.Open())
            {
                draw.BeginFigure(at + new Vector(0, -size), isFilled: true);
                for (var corner = 1; corner < 6; corner++) draw.LineTo(at + new Vector(Math.Sin(corner * Math.PI / 3) * size, -Math.Cos(corner * Math.PI / 3) * size));
                draw.EndFigure(isClosed: true);
            }
            context.DrawGeometry(Hub, new Pen(Family, 1.2), shape);
        }

        void DrawSector(int index, int count)
        {
            if (index < 0) return;
            var half = Math.Min(2 * Math.PI / count, WidestSector) / 2;
            var (from, to, reach) = (WheelLayout.AngleOf(index, count) - half, WheelLayout.AngleOf(index, count) + half, rim - 13);
            var shape = new StreamGeometry();
            using (var draw = shape.Open())
            {
                draw.BeginFigure(middle, isFilled: true);
                draw.LineTo(middle + new Vector(Math.Sin(from) * reach, -Math.Cos(from) * reach));
                draw.ArcTo(middle + new Vector(Math.Sin(to) * reach, -Math.Cos(to) * reach), new Size(reach, reach), 0, isLargeArc: false, SweepDirection.Clockwise);
                draw.EndFigure(isClosed: true);
            }
            // O degradê é o da roda inteira: do escuro, no meio, ao laranja, no aro.
            using (context.PushGeometryClip(shape)) context.DrawEllipse(Sector, null, middle, reach, reach);
        }
    }
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using SbModKit.App.ViewModels;

namespace SbModKit.App.Views;

/// <summary>
/// Os nomes dos conflitos numa roda, um para cada família, em cima dos hexágonos da metade de cima e embaixo dos outros. Um que
/// encostaria em outro nome, num hexágono, no centro ou fora da roda não aparece: o do escolhido está sempre no título da tela.
/// </summary>
public sealed class WheelNames : Canvas
{
    /// <summary>Do centro do hexágono ao nome.</summary>
    private const double Distance = 25;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Write();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Write();
    }

    private void Write()
    {
        Children.Clear();
        var side = Math.Min(Bounds.Width, Bounds.Height);
        if (DataContext is not WheelViewModel { Conflicts: { Count: > 0 } conflicts } || side <= 0) return;
        var middle = new Point(Bounds.Width / 2, Bounds.Height / 2);
        var places = conflicts.Select((_, i) => WheelLayout.PlaceOf(i, conflicts.Count, side)).Select(p => middle + new Vector(p.X, p.Y)).ToList();
        var taken = places.Select(p => new Rect(p.X - 22, p.Y - 22, 44, 44)).ToList();

        // Os da mesma família são vizinhos: o nome vai no do meio.
        foreach (var family in conflicts.Select((c, i) => (c.Title, Index: i)).GroupBy(c => c.Title, StringComparer.OrdinalIgnoreCase))
        {
            var place = places[family.ElementAt(family.Count() / 2).Index];
            var plate = new Border { Classes = { "plate" }, Child = new TextBlock { Text = family.Key, FontSize = 15, FontWeight = FontWeight.SemiBold } };
            Children.Add(plate);
            plate.Measure(Size.Infinity);
            var size = plate.DesiredSize;
            var top = place.Y <= middle.Y ? place.Y - Distance - size.Height : place.Y + Distance;
            // Perto do aro, um nome comprido chega para dentro até caber.
            var spots = Enumerable.Range(0, 7).Select(step => new Rect(place.X - (size.Width / 2) + (Math.Sign(middle.X - place.X) * step * size.Width / 12), top, size.Width, size.Height));
            if (spots.Cast<Rect?>().FirstOrDefault(a => IsInside(a!.Value) && !taken.Any(t => t.Intersects(a.Value))) is not { } area)
            {
                Children.Remove(plate);
                continue;
            }
            taken.Add(area);
            (plate.Width, plate.Height) = (size.Width, size.Height);
            SetLeft(plate, area.X);
            SetTop(plate, area.Y);
        }

        bool IsInside(Rect area)
        {
            var corners = new[] { area.TopLeft, area.TopRight, area.BottomLeft, area.BottomRight }.Select(c => Length(c - middle)).ToList();
            // O ponto do nome mais perto do centro pode ser o meio de um lado.
            var nearest = new Vector(Math.Clamp(middle.X, area.X, area.Right) - middle.X, Math.Clamp(middle.Y, area.Y, area.Bottom) - middle.Y);
            return corners.Max() < (side / 2) - 14 && Length(nearest) > side / 2 * WheelLayout.Hub;
        }

        static double Length(Vector way) => Math.Sqrt((way.X * way.X) + (way.Y * way.Y));
    }
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using SbModKit.App.ViewModels;

namespace SbModKit.App.Views;

/// <summary>
/// Arruma os conflitos de uma roda em círculo, a partir do alto, no sentido do relógio. Eles continuam sendo os itens de uma lista, e
/// as setas passam de um a outro na mesma ordem.
/// </summary>
public sealed class WheelPanel : Panel, INavigableContainer
{
    public IInputElement? GetControl(NavigationDirection direction, IInputElement? from, bool wrap)
    {
        if (Children.Count == 0) return null;
        var at = from is Control control ? Children.IndexOf(control) : -1;
        return direction switch
        {
            NavigationDirection.First => Children[0],
            NavigationDirection.Last => Children[^1],
            NavigationDirection.Right or NavigationDirection.Down or NavigationDirection.Next => Children[(at + 1) % Children.Count],
            NavigationDirection.Left or NavigationDirection.Up or NavigationDirection.Previous => Children[(Math.Max(at, 0) + Children.Count - 1) % Children.Count],
            _ => null,
        };
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (var child in Children) child.Measure(new Size(WheelLayout.Cell, WheelLayout.Cell));
        return default;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var side = Math.Min(finalSize.Width, finalSize.Height);
        for (var i = 0; i < Children.Count; i++)
        {
            var (x, y) = WheelLayout.PlaceOf(i, Children.Count, side);
            Children[i].Arrange(new Rect((finalSize.Width / 2) + x - (WheelLayout.Cell / 2), (finalSize.Height / 2) + y - (WheelLayout.Cell / 2), WheelLayout.Cell, WheelLayout.Cell));
        }
        return finalSize;
    }
}

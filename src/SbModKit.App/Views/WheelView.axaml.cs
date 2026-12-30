using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using SbModKit.App.ViewModels;

namespace SbModKit.App.Views;

/// <summary>A roda à vista: o desenho, os conflitos em volta e, no centro, a tabela com a contagem.</summary>
public sealed partial class WheelView : UserControl
{
    public WheelView() => InitializeComponent();

    /// <summary>De que lado a roda entra: 1 da direita, a seguinte; -1 da esquerda, a anterior; 0 já no lugar.</summary>
    public void Enter(int side)
    {
        if (side == 0) return;
        var slide = new Animation
        {
            Duration = TimeSpan.FromMilliseconds(180),
            Easing = new CubicEaseOut(),
            Children =
            {
                new KeyFrame { Cue = new Cue(0), Setters = { new Setter(TranslateTransform.XProperty, side * 70.0) } },
                new KeyFrame { Cue = new Cue(1), Setters = { new Setter(TranslateTransform.XProperty, 0.0) } },
            },
        };
        _ = slide.RunAsync(this);
    }
}

/// <summary>Um painel quadrado, do maior lado que couber, com tudo no mesmo lugar.</summary>
public sealed class Square : Panel
{
    protected override Size MeasureOverride(Size availableSize)
    {
        // Dentro de uma rolagem a altura não tem fim: ele pede o mínimo, e cresce só até a altura que sobrar.
        var side = double.IsFinite(availableSize.Height) ? Math.Max(Math.Min(availableSize.Width, availableSize.Height), WheelLayout.Smallest) : WheelLayout.Smallest;
        foreach (var child in Children) child.Measure(new Size(side, side));
        return new Size(side, side);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var side = Math.Min(finalSize.Width, finalSize.Height);
        var area = new Rect((finalSize.Width - side) / 2, (finalSize.Height - side) / 2, side, side);
        foreach (var child in Children) child.Arrange(area);
        return finalSize;
    }
}

using Avalonia;
using Avalonia.Controls;

namespace SbModKit.App.Views;

/// <summary>
/// Uma rolagem que serve para um item de cada vez, como o que está aberto ao lado de uma lista. O Avalonia a deixa onde estava, e
/// outro item abriria já rolado. Com esta propriedade, ela volta ao começo quando o item é outro.
/// </summary>
public static class Scrolling
{
    /// <summary>O que identifica o item aberto.</summary>
    public static readonly AttachedProperty<string?> ItemProperty = AvaloniaProperty.RegisterAttached<ScrollViewer, string?>("Item", typeof(Scrolling));

    static Scrolling() => ItemProperty.Changed.AddClassHandler<ScrollViewer>((scroll, _) => scroll.Offset = default);

    public static string? GetItem(ScrollViewer scroll) => scroll.GetValue(ItemProperty);

    public static void SetItem(ScrollViewer scroll, string? value) => scroll.SetValue(ItemProperty, value);
}

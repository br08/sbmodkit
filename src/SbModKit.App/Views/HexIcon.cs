using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace SbModKit.App.Views;

/// <summary>O hexágono no começo de um item de lista, com o desenho do tipo dele. As cores e o desenho estão no <c>Styles.axaml</c>.</summary>
public sealed class HexIcon : TemplatedControl
{
    public static readonly StyledProperty<Geometry?> DataProperty = AvaloniaProperty.Register<HexIcon, Geometry?>(nameof(Data));

    /// <summary>De um nome, como <c>TableIcon</c>, ao desenho no <c>App.axaml</c>.</summary>
    public static readonly IValueConverter ByName = new FuncValueConverter<string?, Geometry?>(name => name is null ? null : (Geometry?)Application.Current!.FindResource(name));

    /// <summary>O traço, num quadrado de 24 pontos.</summary>
    public Geometry? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace SbModKit.App.Views;

/// <summary>
/// Um texto com as beiradas em tons da cor dele. A suavização de sempre usa os três pontos de cor da tela, e nos traços finos de um
/// título isso aparece como franjas verdes e vermelhas. O Avalonia só deixa trocá-la por código, texto por texto; com esta
/// propriedade, basta um estilo.
/// </summary>
public static class Smoothing
{
    public static readonly AttachedProperty<bool> IsPlainProperty = AvaloniaProperty.RegisterAttached<TextBlock, bool>("IsPlain", typeof(Smoothing));

    static Smoothing() => IsPlainProperty.Changed.AddClassHandler<TextBlock>((text, change) =>
        TextOptions.SetTextRenderingMode(text, change.GetNewValue<bool>() ? TextRenderingMode.Antialias : TextRenderingMode.Unspecified));

    public static bool GetIsPlain(TextBlock text) => text.GetValue(IsPlainProperty);

    public static void SetIsPlain(TextBlock text, bool value) => text.SetValue(IsPlainProperty, value);
}

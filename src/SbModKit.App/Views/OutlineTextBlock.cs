using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace SbModKit.App.Views;

/// <summary>
/// Uma linha da árvore, em que um número é maior que o resto. Para trocar a cor do que está selecionado, o Avalonia refaz cada trecho no
/// tamanho da linha: os números encolheriam debaixo do mouse, e a linha poderia quebrar em outro lugar. Aqui ela fica como está, e o
/// pedaço selecionado é pintado de novo por cima.
/// </summary>
public sealed class OutlineTextBlock : SelectableTextBlock
{
    /// <summary>Sem uma cor para o que está selecionado, o Avalonia não refaz nada.</summary>
    public OutlineTextBlock() => SelectionForegroundBrush = null;

    protected override Type StyleKeyOverride => typeof(SelectableTextBlock);

    protected override void RenderTextLayout(DrawingContext context, Point origin)
    {
        base.RenderTextLayout(context, origin);
        var (start, end) = (Math.Min(SelectionStart, SelectionEnd), Math.Max(SelectionStart, SelectionEnd));
        if (start == end || SelectionBrush is not { } highlight || this.FindResource("TextControlSelectionForeground") is not IBrush ink) return;

        foreach (var line in TextLayout.HitTestTextRange(start, end - start))
        {
            // O mesmo retângulo que o Avalonia pintou atrás das letras.
            var area = PixelRect.FromRect(line, 1).ToRect(1).Translate(origin);
            using var clip = context.PushClip(area);
            context.FillRectangle(highlight, area);
            foreach (var (letters, place) in Letters.Of(TextLayout, origin))
            {
                using var move = context.PushTransform(place);
                context.DrawGlyphRun(ink, letters);
            }
        }
    }
}

using Avalonia;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace SbModKit.App.Views;

/// <summary>As letras de um texto, cada trecho com o lugar em que o Avalonia o desenha, para desenhá-las outra vez de outro jeito.</summary>
internal static class Letters
{
    public static IEnumerable<(GlyphRun Letters, Matrix Place)> Of(TextLayout layout, Point origin)
    {
        var top = origin.Y;
        foreach (var line in layout.TextLines)
        {
            var left = origin.X + line.Start;
            foreach (var run in line.TextRuns.OfType<DrawableTextRun>())
            {
                if (run is ShapedTextRun shaped) yield return (shaped.GlyphRun, Matrix.CreateTranslation(left, top + line.Baseline - run.Baseline));
                left += run.Size.Width;
            }
            top += line.Height;
        }
    }
}

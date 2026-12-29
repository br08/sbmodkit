using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace SbModKit.App.Views;

/// <summary>
/// Um título com o halo azul do jogo. O halo é o contorno das letras em traços cada vez mais largos e mais fracos: um desfoque
/// de verdade seria refeito a cada quadro.
/// </summary>
public sealed class HaloTextBlock : SelectableTextBlock
{
    private static readonly Pen[] Halo = [.. new[] { (18, 0.04), (13, 0.05), (9, 0.08), (6, 0.12), (3.5, 0.18), (1.8, 0.3) }
        .Select(ring => new Pen(new SolidColorBrush(Color.FromRgb(0x2B, 0x8C, 0xFF), ring.Item2).ToImmutable(), ring.Item1, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round))];

    static HaloTextBlock() => ClipToBoundsProperty.OverrideDefaultValue<HaloTextBlock>(false);

    protected override Type StyleKeyOverride => typeof(SelectableTextBlock);

    protected override void RenderTextLayout(DrawingContext context, Point origin)
    {
        var top = origin.Y;
        foreach (var line in TextLayout.TextLines)
        {
            var left = origin.X + line.Start;
            foreach (var run in line.TextRuns.OfType<DrawableTextRun>())
            {
                if (run is ShapedTextRun shaped)
                {
                    using var _ = context.PushTransform(Matrix.CreateTranslation(left, top + line.Baseline - run.Baseline));
                    var letters = shaped.GlyphRun.BuildGeometry();
                    foreach (var pen in Halo) context.DrawGeometry(null, pen, letters);
                }
                left += run.Size.Width;
            }
            top += line.Height;
        }
        base.RenderTextLayout(context, origin);
    }
}

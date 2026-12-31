using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace SbModKit.App.Views;

/// <summary>
/// Um título com o halo azul do jogo. O halo é o contorno das letras em traços cada vez mais largos e mais fracos: um desfoque
/// de verdade seria refeito a cada quadro.
/// </summary>
public sealed class HaloTextBlock : SelectableTextBlock
{
    /// <summary>A largura e a força de cada traço, na cor do <c>Palette.axaml</c>.</summary>
    private Pen[] Halo => field ??= [.. new[] { (18, 0.04), (13, 0.05), (9, 0.08), (6, 0.12), (3.5, 0.18), (1.8, 0.3) }
        .Select(ring => new Pen(new SolidColorBrush(((ISolidColorBrush)this.FindResource("NameHaloBrush")!).Color, ring.Item2).ToImmutable(), ring.Item1, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round))];

    static HaloTextBlock() => ClipToBoundsProperty.OverrideDefaultValue<HaloTextBlock>(false);

    protected override Type StyleKeyOverride => typeof(SelectableTextBlock);

    protected override void RenderTextLayout(DrawingContext context, Point origin)
    {
        foreach (var (letters, place) in Letters.Of(TextLayout, origin))
        {
            using var _ = context.PushTransform(place);
            var outline = letters.BuildGeometry();
            foreach (var pen in Halo) context.DrawGeometry(null, pen, outline);
        }
        base.RenderTextLayout(context, origin);
    }
}

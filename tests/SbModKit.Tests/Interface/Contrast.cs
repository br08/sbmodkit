using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Data;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SbModKit.App.Views;

namespace SbModKit.Tests.Interface;

/// <summary>
/// O contraste do que se lê com o que está atrás, pela conta da WCAG: 4,5 para 1 no texto, 3 para 1 nos ícones e nos contornos.
/// O fundo é o que a janela desenhou de fato, com a imagem, os cartões translúcidos e os halos: a tela é desenhada também sem os
/// textos e os ícones, e a cor de cada um é comparada com os pontos que ficam embaixo dele.
/// </summary>
internal static class Contrast
{
    public const double Text = 4.5;
    public const double Shape = 3;

    /// <summary>O lado do quadrado em que o fundo é medido. Uma estrela de um ponto não esconde uma letra; uma faixa clara, sim.</summary>
    private const int Block = 8;

    /// <inheritdoc cref="Measure(IReadOnlyList{Visual}, Func{Control, bool}?)" />
    public static (int Seen, IReadOnlyList<string> Problems) Measure(Visual root, Func<Control, bool>? where = null) => Measure([root], where);

    /// <summary>O que fica abaixo do mínimo dentro destas partes de uma janela, com o texto, a medida e as cores.</summary>
    /// <param name="where">Só isto é medido; nulo para tudo.</param>
    public static (int Seen, IReadOnlyList<string> Problems) Measure(IReadOnlyList<Visual> roots, Func<Control, bool>? where = null)
    {
        var window = TopLevel.GetTopLevel(roots[0])!;
        Settle(window);
        var visible = roots.SelectMany(r => r.GetVisualDescendants()).OfType<Control>().Where(c => c.IsEffectivelyVisible).ToList();
        var measured = visible.Where(c => where?.Invoke(c) ?? true).ToList();
        var inks = measured.SelectMany(c => InksOf(c, window)).ToList();
        var outlined = measured.Where(HasOutline).Select(c => (Control: c, Area: AreaOf(c, window, c.Bounds.Size))).Where(o => o.Area.Height > 0).ToList();

        var full = Picture.Of(window);
        var behind = Behind(window, visible.Where(c => c is TextBlock or TextPresenter or Avalonia.Controls.Shapes.Path));

        var problems = new List<string>();
        var seen = 0;
        foreach (var ink in inks)
        {
            if (behind.Worst(ink) is not { } worst) continue;
            seen++;
            if (worst.Ratio < ink.Minimum) problems.Add($"{ink.Name}: {worst.Ratio:0.00} para 1, com {ink.Color} sobre {worst.Behind}");
        }
        foreach (var (control, area) in outlined)
        {
            if (full.Edge(area) is not { } ratio) continue;
            seen++;
            if (ratio < Shape) problems.Add($"contorno de {control.TemplatedParent?.GetType().Name} \"{NameOf(control)}\": {ratio:0.00} para 1");
        }
        return (seen, problems);
    }

    /// <summary>
    /// O contorno que o teclado põe no que está em foco: o menor contraste das duas linhas dele, a azul e a escura, nos lados que a
    /// rolagem não corta, e quantos pontos do que está escrito ou marcado ele cobre, no controle e nos vizinhos.
    /// </summary>
    public static (double Ratio, int Covered) MeasureFocus(Border outline, Control focused)
    {
        var window = TopLevel.GetTopLevel(focused)!;
        var area = new Rect(outline.Bounds.Size).TransformToAABB(outline.TransformToVisual(window)!.Value);
        var room = focused.GetVisualAncestors().OfType<ScrollContentPresenter>().Aggregate(new Rect(window.ClientSize), (rest, scroll) => rest.Intersect(new Rect(scroll.Bounds.Size).TransformToAABB(scroll.TransformToVisual(window)!.Value)));
        var full = Picture.Of(window);
        var hidden = outline.SetValue(Visual.OpacityProperty, 0, BindingPriority.Animation);
        var plain = Picture.Of(window);
        var behind = Behind(window, window.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c is TextBlock or TextPresenter or Avalonia.Controls.Shapes.Shape or Border { Name: "NormalRectangle" or "SwitchTrack" or "SwitchKnob" }));
        hidden?.Dispose();

        var (left, top, right, bottom) = ((int)Math.Round(area.X), (int)Math.Round(area.Y), (int)Math.Round(area.Right) - 1, (int)Math.Round(area.Bottom) - 1);
        var (x, y) = ((left + right) / 2, (top + bottom) / 2);
        var sides = new[] { (X: left, Y: y, Dx: 1, Dy: 0), (X: right, Y: y, Dx: -1, Dy: 0), (X: x, Y: top, Dx: 0, Dy: 1), (X: x, Y: bottom, Dx: 0, Dy: -1) }.Where(s => room.Contains(new Point(s.X, s.Y)));
        // Da linha azul, que tem dois pontos, à escura, encostada nela por dentro.
        var ratio = sides.Min(s => Ratio(full.At(s.X + s.Dx, s.Y + s.Dy), full.At(s.X + (2 * s.Dx), s.Y + (2 * s.Dy))));
        var covered = Enumerable.Range(top, bottom - top + 1).SelectMany(row => Enumerable.Range(left, right - left + 1).Select(column => (X: column, Y: row))).Where(p => room.Contains(new Point(p.X, p.Y)))
            .Count(p => Ratio(plain.At(p.X, p.Y), behind.At(p.X, p.Y)) > 2 && Distance(full.At(p.X, p.Y), plain.At(p.X, p.Y)) > 8);
        return (ratio, covered);
    }

    /// <summary>O menor contraste de uma peça de uma cor só, como a parte que anda de uma barra, com o que está logo fora dela, de cada lado.</summary>
    public static double MeasurePiece(Control piece)
    {
        var window = TopLevel.GetTopLevel(piece)!;
        var area = AreaOf(piece, window, piece.Bounds.Size);
        var (x, y) = ((int)area.Center.X, (int)area.Center.Y);
        var picture = Picture.Of(window);
        return new[] { ((int)area.X - 3, y), ((int)area.Right + 2, y), (x, (int)area.Y - 3), (x, (int)area.Bottom + 2) }.Min(p => Ratio(picture.At(x, y), picture.At(p.Item1, p.Item2)));
    }

    /// <summary>Que parte da janela é escura: os pontos que texto branco deixaria ler, com folga.</summary>
    public static double ShareOfDark(TopLevel window) => Picture.Of(window).ShareOf(color => Ratio(color, Colors.White) > 7);

    /// <summary>A cor de cada um destes pontos da janela, como foi desenhado.</summary>
    public static IReadOnlyList<Color> ColorsAt(TopLevel window, IEnumerable<Point> points)
    {
        var picture = Picture.Of(window);
        return [.. points.Select(p => picture.At((int)p.X, (int)p.Y))];
    }

    /// <summary>A cor do que há atrás destes textos em cada um destes pontos.</summary>
    public static IReadOnlyList<Color> ColorsBehind(TopLevel window, IEnumerable<Control> texts, IEnumerable<Point> points)
    {
        var picture = Behind(window, texts);
        return [.. points.Select(p => picture.At((int)p.X, (int)p.Y))];
    }

    /// <summary>A janela sem estes textos e ícones. O halo de um nome é desenhado por ele, e fica: é sobre o halo que as letras são lidas.</summary>
    private static Picture Behind(TopLevel window, IEnumerable<Control> inks)
    {
        var hidden = inks.Select(c => c is HaloTextBlock ? c.SetValue(TextBlock.ForegroundProperty, Brushes.Transparent, BindingPriority.Animation) : c.SetValue(Visual.OpacityProperty, 0, BindingPriority.Animation)).ToList();
        var picture = Picture.Of(window);
        foreach (var change in hidden) change?.Dispose();
        return picture;
    }

    /// <summary>
    /// Um texto comparado com a mistura da tinta com o que está atrás dele: em quantos pontos há mais tinta que fundo, e quanto o ponto
    /// mais estranho se afasta, em algum canal, da mistura mais parecida com ele.
    /// </summary>
    public static (int Inked, int Farthest) MixOf(TextBlock text, Color ink)
    {
        var window = TopLevel.GetTopLevel(text)!;
        var area = AreaOf(text, window, text.Bounds.Size);
        var full = Picture.Of(window);
        var hidden = text.SetValue(Visual.OpacityProperty, 0, BindingPriority.Animation);
        var behind = Picture.Of(window);
        hidden?.Dispose();

        var (inked, farthest) = (0, 0.0);
        for (var y = (int)area.Y; y < (int)area.Bottom; y++)
        {
            for (var x = (int)area.X; x < (int)area.Right; x++)
            {
                var (drawn, back) = (full.At(x, y), behind.At(x, y));
                (double Drawn, double Ink)[] channels = [(drawn.R - back.R, ink.R - back.R), (drawn.G - back.G, ink.G - back.G), (drawn.B - back.B, ink.B - back.B)];
                var share = Math.Clamp(channels.Sum(c => c.Drawn * c.Ink) / channels.Sum(c => c.Ink * c.Ink), 0, 1);
                if (share > 0.5) inked++;
                farthest = Math.Max(farthest, channels.Max(c => Math.Abs(c.Drawn - (share * c.Ink))));
            }
        }
        return (inked, (int)Math.Round(farthest));
    }

    /// <summary>
    /// Cada trecho destes textos depois de selecionado, com as cores que saem na tela: atrás, a que mais aparece no lugar dele, e na
    /// tinta, a que mais contrasta com ela. A que o código pede não entra na conta, porque a seleção é pintada à parte. No fim, nada
    /// fica selecionado.
    /// </summary>
    /// <param name="texts">Textos que se pode copiar, ou o texto de um campo.</param>
    public static IReadOnlyList<Selection> Select(TopLevel window, IReadOnlyList<Control> texts)
    {
        var parts = texts.SelectMany(text => PartsOf(text, window)).ToList();
        foreach (var text in texts) SetSelected(text, true);
        var picture = Picture.Of(window);
        foreach (var text in texts) SetSelected(text, false);

        return [.. parts.Select(part =>
        {
            var colors = part.Points.Select(p => picture.At((int)p.X, (int)p.Y)).CountBy(c => c).ToList();
            var behind = colors.MaxBy(c => c.Value).Key;
            return new Selection(part.Owner, part.Run, part.Text, behind, colors.MaxBy(c => Ratio(c.Key, behind)).Key);
        })];
    }

    /// <summary>Seleciona o texto inteiro, ou nada dele. O de um campo só aparece selecionado com o teclado no campo.</summary>
    public static void SetSelected(Control text, bool isSelected)
    {
        switch (text)
        {
            case SelectableTextBlock block when isSelected: block.SelectAll(); break;
            case SelectableTextBlock block: block.ClearSelection(); break;
            case TextPresenter { TemplatedParent: TextBox field }:
                field.Focus();
                if (isSelected) field.SelectAll();
                else field.ClearSelection();
                break;
            default: throw new InvalidOperationException($"{text.GetType().Name} não se seleciona.");
        }
    }

    /// <summary>Os trechos de um texto que aparecem na janela, cada um com os pontos do lugar dele, sem as linhas cortadas pela rolagem.</summary>
    public static IEnumerable<Part> PartsOf(Control text, TopLevel window)
    {
        var (layout, corner) = text is TextPresenter field ? (field.TextLayout, default) : ((TextBlock)text).TextLayout is var l && ((TextBlock)text).Padding is var padding ? (l, new Point(padding.Left, padding.Top)) : default;
        IEnumerable<(Run? Run, string Text)> runs = text switch
        {
            TextBlock { Inlines: { Count: > 0 } inlines } => inlines.OfType<Run>().Select(r => ((Run?)r, r.Text ?? "")),
            TextBlock block => [(null, block.Text ?? "")],
            _ => [(null, ((TextPresenter)text).Text ?? "")],
        };
        var visible = AreaOf(text, window, text.Bounds.Size);
        var toWindow = text.TransformToVisual(window)!.Value;
        var start = 0;
        foreach (var (run, written) in runs)
        {
            var points = string.IsNullOrWhiteSpace(written) ? [] : layout.HitTestTextRange(start, written.Length).Select(line => line.Translate(corner).TransformToAABB(toWindow).Intersect(visible)).Where(line => line.Height >= Block)
                .SelectMany(line => Enumerable.Range((int)Math.Ceiling(line.Y), (int)line.Bottom - (int)Math.Ceiling(line.Y)).SelectMany(y => Enumerable.Range((int)Math.Ceiling(line.X), Math.Max(0, (int)line.Right - (int)Math.Ceiling(line.X))).Select(x => new Point(x, y)))).ToList();
            start += written.Length;
            if (points.Count > 0) yield return new Part(text, run, written, points);
        }
    }

    /// <summary>A cor do bloco mais claro nesta parte da janela, comece ele onde começar.</summary>
    public static Color LightestBlock(TopLevel window, Rect area) => Picture.Of(window).Lightest(area);

    public static double Ratio(Color a, Color b) => Ratio(Luminance(a), Luminance(b));

    /// <summary>A maior diferença entre duas cores num dos três canais.</summary>
    public static int Distance(Color a, Color b) => Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B)));

    private static double Ratio(double a, double b) => (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);

    public static double Luminance(Color color)
    {
        return (0.2126 * Linear(color.R)) + (0.7152 * Linear(color.G)) + (0.0722 * Linear(color.B));

        static double Linear(byte channel) => channel / 255.0 is var c && c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    /// <summary>Cada cor com que um texto ou um ícone é escrito. Os trechos de um mesmo texto podem ter cores diferentes.</summary>
    private static IEnumerable<Ink> InksOf(Control control, TopLevel window)
    {
        var opacity = control.GetSelfAndVisualAncestors().Aggregate(1.0, (total, v) => total * v.Opacity);
        if (opacity == 0) return [];
        return control switch
        {
            TextBlock { Inlines.Count: > 0 } block => block.Inlines.OfType<Run>().Where(r => !string.IsNullOrWhiteSpace(r.Text)).Select(r => Make($"\"{r.Text}\"", r.Foreground, TextArea(block), Text)),
            TextBlock block when !string.IsNullOrWhiteSpace(block.Text) => [Make($"\"{block.Text}\"", block.Foreground, TextArea(block), Text)],
            TextPresenter { Text.Length: > 0 } field => [Make($"campo \"{field.Text}\"", field.Foreground, AreaOf(field, window, field.TextLayout.Width is var width ? new Size(width, field.Bounds.Height) : default), Text)],
            Avalonia.Controls.Shapes.Path path when path.Bounds.Width > 0 => [Make($"ícone de {NameOf(path)}", path.Stroke ?? path.Fill, AreaOf(path, window, path.Bounds.Size), Shape)],
            _ => [],
        };

        Rect TextArea(TextBlock block) => AreaOf(block, window, block.TextAlignment is TextAlignment.Left or TextAlignment.Start ? new Size(Math.Min(block.TextLayout.Width + block.Padding.Left, block.Bounds.Width), block.Bounds.Height) : block.Bounds.Size);

        Ink Make(string name, IBrush? brush, Rect area, double minimum) => brush is ISolidColorBrush { Color: var color } solid
            ? new Ink(name, Color.FromArgb((byte)Math.Round(color.A * solid.Opacity * opacity), color.R, color.G, color.B), area, minimum)
            : throw new InvalidOperationException($"{name} não tem uma cor só: {brush}");
    }

    /// <summary>
    /// Tudo o que desenha uma borda num botão, num campo ou numa lista que abre, seja qual for o nome da parte: de uma lista de
    /// nomes, já faltou um. Um botão só com um ícone ou uma seta não tem contorno: o que se vê é o ícone. O que está bloqueado não
    /// precisa de um.
    /// </summary>
    private static bool HasOutline(Control control)
    {
        if (control.TemplatedParent is not (Button or TextBox or ComboBox) || !control.IsEffectivelyEnabled || control.Opacity == 0) return false;
        return control switch
        {
            Border { Name: "SwitchTrack" or "SwitchKnob" } part => IsSeen(part.Background),
            Border border => border.BorderThickness != default && IsSeen(border.BorderBrush),
            ContentPresenter presenter => presenter.BorderThickness != default && IsSeen(presenter.BorderBrush),
            Shape shape and not Avalonia.Controls.Shapes.Path => IsSeen(shape.Stroke) || IsSeen(shape.Fill),
            _ => false,
        };

        static bool IsSeen(IBrush? brush) => brush is not null and not ISolidColorBrush { Color.A: 0 };
    }

    /// <summary>A parte do controle que aparece na janela, sem o que a rolagem corta.</summary>
    private static Rect AreaOf(Control control, TopLevel window, Size size)
    {
        if (control.TransformToVisual(window) is not { } toWindow) return default;
        var area = new Rect(size).TransformToAABB(toWindow).Intersect(new Rect(window.ClientSize));
        foreach (var clip in control.GetVisualAncestors().OfType<Control>().Where(a => a.ClipToBounds))
        {
            if (clip.TransformToVisual(window) is { } clipToWindow) area = area.Intersect(new Rect(clip.Bounds.Size).TransformToAABB(clipToWindow));
        }
        return area;
    }

    private static string NameOf(Control control) => control.GetSelfAndVisualAncestors().OfType<Control>()
        .Select(c => Avalonia.Automation.AutomationProperties.GetName(c) ?? (c as ContentControl)?.Content as string ?? (c is TemplatedControl and not PathIcon ? c.GetType().Name : null)).FirstOrDefault(n => n is not null) ?? "?";

    /// <summary>
    /// Espera o bloco de cada chave visível chegar à outra ponta. Ele anda pelo relógio, e entre anotar o lugar dele e desenhar a janela
    /// passa um tempo, que numa máquina lenta basta para ele sair dali. Uma chave escondida no caminho fica parada nele até reaparecer.
    /// </summary>
    private static void Settle(TopLevel window)
    {
        Draw();
        for (var i = 0; window.GetVisualDescendants().OfType<Panel>().FirstOrDefault(IsMoving) is { } knob; i++)
        {
            if (i == 500) throw new InvalidOperationException($"A chave \"{NameOf(knob)}\" não para de andar: está em {Canvas.GetLeft(knob)}.");
            Thread.Sleep(10);
            Draw();
        }

        static bool IsMoving(Panel panel) => panel is { Name: "PART_MovingKnobs", IsEffectivelyVisible: true } && Canvas.GetLeft(panel) != panel.GetBaseValue(Canvas.LeftProperty).GetValueOrDefault();
    }

    private static void Draw()
    {
        for (var i = 0; i < 3; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    /// <summary>Um trecho de um texto: um pedaço com a cor dele, ou o texto inteiro.</summary>
    public sealed record Part(Control Owner, Run? Run, string Text, IReadOnlyList<Point> Points);

    /// <summary>As cores com que um trecho sai selecionado.</summary>
    public sealed record Selection(Control Owner, Run? Run, string Text, Color Behind, Color Ink);

    private sealed record Ink(string Name, Color Color, Rect Area, double Minimum);

    /// <summary>Os pontos de um quadro da janela.</summary>
    private sealed class Picture(byte[] bytes, int width, int height, int stride, bool isRgb)
    {
        public static Picture Of(TopLevel window)
        {
            Draw();
            using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("Nenhum quadro foi desenhado.");
            using var pixels = frame.Lock();
            var bytes = new byte[pixels.RowBytes * pixels.Size.Height];
            Marshal.Copy(pixels.Address, bytes, 0, bytes.Length);
            return new Picture(bytes, pixels.Size.Width, pixels.Size.Height, pixels.RowBytes, pixels.Format == Avalonia.Platform.PixelFormat.Rgba8888);
        }

        public Color At(int x, int y)
        {
            var i = (y * stride) + (x * 4);
            return isRgb ? Color.FromRgb(bytes[i], bytes[i + 1], bytes[i + 2]) : Color.FromRgb(bytes[i + 2], bytes[i + 1], bytes[i]);
        }

        /// <summary>De quatro em quatro pontos, que basta para uma proporção.</summary>
        public double ShareOf(Func<Color, bool> isCounted)
        {
            var points = Enumerable.Range(0, height / 4).SelectMany(y => Enumerable.Range(0, width / 4).Select(x => At(x * 4, y * 4))).ToList();
            return (double)points.Count(isCounted) / points.Count;
        }

        /// <summary>O menor contraste da tinta com o fundo dentro da área; nulo se ela não aparece.</summary>
        public (double Ratio, Color Behind)? Worst(Ink ink)
        {
            var area = ink.Area;
            var (left, top) = ((int)Math.Ceiling(area.X), (int)Math.Ceiling(area.Y));
            var (right, bottom) = (Math.Min((int)area.Right, width), Math.Min((int)area.Bottom, height));
            // Uma linha que a rolagem deixou só com uma beirada à mostra não é para ler. Um ícone, como a seta de uma barra, pode ser baixo assim.
            if (right - left < 2 || bottom - top < (ink.Minimum == Text ? Block : 2)) return null;
            (double Ratio, Color Behind)? worst = null;
            for (var y = top; y < bottom; y += Block)
            {
                for (var x = left; x < right; x += Block)
                {
                    var behind = Average(x, y, Math.Min(x + Block, right), Math.Min(y + Block, bottom));
                    var ratio = Contrast.Ratio(Over(ink.Color, behind), behind);
                    if (worst is null || ratio < worst.Value.Ratio) worst = (ratio, behind);
                }
            }
            return worst;
        }

        /// <summary>A cor do bloco mais claro da área, comece ele onde começar: cada soma sai da do ponto anterior.</summary>
        public Color Lightest(Rect area)
        {
            var (left, top, right, bottom) = ((int)area.X, (int)area.Y, Math.Min((int)area.Right, width), Math.Min((int)area.Bottom, height));
            // As somas dos oito pontos de cada coluna que terminam na linha atual.
            var columns = new int[right, 3];
            var lightest = Colors.Black;
            for (var y = top; y < bottom; y++)
            {
                var (r, g, b) = (0, 0, 0);
                for (var x = left; x < right; x++)
                {
                    Add(x, y, 1);
                    if (y - Block >= top) Add(x, y - Block, -1);
                    (r, g, b) = (r + columns[x, 0], g + columns[x, 1], b + columns[x, 2]);
                    if (x - Block >= left) (r, g, b) = (r - columns[x - Block, 0], g - columns[x - Block, 1], b - columns[x - Block, 2]);
                    if (y - top < Block - 1 || x - left < Block - 1) continue;
                    var color = Color.FromRgb((byte)(r / (Block * Block)), (byte)(g / (Block * Block)), (byte)(b / (Block * Block)));
                    if (Luminance(color) > Luminance(lightest)) lightest = color;
                }
            }
            return lightest;

            void Add(int x, int y, int sign)
            {
                var color = At(x, y);
                (columns[x, 0], columns[x, 1], columns[x, 2]) = (columns[x, 0] + (sign * color.R), columns[x, 1] + (sign * color.G), columns[x, 2] + (sign * color.B));
            }
        }

        /// <summary>O contraste da borda de cima com o que está fora dela, no meio do controle; nulo se ela não aparece.</summary>
        public double? Edge(Rect area)
        {
            var (x, top) = ((int)area.Center.X, (int)Math.Round(area.Y));
            if (top - 3 < 0 || top + 3 >= height || x < 0 || x >= width) return null;
            var outside = At(x, top - 3);
            return Enumerable.Range(top - 1, 4).Max(y => Contrast.Ratio(At(x, y), outside));
        }

        private Color Average(int left, int top, int right, int bottom)
        {
            var (r, g, b, count) = (0, 0, 0, 0);
            for (var y = top; y < bottom; y++)
            {
                for (var x = left; x < right; x++, count++)
                {
                    var color = At(x, y);
                    (r, g, b) = (r + color.R, g + color.G, b + color.B);
                }
            }
            return Color.FromRgb((byte)(r / count), (byte)(g / count), (byte)(b / count));
        }

        private static Color Over(Color ink, Color behind)
        {
            return Color.FromRgb(Mix(ink.R, behind.R), Mix(ink.G, behind.G), Mix(ink.B, behind.B));

            byte Mix(byte front, byte back) => (byte)Math.Round(((front * ink.A) + (back * (255 - ink.A))) / 255.0);
        }
    }
}

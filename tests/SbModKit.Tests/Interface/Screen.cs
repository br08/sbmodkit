using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Logging;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.TextFormatting;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SbModKit.App.ViewModels;
using SbModKit.App.Views;

namespace SbModKit.Tests.Interface;

/// <summary>
/// A janela do programa desenhada sem aparecer na tela. Guarda os erros de binding e salva imagens em
/// <c>SBMODKIT_TELAS</c>, ou em <c>telas</c> junto dos testes.
/// </summary>
internal sealed class Screen : IDisposable
{
    private readonly BindingErrors _errors = new();
    private readonly ShellViewModel _shell;

    public Screen(ShellViewModel shell, int width = 1280, int height = 820)
    {
        _shell = shell;
        Logger.Sink = _errors;
        Window = new MainWindow { DataContext = shell, Width = width, Height = height };
        Window.Show();
        Pump();
    }

    public static string Folder => Environment.GetEnvironmentVariable("SBMODKIT_TELAS") is { Length: > 0 } folder ? folder : Path.Combine(AppContext.BaseDirectory, "telas");

    public MainWindow Window { get; }

    public IReadOnlyList<string> Errors => _errors.Messages;

    /// <summary>Falha listando os erros de binding, um por linha.</summary>
    public void AssertNoBindingErrors() => Assert.True(_errors.Messages.Count == 0, string.Join('\n', _errors.Messages.Distinct()));

    /// <summary>
    /// A janela está no tema escuro, sem que ninguém o peça a ela, e é escura no que desenha. Aqui o sistema está sempre no
    /// claro, então seguir o tema dele também falha.
    /// </summary>
    public void AssertDark()
    {
        Assert.Equal((ThemeVariant.Dark, false), (Window.ActualThemeVariant, Window.IsSet(TopLevel.RequestedThemeVariantProperty)));
        Assert.True(Contrast.ShareOfDark(Window) > 0.75, "A maior parte da janela não está escura.");
    }

    /// <summary>Executa o que está na fila da interface e desenha um quadro.</summary>
    public void Pump()
    {
        for (var i = 0; i < 3; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
        Triggered.See(Window);
    }

    /// <summary>
    /// Espera a operação que um clique ou uma escolha começou. Planejar uma instalação lê arquivos fora da thread da tela, e
    /// num computador ocupado o plano chega depois.
    /// </summary>
    public async Task WaitAsync()
    {
        do
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
        while (_shell.IsBusy);
        Pump();
    }

    public string Save(string name)
    {
        Pump();
        Directory.CreateDirectory(Folder);
        var file = Path.Combine(Folder, name + ".png");
        using var frame = Window.CaptureRenderedFrame() ?? throw new InvalidOperationException("Nenhum quadro foi desenhado.");
        frame.Save(file, new PngBitmapEncoderOptions());
        return file;
    }

    public T Find<T>(Func<T, bool>? where = null)
        where T : Control => All(where).FirstOrDefault() ?? throw new InvalidOperationException($"Nenhum {typeof(T).Name} visível corresponde.");

    public IEnumerable<T> All<T>(Func<T, bool>? where = null)
        where T : Control => Window.GetVisualDescendants().OfType<T>().Where(c => c.IsEffectivelyVisible && (where?.Invoke(c) ?? true));

    /// <summary>O nome que o leitor de tela recebe de um controle.</summary>
    public static string? SpokenBy(Control control)
    {
        var peer = ControlAutomationPeer.CreatePeerForElement(control);
        Assert.True(peer.IsControlElement());
        return peer.GetName();
    }

    /// <summary>O nome que o leitor de tela recebe de cada item da lista de uma tela, na ordem dela.</summary>
    public IEnumerable<string?> SpokenIn(object page)
    {
        var list = Find<ListBox>(l => l.Name == "List" && l.DataContext == page);
        return Enumerable.Range(0, list.ItemCount).Select(i => SpokenBy(list.ContainerFromIndex(i)!));
    }

    /// <summary>
    /// Espera o botão voltar ao tamanho dele: ao ser apertado, ele encolhe a 98%, e a volta é uma animação, que segue o relógio.
    /// Medido no meio dela, o lugar dele sai errado.
    /// </summary>
    public async Task ReleaseAsync(Control button)
    {
        while (button.RenderTransform is { Value.IsIdentity: false })
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
            Pump();
        }
    }

    /// <summary>O nome, no <c>App.axaml</c>, do desenho que um item de lista mostra.</summary>
    public static string NameOf(HexIcon icon) => new[] { "TableIcon", "ShowIcon", "LookIcon", "NodeIcon", "ScriptIcon", "PlugIcon", "BoxIcon" }.Single(n => ReferenceEquals(Application.Current!.FindResource(n), icon.Data));

    /// <summary>
    /// Os trechos de um texto como saem na tela: onde cada um começa, a cor e a letra usada de fato, que não é a pedida se ela não
    /// existe ou não tem o sinal.
    /// </summary>
    public static IEnumerable<(int Start, string Text, string Font, Color Color)> Drawn(Control text)
    {
        foreach (var line in (text is TextPresenter field ? field.TextLayout : ((TextBlock)text).TextLayout).TextLines)
        {
            var start = line.FirstTextSourceIndex;
            foreach (var run in line.TextRuns)
            {
                if (run is ShapedTextRun shaped) yield return (start, shaped.Text.ToString(), FontOf(shaped.GlyphRun.GlyphTypeface), ((ISolidColorBrush)shaped.Properties.ForegroundBrush!).Color);
                start += run.Length;
            }
        }
    }

    /// <summary>Uma cor da paleta, pelo nome.</summary>
    public static Color ColorOf(string brush) => ((ISolidColorBrush)Application.Current!.FindResource(brush)!).Color;

    /// <summary>O nome da letra, sem o peso, que algumas põem junto.</summary>
    public static string FontOf(GlyphTypeface typeface) => typeface.TypographicFamilyName is { Length: > 0 } name ? name : typeface.FamilyName;

    /// <summary>Onde o controle fica na janela.</summary>
    public Rect AreaOf(Control control) => new(control.TranslatePoint(default, Window) ?? throw new InvalidOperationException("O controle não está na janela."), control.Bounds.Size);

    /// <summary>Cada controle cabe inteiro na janela, e nenhum fica em cima de outro.</summary>
    public void AssertApart(params Control[] controls)
    {
        Pump();
        var areas = controls.Select(c => (Name: $"{c.GetType().Name} {(c is TextBlock text ? text.Text : c is ContentControl { Content: string content } ? content : c.Name)}", Area: AreaOf(c))).ToList();
        var room = new Rect(Window.ClientSize);
        var wrong = areas.Where(a => !room.Contains(a.Area)).Select(a => $"{a.Name} sai da janela: {a.Area}")
            .Concat(areas.SelectMany((a, i) => areas.Skip(i + 1).Where(b => a.Area.Intersects(b.Area)).Select(b => $"{a.Name}, em {a.Area}, fica em cima de {b.Name}, em {b.Area}"))).ToList();
        Assert.True(wrong.Count == 0, $"Com {Window.Width} px de largura:\n{string.Join('\n', wrong)}");
    }

    /// <summary>
    /// Cada controle fica ao lado da lista da tela, à direita dela. <see cref="AssertApart"/> não basta para um que está no alto: a lista
    /// começa mais embaixo, depois da busca ou do título, e ele poderia passar por cima destes.
    /// </summary>
    public void AssertBesideList(object page, params Control[] controls)
    {
        var list = AreaOf(Find<ListBox>(l => l.DataContext == page));
        Assert.All(controls, c => Assert.True(AreaOf(c).X >= list.Right, $"Com {Window.Width} px de largura, {c.GetType().Name} começa em {AreaOf(c).X}, e a lista vai até {list.Right}."));
    }

    /// <summary>O nome aberto quebra em linhas no espaço que há, e o lápis fica logo depois da linha mais comprida dele, contando o espaço em que ela quebrou.</summary>
    public void AssertPencilBeside(TextBlock name, Control pencil)
    {
        var (text, icon) = (AreaOf(name), AreaOf(pencil));
        Assert.InRange(icon.X - (text.X + name.TextLayout.WidthIncludingTrailingWhitespace), 0, 12);
        Assert.InRange(icon.Center.Y, text.Y, text.Bottom);
    }

    /// <summary>
    /// O sinal antes do nome, numa lista do que sai do jogo e do que volta a ele, pela forma e pela cor em que saiu: "− laranja" ou
    /// "+ azul". Vazio se ali não há nada desenhado.
    /// </summary>
    public string SignOf(Border row)
    {
        var (area, name) = (AreaOf(row), AreaOf(row.GetVisualDescendants().OfType<TextBlock>().First()));
        List<Point> points = [.. Enumerable.Range((int)name.Y, 18).SelectMany(y => Enumerable.Range((int)area.X, Math.Max(0, (int)(name.X - area.X) - 1)).Select(x => new Point(x, y)))];
        if (points.Count == 0) return "";
        var drawn = points.Zip(Contrast.ColorsAt(Window, points)).ToList();
        var ink = drawn.Where(p => Contrast.Distance(p.Second, drawn[0].Second) > 60).ToList();
        if (ink.Count == 0) return "";
        var shape = (ink.Max(p => p.First.X) - ink.Min(p => p.First.X), ink.Max(p => p.First.Y) - ink.Min(p => p.First.Y)) switch { (> 5, > 5) => "+", (> 5, < 3) => "−", var size => $"{size}" };
        var hue = ink.MaxBy(p => Contrast.Distance(p.Second, drawn[0].Second)).Second.ToHsv().H;
        return $"{shape} {(hue is > 10 and < 40 ? "laranja" : hue is > 195 and < 215 ? "azul" : $"{hue:0}")}";
    }

    public Button Button(string text) => Find<Button>(b => b.Content is string content && content == text);

    /// <summary>Clica no meio do controle, como o mouse faria: se algo estiver por cima, é esse algo que recebe o clique.</summary>
    public void Click(Control control) => Click(control, times: 1);

    /// <summary>Segura o botão com o mouse até ele confirmar, e solta. O tempo de verdade só importa a quem testa o próprio botão.</summary>
    public async Task HoldAsync(string text)
    {
        Pump();
        var button = Find<HoldButton>(b => b.Content is string content && content == text);
        button.HoldTime = TimeSpan.FromMilliseconds(1);
        var isDone = false;
        void OnClick(object? sender, RoutedEventArgs e) => isDone = true;
        button.Click += OnClick;
        var center = CenterOf(button);
        Window.MouseMove(center);
        Window.MouseDown(center, MouseButton.Left);
        for (var i = 0; i < 100 && !isDone; i++) await Task.Delay(20, TestContext.Current.CancellationToken);
        Window.MouseUp(center, MouseButton.Left);
        button.Click -= OnClick;
        Assert.True(isDone, $"Segurar \"{text}\" não confirmou.");
        await WaitAsync();
    }

    /// <summary>O meio do controle, na janela, com ele à vista.</summary>
    public Point CenterOf(Control control)
    {
        control.BringIntoView();
        Pump();
        return control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), Window) ?? throw new InvalidOperationException("O controle não está na janela.");
    }

    /// <summary>Clica duas vezes seguidas no meio do controle.</summary>
    public void DoubleClick(Control control) => Click(control, times: 2);

    private void Click(Control control, int times)
    {
        var center = CenterOf(control);
        Window.MouseMove(center);
        for (var i = 0; i < times; i++)
        {
            Window.MouseDown(center, MouseButton.Left);
            Window.MouseUp(center, MouseButton.Left);
        }
        Pump();
    }

    public void Dispose()
    {
        Window.Close();
        Logger.Sink = null;
    }

    private sealed class BindingErrors : ILogSink
    {
        public List<string> Messages { get; } = [];

        public bool IsEnabled(LogEventLevel level, string area) => level >= LogEventLevel.Warning && area == LogArea.Binding;

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate) => Messages.Add(messageTemplate);

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate, params object?[] propertyValues)
        {
            // O modelo tem marcadores como {Property}; cada um recebe o valor seguinte.
            var next = 0;
            Messages.Add(System.Text.RegularExpressions.Regex.Replace(messageTemplate, @"\{[^}]+\}", _ => next < propertyValues.Length ? $"{propertyValues[next++]}" : "?") + $" (em {source?.GetType().Name})");
        }
    }
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input;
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

    public Button Button(string text) => Find<Button>(b => b.Content is string content && content == text);

    /// <summary>Clica no meio do controle, como o mouse faria: se algo estiver por cima, é esse algo que recebe o clique.</summary>
    public void Click(Control control) => Click(control, times: 1);

    /// <summary>Clica duas vezes seguidas no meio do controle.</summary>
    public void DoubleClick(Control control) => Click(control, times: 2);

    private void Click(Control control, int times)
    {
        control.BringIntoView();
        Pump();
        var center = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), Window) ?? throw new InvalidOperationException("O controle não está na janela.");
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

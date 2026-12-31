using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace SbModKit.Tests.Interface;

/// <summary>
/// O que cada teste acionou na janela, com os nomes de <see cref="LayoutParts"/>. Escuta os cliques, as teclas e os toques
/// que chegam aos controles, e por isso um comando chamado pelo modelo não aparece aqui.
/// </summary>
internal static class Triggered
{
    private static readonly ConcurrentDictionary<string, ConcurrentDictionary<string, byte>> ByTest = new(StringComparer.Ordinal);

    /// <summary>As teclas de cada controle da janela, com a parte do layout que é cada uma.</summary>
    private static readonly ConditionalWeakTable<Control, List<(KeyGesture Gesture, string Part)>> Keys = [];

    /// <summary>Os comandos que um evento de uma parte pode ter rodado, com a execução que havia antes dele.</summary>
    private static readonly ConcurrentQueue<(ConcurrentDictionary<string, byte> Seen, IAsyncRelayCommand Command, Task? Before, List<string> Parts)> Waiting = [];

    static Triggered()
    {
        // O clique é avisado antes de o comando rodar: a tela ainda é a que recebeu o clique.
        Button.ClickEvent.AddClassHandler<Button>((button, _) => AddCommand(button, button.Command), handledEventsToo: true);
        InputElement.KeyDownEvent.AddClassHandler<Control>(OnKeyDown, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
        // Um evento novo num layout entra nesta lista; sem isso, nenhum teste consegue dizer que o aciona.
        foreach (var routed in (RoutedEvent[])[InputElement.TappedEvent, InputElement.DoubleTappedEvent, Button.ClickEvent, SelectingItemsControl.SelectionChangedEvent])
        {
            routed.AddClassHandler(typeof(Control), (sender, _) => AddHandlers((Control)sender!, routed), handledEventsToo: true);
        }
        // Estes dois não passam pelos controles em volta. Um avisa de toda propriedade, até da posição, e só conta quando o controle aparece.
        StyledElement.DataContextProperty.Changed.AddClassHandler<Control>((control, _) => AddHandlers(control, typeof(StyledElement), "DataContextChanged"));
        Visual.IsVisibleProperty.Changed.AddClassHandler<Control>((control, e) =>
        {
            if (e.NewValue is true) AddHandlers(control, typeof(AvaloniaObject), "_propertyChanged");
        });
    }

    /// <summary>Começa a anotar o que o teste aciona. Sem isto, nada é anotado, e os outros testes não pagam por isso.</summary>
    public static void Start(string test) => ByTest.TryAdd(test, new(StringComparer.Ordinal));

    public static IReadOnlyCollection<string> Of(string test) => ByTest.TryGetValue(test, out var seen) ? [.. seen.Keys] : [];

    /// <summary>Anota as marcas de estado à vista na janela, e as teclas dela. Um trecho de um texto também pode ter uma marca.</summary>
    public static void See(Visual window)
    {
        while (Waiting.TryDequeue(out var one))
        {
            if (!ReferenceEquals(one.Command.ExecutionTask, one.Before)) one.Parts.ForEach(part => one.Seen.TryAdd(part, 0));
        }
        if (Current is not { } seen) return;
        foreach (var element in window.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible))
        {
            if (element.KeyBindings.Count > 0) Keys.AddOrUpdate(element, [.. element.KeyBindings.Where(b => b.Gesture is not null).SelectMany(b => NamesOf(element, b.Command, $"{b.Gesture}").Select(part => (b.Gesture, part)))]);
            var runs = element is TextBlock { Inlines: { } inlines } ? inlines.OfType<Run>().Where(r => !string.IsNullOrEmpty(r.Text)) : [];
            var names = runs.Append<StyledElement>(element).SelectMany(e => e.Classes).Where(c => !c.StartsWith(':')).ToList();
            if (names.Count == 0 || ViewOf(element) is not { } view) continue;
            foreach (var name in names) seen.TryAdd(Key(view, LayoutParts.Mark(name)), 0);
        }
    }

    private static ConcurrentDictionary<string, byte>? Current => TestContext.Current.Test is { } test && ByTest.TryGetValue(test.UniqueID, out var seen) ? seen : null;

    /// <summary>A tecla é avisada depois de o comando dela rodar, quando ele já pode ter tirado o controle da janela: vale o que se via antes.</summary>
    private static void OnKeyDown(Control element, KeyEventArgs e)
    {
        if (Current is not { } seen || !Keys.TryGetValue(element, out var keys)) return;
        foreach (var (_, part) in keys.Where(k => k.Gesture.Matches(e))) seen.TryAdd(part, 0);
    }

    private static void AddCommand(Control control, ICommand? command)
    {
        if (Current is not { } seen) return;
        foreach (var part in NamesOf(control, command)) seen.TryAdd(part, 0);
    }

    /// <summary>
    /// O comando não sabe o próprio nome. Ele é a propriedade que guarda este mesmo comando no modelo da tela, no de um controle em
    /// volta ou num que está dentro de um deles, como em <c>Rename.StartCommand</c>.
    /// </summary>
    private static List<string> NamesOf(Control control, ICommand? command, string? key = null)
    {
        if (command is null || ViewOf(control) is not { } view) return [];
        var models = control.GetSelfAndVisualAncestors().OfType<StyledElement>().Select(a => a.DataContext).OfType<object>().Distinct().ToList();
        var inner = models.SelectMany(m => m.GetType().GetProperties().Where(p => typeof(ObservableObject).IsAssignableFrom(p.PropertyType)).Select(p => p.GetValue(m))).OfType<object>();
        return [.. models.Concat(inner).Distinct()
            .SelectMany(m => m.GetType().GetProperties().Where(p => typeof(ICommand).IsAssignableFrom(p.PropertyType) && ReferenceEquals(p.GetValue(m), command)))
            .Select(p => Key(view, LayoutParts.Command(p.Name, key)))];
    }

    /// <summary>O Avalonia não diz quem escuta um evento de um controle. A lista é interna, e um teste acusa se ela mudar de nome.</summary>
    private static void AddHandlers(Control control, RoutedEvent routed)
    {
        if (Current is null) return;
        var handlers = typeof(Interactive).GetField("_eventHandlers", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(control) as IDictionary;
        if (handlers?[routed] is not IEnumerable subscriptions) return;
        foreach (var subscription in subscriptions)
        {
            if (subscription.GetType().GetProperty("Handler")?.GetValue(subscription) is Delegate handler) AddHandler(control, handler);
        }
    }

    /// <summary>O mesmo de um evento comum do .NET, que o próprio controle guarda.</summary>
    private static void AddHandlers(Control control, Type owner, string field)
    {
        if (Current is null || owner.GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(control) is not Delegate handlers) return;
        foreach (var handler in handlers.GetInvocationList()) AddHandler(control, handler);
    }

    private static void AddHandler(Control control, Delegate handler)
    {
        // O próprio Avalonia também escuta: só conta o que é da tela.
        if (Current is not { } seen || ViewOf(control) is not { } view || handler.Method.DeclaringType != view.GetType()) return;
        seen.TryAdd(Key(view, handler.Method.Name), 0);
        // Uma parte usada em mais de uma tela, como a lista dos mods de uma junção, recebe de cada uma o comando que o clique roda. Ela pode
        // não o rodar, como num mod que não está mais no jogo, e o evento é avisado antes: só se sabe no quadro seguinte.
        if (view.GetType().GetProperty("Command")?.GetValue(view) is IAsyncRelayCommand command && view.GetVisualParent() is Control parent)
        {
            Waiting.Enqueue((seen, command, command.ExecutionTask, NamesOf(parent, command)));
        }
    }

    private static string Key(Control view, string name) => LayoutParts.Key(view.GetType().Name, name);

    /// <summary>O layout em que o controle foi escrito: o da tela mais próxima em volta dele.</summary>
    private static Control? ViewOf(Control control) =>
        control.GetSelfAndVisualAncestors().OfType<Control>().FirstOrDefault(a => a.GetType().Namespace == typeof(SbModKit.App.Views.MainWindow).Namespace && a is UserControl or Window);
}

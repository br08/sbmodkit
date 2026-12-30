using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace SbModKit.Tests.Interface;

/// <summary>
/// O que cada teste acionou na janela, com os nomes de <see cref="LayoutParts"/>. Escuta os cliques, as teclas e os toques
/// que chegam aos controles, e por isso um comando chamado pelo modelo não aparece aqui.
/// </summary>
internal static class Triggered
{
    private static readonly ConcurrentDictionary<string, ConcurrentDictionary<string, byte>> ByTest = new(StringComparer.Ordinal);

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
    }

    /// <summary>Começa a anotar o que o teste aciona. Sem isto, nada é anotado, e os outros testes não pagam por isso.</summary>
    public static void Start(string test) => ByTest.TryAdd(test, new(StringComparer.Ordinal));

    public static IReadOnlyCollection<string> Of(string test) => ByTest.TryGetValue(test, out var seen) ? [.. seen.Keys] : [];

    /// <summary>Anota as marcas de estado à vista na janela.</summary>
    public static void See(Visual window)
    {
        if (Current is not { } seen) return;
        foreach (var element in window.GetVisualDescendants().OfType<Control>().Where(c => c.Classes.Count > 0 && c.IsEffectivelyVisible))
        {
            if (ViewOf(element) is not { } view) continue;
            foreach (var name in element.Classes.Where(c => !c.StartsWith(':'))) seen.TryAdd(LayoutParts.Key(view, LayoutParts.Mark(name)), 0);
        }
    }

    private static ConcurrentDictionary<string, byte>? Current => TestContext.Current.Test is { } test && ByTest.TryGetValue(test.UniqueID, out var seen) ? seen : null;

    private static void OnKeyDown(Control element, KeyEventArgs e)
    {
        foreach (var binding in element.KeyBindings.Where(b => b.Gesture?.Matches(e) == true)) AddCommand(element, binding.Command, $"{binding.Gesture}");
    }

    /// <summary>
    /// O comando não sabe o próprio nome. Ele é a propriedade do modelo da tela, ou do modelo de um controle em volta, que
    /// guarda este mesmo comando.
    /// </summary>
    private static void AddCommand(Control control, ICommand? command, string? key = null)
    {
        if (command is null || Current is not { } seen || ViewOf(control) is not { } view) return;
        var names = control.GetSelfAndVisualAncestors().OfType<StyledElement>().Select(a => a.DataContext).OfType<object>().Distinct()
            .SelectMany(m => m.GetType().GetProperties().Where(p => typeof(ICommand).IsAssignableFrom(p.PropertyType) && ReferenceEquals(p.GetValue(m), command)))
            .Select(p => p.Name);
        foreach (var name in names) seen.TryAdd(LayoutParts.Key(view, LayoutParts.Command(name, key)), 0);
    }

    /// <summary>O Avalonia não diz quem escuta um evento de um controle. A lista é interna, e um teste acusa se ela mudar de nome.</summary>
    private static void AddHandlers(Control control, RoutedEvent routed)
    {
        if (Current is not { } seen || ViewOf(control) is not { } view) return;
        var handlers = typeof(Interactive).GetField("_eventHandlers", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(control) as IDictionary;
        if (handlers?[routed] is not IEnumerable subscriptions) return;
        foreach (var subscription in subscriptions)
        {
            if (subscription.GetType().GetProperty("Handler")?.GetValue(subscription) is Delegate handler) seen.TryAdd(LayoutParts.Key(view, handler.Method.Name), 0);
        }
    }

    /// <summary>O layout em que o controle foi escrito: o da tela mais próxima em volta dele.</summary>
    private static string? ViewOf(Control control) =>
        control.GetSelfAndVisualAncestors().FirstOrDefault(a => a.GetType().Namespace == typeof(SbModKit.App.Views.MainWindow).Namespace && a is UserControl or Window)?.GetType().Name;
}

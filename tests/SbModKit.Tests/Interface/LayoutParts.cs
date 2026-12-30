using System.Text.RegularExpressions;
using System.Xml.Linq;
using Avalonia.Input;

namespace SbModKit.Tests.Interface;

/// <summary>
/// As partes de um layout que precisam de um teste: os comandos, os eventos e as marcas de estado (<c>Classes.nome</c>).
/// Duas iguais na mesma tela contam como uma.
/// </summary>
internal static partial class LayoutParts
{
    public static string Key(string view, string name) => $"{view}: {name}";

    public static string Command(string name, string? key = null) => key is null ? name : $"{name} ({key})";

    public static string Mark(string name) => $"Classes.{name}";

    public static IEnumerable<string> In(string file) => In(Path.GetFileNameWithoutExtension(file), XDocument.Load(file));

    public static IEnumerable<string> In(string view, XDocument layout) =>
        layout.Descendants().SelectMany(e => e.Attributes().Select(a => NameOf(e, a))).OfType<string>().Distinct().Select(n => Key(view, n));

    private static string? NameOf(XElement element, XAttribute attribute)
    {
        var name = attribute.Name.LocalName;
        if (name.StartsWith("Classes.", StringComparison.Ordinal)) return name;
        if (Handler().IsMatch(attribute.Value)) return attribute.Value;
        if (name != "Command" || CommandName().Match(attribute.Value) is not { Success: true } command) return null;
        // Uma tecla e um botão podem ter o mesmo comando, e um funcionar não diz nada do outro.
        var gesture = element.Name.LocalName == nameof(KeyBinding) ? (string?)element.Attribute("Gesture") : null;
        return Command(command.Groups[1].Value, gesture is null ? null : $"{KeyGesture.Parse(gesture)}");
    }

    [GeneratedRegex(@"^On[A-Z]\w*$")]
    private static partial Regex Handler();

    /// <summary>O último nome do caminho: em <c>$parent[UserControl].((vm:Tela)DataContext).AbrirCommand</c>, é o <c>AbrirCommand</c>.</summary>
    [GeneratedRegex(@"^\{Binding [^,}]*?(\w+)\s*(?:,|\})")]
    private static partial Regex CommandName();
}

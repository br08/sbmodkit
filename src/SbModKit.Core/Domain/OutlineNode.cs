using SbModKit.Core.Values;

namespace SbModKit.Core.Domain;

/// <summary>
/// Um nó de uma árvore de texto, como num YAML: <c>chave: antes → valor (nota)</c>, com o que está dentro dele. Quem mostra
/// a árvore é que decide o que abrir e o que resumir; aqui não se corta nada.
/// </summary>
public sealed record OutlineNode
{
    /// <summary>Uma lista de valores simples mais curta que isto fica numa linha só.</summary>
    private const int MaxInline = 60;

    private const int MaxText = 240;

    public string? Key { get; init; }

    /// <summary>O valor do jogo, quando o nó é uma troca.</summary>
    public string? Before { get; init; }

    public string? Value { get; init; }

    /// <summary>O que ajuda a entender o valor sem fazer parte dele, como o nome que o jogo mostra.</summary>
    public string? Note { get; init; }

    /// <summary>O mod acrescenta ou tira isto; nulo se nenhum dos dois.</summary>
    public ChangeKind? Mark { get; init; }

    public IReadOnlyList<OutlineNode> Children { get; init; } = [];

    /// <summary>Só um valor, sem chave nem nada dentro: um nome numa lista.</summary>
    private bool IsName => Key is null && Before is null && Children.Count == 0;

    /// <summary>Uma chave com o que está dentro dela. Se é uma coisa só, as duas viram um nó: <c>chave: valor</c>.</summary>
    public static OutlineNode Nest(string key, IReadOnlyList<OutlineNode> children) => children switch
    {
        [{ Key: null } only] => only with { Key = key },
        [{ Before: null, Value: null, Note: null, Mark: null } only] => only with { Key = key, Value = only.Key },
        _ => new OutlineNode { Key = key, Children = children },
    };

    /// <summary>Um valor de um asset, aberto campo a campo. Os campos vazios ou zerados de uma struct ficam de fora.</summary>
    public static OutlineNode Of(string? key, ValueNode value)
    {
        switch (value)
        {
            case JsonCellNode cell:
                return Of(key, cell.Root);
            case StructNode node:
                return new OutlineNode { Key = key, Children = [.. node.Members.Where(m => node.IsJson || !StructNode.IsUninteresting(m.Value)).Select(m => Of(m.Name, m.Value))] };
            case MapNode map:
                return new OutlineNode { Key = key, Children = [.. map.Entries.Select(e => Of(TextOf(e.Key), e.Value))] };
            case ListNode list when list.Items.All(i => i is ScalarNode) && list.ToDisplay(MaxInline + 1).Length <= MaxInline:
                return new OutlineNode { Key = key, Value = $"[{string.Join(", ", list.Items.Select(TextOf))}]" };
            case ListNode list:
                return new OutlineNode { Key = key, Children = [.. list.Items.Select(Item)] };
            default:
                return new OutlineNode { Key = key, Value = TextOf(value) };
        }
    }

    /// <summary>Um elemento de lista: numa struct, o primeiro campo dá nome aos demais, como em <c>- Alias: X</c>.</summary>
    public static OutlineNode Item(ValueNode value)
    {
        var node = Of(null, value);
        return node is { Value: null, Children: [{ Children.Count: 0 } first, ..] } ? first with { Children = [.. node.Children.Skip(1)] } : node;
    }

    /// <summary>Um valor numa linha só. Um texto só leva aspas se, sem elas, parecesse vazio ou cortado.</summary>
    public static string TextOf(ValueNode value)
    {
        if (value is not ScalarNode { Type: ScalarType.Str or ScalarType.JsonString or ScalarType.Text, Text: var text }) return value.ToDisplay(MaxText);
        if (text.Length == 0 || char.IsWhiteSpace(text[0]) || char.IsWhiteSpace(text[^1])) return value.ToDisplay(MaxText);
        var line = text.Replace("\r", "").Replace("\n", "⏎");
        return line.Length <= MaxText ? line : string.Concat(line.AsSpan(0, MaxText - 1), "…");
    }

    /// <summary>O nó numa linha, sem o que está dentro dele.</summary>
    public override string ToString()
    {
        var mark = Mark switch { ChangeKind.Added => "+ ", ChangeKind.Removed => "- ", _ => "" };
        var value = Before is null ? Value : $"{Before} → {Value}";
        var text = Key is null ? value : value is null ? Key : $"{Key}: {value}";
        return $"{mark}{text}{(Note is null ? "" : $" ({Note})")}";
    }

    /// <summary>
    /// A árvore em linhas, com o recuo de cada uma. Uma lista só de nomes vai na linha de quem a contém, e os que passam de
    /// <paramref name="maxNames"/> são só contados.
    /// </summary>
    public static IEnumerable<(int Depth, string Text)> Lines(IEnumerable<OutlineNode> nodes, int maxNames = 6, int depth = 0)
    {
        foreach (var node in nodes)
        {
            if (node.Children.Count == 0)
            {
                yield return (depth, node.ToString());
                continue;
            }
            if (node.Children.All(c => c.IsName))
            {
                var names = string.Join(", ", node.Children.Take(maxNames));
                var rest = node.Children.Count - maxNames;
                yield return (depth, $"{node}: {(rest > 0 ? Tr($"{names} and {rest} more") : names)}");
                continue;
            }
            yield return (depth, node.Value is null && node.Note is null ? $"{node}:" : node.ToString());
            foreach (var line in Lines(node.Children, maxNames, depth + 1)) yield return line;
        }
    }
}

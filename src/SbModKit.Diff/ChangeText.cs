using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Core.Values;

namespace SbModKit.Diff;

/// <summary>Mudanças em texto curto, para a CLI e a interface.</summary>
public static class ChangeText
{
    /// <summary>Endereço sem o que é óbvio para quem lê: <c>EffectTable / Linha / Campo</c>.</summary>
    public static string Address(EntryPath path)
    {
        if (path.Export is null) return path.Asset;
        var parts = new List<string> { GamePath.ShortName(path.Asset) };
        // O objeto principal tem o mesmo nome do asset; repeti-lo não diz nada.
        if (path.Export != EntryPath.TableExport && path.Export != parts[0]) parts.Add(path.Export.StartsWith(parts[0] + ".", StringComparison.OrdinalIgnoreCase) ? path.Export[(parts[0].Length + 1)..] : path.Export);
        if (path.Row is not null) parts.Add(path.Row);
        if (!path.Field.IsEmpty) parts.Add(path.Field.ToString());
        return string.Join(" / ", parts);
    }

    /// <summary>
    /// Por que as mudanças parecem não ser intenção do autor, em poucas palavras, como
    /// "pode ser só tabela velha"; nulo se alguma delas não é suspeita.
    /// </summary>
    public static string? Suspicion(IReadOnlyCollection<Change> changes)
    {
        if (changes.Count == 0 || changes.Any(c => c.Suspicion is null)) return null;
        if (changes.All(c => c.Suspicion!.IsStale)) return Tr("may just be an old table");
        if (changes.Any(c => c.Suspicion!.IsStale)) return Tr("may not be the author's intention");
        return changes.All(c => c.Suspicion!.IsMissingShow) ? Tr("mentions a show that doesn't exist") : Tr("mentions a file that doesn't exist");
    }

    /// <summary>Aviso de uma célula malformada que o usuário preferiu não consertar.</summary>
    public static string NotFixed(FixedCell cell) => Tr($"{Address(cell.Path)}: the list closes too soon, and the cell wasn't repaired. The game discards all of it.");

    /// <summary>O valor antes e depois, por exemplo <c>1.5 → 4</c>.</summary>
    public static string Values(Change change, int width = 120) => change switch
    {
        { Path.Export: null } => change.Kind == ChangeKind.Added ? Tr("a file that the game doesn't have") : Tr("replaces the whole file"),
        { Kind: ChangeKind.Added } => change.Value!.ToDisplay(width),
        { Kind: ChangeKind.Removed } => change.Vanilla!.ToDisplay(width),
        _ when ListDelta(change) is { } delta => Cut(delta, width),
        _ => $"{change.Vanilla!.ToDisplay(width / 2)} → {change.Value!.ToDisplay(width / 2)}",
    };

    /// <summary>
    /// A mudança em árvore, sem cortar nada: o campo, com o valor antes e depois, ou tudo o que uma linha nova traz.
    /// O endereço da linha fica com quem mostra.
    /// </summary>
    public static OutlineNode Outline(Change change)
    {
        // Num conjunto, a chave do elemento é o próprio valor, que já aparece ao lado.
        var field = change.Path.Field.Segments is [.., { Kind: SegmentKind.Item }] segments ? ValuePath.Of([.. segments.Take(segments.Count - 1)]) : change.Path.Field;
        var key = field.IsEmpty ? null : field.ToString();
        if (change.Path.Export is null) return new OutlineNode { Value = Values(change) };
        if (change.Kind != ChangeKind.Modified)
        {
            var node = OutlineNode.Of(key, (change.Kind == ChangeKind.Added ? change.Value : change.Vanilla)!) with { Mark = change.Kind };
            return key is not null ? node : node with { Value = (change.Kind, change.Path.Row) switch
            {
                (ChangeKind.Added, null) => Tr("an object that the game doesn't have"),
                (ChangeKind.Added, _) => Tr("a row that the game doesn't have"),
                (_, null) => Tr("a game object that the mod doesn't have"),
                _ => Tr("a game row that the mod doesn't have"),
            } };
        }
        if (ListChanges(change) is { } items) return new OutlineNode { Key = key, Children = items };
        var (before, after) = (OutlineNode.Of(null, change.Vanilla!), OutlineNode.Of(null, change.Value!));
        return before.Children.Count + after.Children.Count == 0
            ? new OutlineNode { Key = key, Before = before.Value ?? Tr("empty"), Value = after.Value ?? Tr("empty") }
            : new OutlineNode { Key = key, Children = [before with { Key = Tr("before") }, after with { Key = Tr("after") }] };
    }

    /// <summary>
    /// Numa lista comparada inteira, mostra só os elementos que mudaram: por posição se o tamanho é o
    /// mesmo, senão os que entraram e saíram.
    /// </summary>
    private static string? ListDelta(Change change)
    {
        if (ListsOf(change) is not var (before, after)) return null;
        if (before.Count == after.Count) return string.Join("; ", Changed(before, after).Select(i => $"[{i}] {before[i].ToDisplay(50)} → {after[i].ToDisplay(50)}"));
        var removed = Except(before, after).Select(n => "− " + n.ToDisplay(50));
        var added = Except(after, before).Select(n => "+ " + n.ToDisplay(50));
        return string.Join("; ", removed.Concat(added));
    }

    /// <summary>O mesmo que <see cref="ListDelta"/>, em árvore.</summary>
    private static List<OutlineNode>? ListChanges(Change change)
    {
        if (ListsOf(change) is not var (before, after)) return null;
        if (before.Count == after.Count) return [.. Changed(before, after).Select(i => new OutlineNode { Key = $"[{i}]", Before = OutlineNode.TextOf(before[i]), Value = OutlineNode.TextOf(after[i]) })];
        return
        [
            .. Except(before, after).Select(n => OutlineNode.Item(n) with { Mark = ChangeKind.Removed }),
            .. Except(after, before).Select(n => OutlineNode.Item(n) with { Mark = ChangeKind.Added }),
        ];
    }

    /// <summary>As duas listas, se a mudança é de uma lista comparada inteira; a ordem dos elementos não é uma delas.</summary>
    private static (IReadOnlyList<ValueNode> Before, IReadOnlyList<ValueNode> After)? ListsOf(Change change) =>
        change.Path.Field.Segments is not [.., { Kind: SegmentKind.Order }] && Items(change.Vanilla) is { Count: > 1 } before && Items(change.Value) is { Count: > 1 } after ? (before, after) : null;

    private static IEnumerable<int> Changed(IReadOnlyList<ValueNode> before, IReadOnlyList<ValueNode> after) =>
        Enumerable.Range(0, before.Count).Where(i => !before[i].SameValue(after[i]));

    private static IReadOnlyList<ValueNode>? Items(ValueNode? node) => node switch
    {
        ListNode list => list.Items,
        JsonCellNode { Root: ListNode list } => list.Items,
        _ => null,
    };

    private static List<ValueNode> Except(IReadOnlyList<ValueNode> items, IReadOnlyList<ValueNode> others)
    {
        var left = others.ToList();
        var result = new List<ValueNode>();
        foreach (var item in items)
        {
            var match = left.FindIndex(o => o.SameValue(item));
            if (match < 0) result.Add(item);
            else left.RemoveAt(match);
        }
        return result;
    }

    private static string Cut(string text, int width) => text.Length <= width ? text : string.Concat(text.AsSpan(0, width - 1), "…");
}

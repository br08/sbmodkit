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
        if (changes.All(c => c.Suspicion!.IsStale)) return "pode ser só tabela velha";
        if (changes.Any(c => c.Suspicion!.IsStale)) return "pode não ser intenção do autor";
        return changes.All(c => c.Suspicion!.IsMissingShow) ? "cita um show que não existe" : "cita um arquivo que não existe";
    }

    /// <summary>Aviso de uma célula malformada que o usuário preferiu não consertar.</summary>
    public static string NotFixed(FixedCell cell) => $"{Address(cell.Path)}: a lista fecha antes da hora, e a célula não foi consertada. O jogo a descarta inteira.";

    /// <summary>O valor antes e depois, por exemplo <c>1.5 → 4</c>.</summary>
    public static string Values(Change change, int width = 120) => change switch
    {
        { Path.Export: null } => change.Kind == ChangeKind.Added ? "arquivo que o jogo não tem" : "troca o arquivo inteiro",
        { Kind: ChangeKind.Added } => change.Value!.ToDisplay(width),
        { Kind: ChangeKind.Removed } => change.Vanilla!.ToDisplay(width),
        _ when ListDelta(change) is { } delta => Cut(delta, width),
        _ => $"{change.Vanilla!.ToDisplay(width / 2)} → {change.Value!.ToDisplay(width / 2)}",
    };

    /// <summary>
    /// Numa lista comparada inteira, mostra só os elementos que mudaram: por posição se o tamanho é o
    /// mesmo, senão os que entraram e saíram.
    /// </summary>
    private static string? ListDelta(Change change)
    {
        if (change.Path.Field.Segments is [.., { Kind: SegmentKind.Order }]) return null;
        if (Items(change.Vanilla) is not { Count: > 1 } before || Items(change.Value) is not { Count: > 1 } after) return null;
        if (before.Count == after.Count)
        {
            var changed = Enumerable.Range(0, before.Count).Where(i => !before[i].SameValue(after[i])).ToList();
            return string.Join("; ", changed.Select(i => $"[{i}] {before[i].ToDisplay(50)} → {after[i].ToDisplay(50)}"));
        }
        var removed = Except(before, after).Select(n => "− " + n.ToDisplay(50));
        var added = Except(after, before).Select(n => "+ " + n.ToDisplay(50));
        return string.Join("; ", removed.Concat(added));
    }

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

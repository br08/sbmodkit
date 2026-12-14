using SbModKit.Core.Domain;
using SbModKit.Core.Values;

namespace SbModKit.Edit;

/// <summary>
/// Aplica mudanças a uma sequência cujos elementos têm identidade: linhas de tabela, arrays com chave,
/// mapas e arrays JSON.
/// </summary>
internal static class KeyedSequence
{
    private sealed record Entry<T>(PathSegment? Id, T Item, IReadOnlyList<PathSegment>? Siblings);

    /// <param name="ids">Identidade de cada elemento; nula se nenhuma mudança pode alcançá-lo.</param>
    /// <param name="patch">Devolve o elemento depois das mudanças que caem nele ou dentro dele.</param>
    /// <param name="create">Cria o elemento de uma mudança que o acrescenta.</param>
    public static List<T> Apply<T>(
        IReadOnlyList<T> items, IReadOnlyList<PathSegment?> ids, PathTree<Change> changes, Func<T, PathTree<Change>, T> patch, Func<Change, T> create)
    {
        var entries = items.Select((item, i) => new Entry<T>(ids[i], item, null)).ToList();
        if (changes[PathSegment.Order] is { } order) entries = Reorder(entries, (ListNode)order.Items.Single().Value!);

        var left = changes.Children.Where(c => c.Segment!.Kind != SegmentKind.Order).ToDictionary(c => c.Segment!);
        var result = new LinkedList<Entry<T>>();
        var nodes = new Dictionary<PathSegment, LinkedListNode<Entry<T>>>();
        foreach (var entry in entries)
        {
            if (entry.Id is not null && left.Remove(entry.Id, out var node))
            {
                if (node.Own() is { Kind: ChangeKind.Removed }) continue;
                if (node.Items.Any(c => c.Kind == ChangeKind.Added)) throw new InvalidOperationException($"{node.Items[0].Path} já existe.");
                Append(entry with { Item = patch(entry.Item, node) });
            }
            else
            {
                Append(entry);
            }
        }

        // Por mod e, em cada mod, na ordem dele: um elemento novo pode se apoiar em outro que acabou de entrar.
        var added = left.Values.Select(n => (Id: n.Segment!, Change: n.Own() is { Kind: ChangeKind.Added } change ? change : throw Missing(n)));
        foreach (var group in added.GroupBy(a => a.Change.Placement?.Siblings))
        {
            foreach (var (id, change) in group.OrderBy(a => a.Change.Placement?.Index ?? 0)) Insert(id, change);
        }
        return [.. result.Select(e => e.Item)];

        void Append(Entry<T> entry)
        {
            var node = result.AddLast(entry);
            if (entry.Id is not null) nodes.Add(entry.Id, node);
        }

        void Insert(PathSegment id, Change change)
        {
            var entry = new Entry<T>(id, create(change), change.Placement?.Siblings);
            if (change.Placement is not { } placement)
            {
                Append(entry);
                return;
            }
            LinkedListNode<Entry<T>>? previous = null;
            for (var i = placement.Index - 1; i >= 0 && previous is null; i--) nodes.TryGetValue(placement.Siblings[i], out previous);

            // Depois do vizinho, mas sem se meter entre os elementos que outro mod já pôs ali.
            var next = previous is null ? result.First : previous.Next;
            while (next is { Value.Siblings: { } other } && !ReferenceEquals(other, placement.Siblings)) (previous, next) = (next, next.Next);
            nodes.Add(id, previous is null ? result.AddFirst(entry) : result.AddAfter(previous, entry));
        }
    }

    /// <summary>
    /// Põe na ordem pedida os elementos que ela cita. Eles continuam ocupando os mesmos lugares, então
    /// quem a ordem não cita não sai de onde está.
    /// </summary>
    private static List<Entry<T>> Reorder<T>(List<Entry<T>> entries, ListNode order)
    {
        var rank = order.Items.Select((item, i) => (Id: (PathSegment)item.Source!, Rank: i)).ToDictionary(o => o.Id, o => o.Rank);
        var places = Enumerable.Range(0, entries.Count).Where(i => entries[i].Id is { } id && rank.ContainsKey(id)).ToList();
        if (places.Count != rank.Count) throw new InvalidOperationException("A nova ordem cita elementos que a lista não tem.");
        var result = entries.ToList();
        foreach (var (place, entry) in places.Zip(places.Select(i => entries[i]).OrderBy(e => rank[e.Id!]))) result[place] = entry;
        return result;
    }

    internal static InvalidOperationException Missing(PathTree<Change> node) => new($"{node.All().First().Path} não existe no asset que está sendo editado.");

    /// <summary>A mudança que troca, tira ou põe o elemento inteiro; nula se todas são dentro dele.</summary>
    internal static Change? Own(this PathTree<Change> node) => node switch
    {
        { Items: [] } => null,
        { Items: [var change], Children: [] } => change,
        _ => throw new InvalidOperationException($"Há mais de uma mudança para {node.Items[0].Path}."),
    };
}

using SbModKit.Core.Domain;
using SbModKit.Core.Values;

namespace SbModKit.Edit;

/// <summary>
/// Aplica mudanças a uma sequência cujos elementos têm identidade: linhas de tabela, arrays com chave,
/// mapas e arrays JSON.
/// </summary>
internal static class KeyedSequence
{
    /// <param name="ids">Identidade de cada elemento; nula se nenhuma mudança pode alcançá-lo.</param>
    /// <param name="patch">Devolve o elemento depois das mudanças que caem nele ou dentro dele.</param>
    /// <param name="create">Cria o elemento de uma mudança que o acrescenta.</param>
    public static List<T> Apply<T>(
        IReadOnlyList<T> items, IReadOnlyList<PathSegment?> ids, PathTree<Change> changes, Func<T, PathTree<Change>, T> patch, Func<Change, T> create)
    {
        var entries = items.Select((item, i) => new Entry<T>(ids[i], item, null)).ToList();
        if (changes[PathSegment.Order] is { } order) entries = Reorder(entries, (ListNode)order.Items.Single().Value!);

        var left = changes.Children.Where(c => c.Segment!.Kind != SegmentKind.Order).ToDictionary(c => c.Segment!);
        var result = new Sequence<T>();
        foreach (var entry in entries)
        {
            if (entry.Id is not null && left.Remove(entry.Id, out var node))
            {
                if (node.Own() is { Kind: ChangeKind.Removed }) continue;
                if (node.Items.Any(c => c.Kind == ChangeKind.Added)) throw new InvalidOperationException(Tr($"{node.Items[0].Path} already exists."));
                result.Append(entry with { Item = patch(entry.Item, node) });
            }
            else
            {
                result.Append(entry);
            }
        }

        // Por mod e, em cada mod, na ordem dele: um elemento novo pode se apoiar em outro que acabou de entrar.
        var added = left.Values.Select(n => (Id: n.Segment!, Change: n.Own() is { Kind: ChangeKind.Added } change ? change : throw Missing(n)));
        foreach (var group in added.GroupBy(a => a.Change.Placement?.Siblings))
        {
            foreach (var (id, change) in group.OrderBy(a => a.Change.Placement?.Index ?? 0)) result.Insert(id, create(change), change.Placement);
        }
        return result.ToList();
    }

    internal static InvalidOperationException Missing(PathTree<Change> node) => new(Tr($"{node.All().First().Path} doesn't exist in the asset being edited."));

    /// <summary>A mudança que troca, tira ou põe o elemento inteiro; nula se todas são dentro dele.</summary>
    internal static Change? Own(this PathTree<Change> node) => node switch
    {
        { Items: [] } => null,
        { Items: [var change], Children: [] } => change,
        _ => throw new InvalidOperationException(Tr($"There's more than one change for {node.Items[0].Path}.")),
    };

    /// <summary>
    /// Põe na ordem pedida os elementos que ela cita. Eles continuam ocupando os mesmos lugares, então
    /// quem a ordem não cita não sai de onde está.
    /// </summary>
    private static List<Entry<T>> Reorder<T>(List<Entry<T>> entries, ListNode order)
    {
        var rank = order.Items.Select((item, i) => (Id: (PathSegment)item.Source!, Rank: i)).ToDictionary(o => o.Id, o => o.Rank);
        var places = Enumerable.Range(0, entries.Count).Where(i => entries[i].Id is { } id && rank.ContainsKey(id)).ToList();
        if (places.Count != rank.Count) throw new InvalidOperationException(Tr("The new order mentions elements that the list doesn't have."));
        var result = entries.ToList();
        foreach (var (place, entry) in places.Zip(places.Select(i => entries[i]).OrderBy(e => rank[e.Id!]))) result[place] = entry;
        return result;
    }

    /// <param name="Siblings">Vizinhos no mod que acrescentou o elemento; nulo se ele já existia.</param>
    private sealed record Entry<T>(PathSegment? Id, T Item, IReadOnlyList<PathSegment>? Siblings);

    private sealed class Sequence<T>
    {
        private readonly LinkedList<Entry<T>> _entries = new();
        private readonly Dictionary<PathSegment, LinkedListNode<Entry<T>>> _byId = [];

        public void Append(Entry<T> entry)
        {
            var node = _entries.AddLast(entry);
            if (entry.Id is not null) _byId.Add(entry.Id, node);
        }

        public void Insert(PathSegment id, T item, Placement? placement)
        {
            var entry = new Entry<T>(id, item, placement?.Siblings);
            if (placement is null)
            {
                Append(entry);
                return;
            }
            var (previous, limit) = PlaceFor(id, placement);
            // Depois do vizinho, mas sem se meter entre os elementos que outro mod já pôs ali.
            for (var next = previous is null ? _entries.First : previous.Next;
                next is { Value.Siblings: { } other } && next != limit && !ReferenceEquals(other, placement.Siblings);
                next = next.Next)
            {
                previous = next;
            }
            _byId.Add(id, previous is null ? _entries.AddFirst(entry) : _entries.AddAfter(previous, entry));
        }

        public List<T> ToList() => [.. _entries.Select(e => e.Item)];

        /// <summary>
        /// Depois de quem o elemento entra: do mais próximo, entre os que vêm antes dele no mod, que esteja
        /// aqui. Já entre repetidos, que só se distinguem pela ordem, vale sempre a do mod.
        /// </summary>
        /// <returns>O vizinho, nulo se for para ficar no começo, e o elemento que não pode ser ultrapassado.</returns>
        private (LinkedListNode<Entry<T>>? Previous, LinkedListNode<Entry<T>>? Limit) PlaceFor(PathSegment id, Placement placement)
        {
            LinkedListNode<Entry<T>>? previous = null;
            for (var i = placement.Index - 1; i >= 0 && previous is null; i--) _byId.TryGetValue(placement.Siblings[i], out previous);

            var before = new HashSet<LinkedListNode<Entry<T>>>();
            var after = new HashSet<LinkedListNode<Entry<T>>>();
            for (var i = 0; id.Kind == SegmentKind.Element && i < placement.Siblings.Count; i++)
            {
                var sibling = placement.Siblings[i];
                if (i != placement.Index && sibling.Key.Equals(id.Key, StringComparison.OrdinalIgnoreCase) && _byId.TryGetValue(sibling, out var node)) (i < placement.Index ? before : after).Add(node);
            }
            if (before.Count + after.Count == 0) return (previous, null);

            var reached = previous is null;
            for (var node = _entries.First; node is not null; node = node.Next)
            {
                if (after.Contains(node)) return (reached ? previous : node.Previous, node);
                if (reached && before.Contains(node)) previous = node;
                if (node == previous) reached = true;
            }
            return (previous, null);
        }
    }
}

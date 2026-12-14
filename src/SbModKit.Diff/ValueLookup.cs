using SbModKit.Core.Values;

namespace SbModKit.Diff;

/// <summary>Acha um valor dentro de uma árvore pelo caminho que o diff daria a ele.</summary>
public static class ValueLookup
{
    /// <returns>Nulo se o caminho não existe.</returns>
    public static ValueNode? Find(ValueNode root, ValuePath path)
    {
        ValueNode? node = root;
        foreach (var segment in path.Segments)
        {
            if (node is JsonCellNode cell) node = cell.Root;
            node = (segment.Kind, node) switch
            {
                (SegmentKind.Field, StructNode n) => n[segment.Name],
                (SegmentKind.Element or SegmentKind.Item, ListNode n) => At(ListAligner.Identify(n, segment), i => n.Items[i]),
                (SegmentKind.Entry, MapNode n) => At(ListAligner.Identify(n), i => n.Entries[i].Value),
                _ => null,
            };
            if (node is null) return null;

            ValueNode? At(IReadOnlyList<PathSegment>? ids, Func<int, ValueNode> item)
            {
                for (var i = 0; i < (ids?.Count ?? 0); i++)
                {
                    if (ids![i].Equals(segment)) return item(i);
                }
                return null;
            }
        }
        return node;
    }
}

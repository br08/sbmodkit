using SbModKit.Core.Values;

namespace SbModKit.Core.Domain;

/// <summary>
/// Listas em que a mesma chave aparece mais de uma vez, como um efeito aplicado em dois momentos. O
/// número que distingue os repetidos (<c>[Alias=X#2]</c>) sai da comparação da lista inteira, então as
/// mudanças de uma lista dessas só fazem sentido juntas.
/// </summary>
public static class RepeatedElements
{
    /// <summary>Para cada mudança que mexe numa lista com repetidos, o endereço da lista.</summary>
    public static IReadOnlyDictionary<Change, EntryPath> ListsOf(IReadOnlyCollection<Change> changes)
    {
        var lists = changes.Select(ListOf).OfType<EntryPath>().ToHashSet();
        var found = new Dictionary<Change, EntryPath>(ReferenceEqualityComparer.Instance);
        if (lists.Count == 0) return found;
        foreach (var change in changes)
        {
            if (lists.FirstOrDefault(l => l.Contains(change.Path)) is { } list) found.Add(change, list);
        }
        return found;
    }

    /// <summary>A lista mais externa em que a mudança cita um elemento numerado; nula se não cita nenhum.</summary>
    private static EntryPath? ListOf(Change change)
    {
        var segments = change.Path.Field.Segments;
        for (var i = 0; i < segments.Count; i++)
        {
            var repeated = segments[i].Kind == SegmentKind.Order ? CitesRepeated(change.Value) || CitesRepeated(change.Vanilla) : segments[i].Occurrence > 1;
            if (repeated) return change.Path.WithField(ValuePath.Of([.. segments.Take(i)]));
        }
        return null;
    }

    private static bool CitesRepeated(ValueNode? order) => order is ListNode list && list.Items.Any(i => i.Source is PathSegment { Occurrence: > 1 });
}

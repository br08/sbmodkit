using SbModKit.Core.Domain;
using SbModKit.Core.Values;
using SbModKit.Diff;

namespace SbModKit.Edit;

internal static class Identities
{
    /// <summary>Identidade de cada elemento da lista, pelo mesmo critério com que as mudanças dela foram calculadas.</summary>
    public static IReadOnlyList<PathSegment> Of(ListNode list, PathTree<Change> changes)
    {
        var sample = changes.Children.Select(c => c.Segment!).FirstOrDefault(s => s.Kind != SegmentKind.Order)
            // Só a ordem mudou: os elementos citados nela dizem qual é o critério.
            ?? ((ListNode)changes.All().First().Value!).Items.Select(i => (PathSegment)i.Source!).First();
        return ListAligner.Identify(list, sample) ?? throw new InvalidOperationException(Tr($"The elements of {changes.All().First().Path} no longer have an identity of their own."));
    }
}

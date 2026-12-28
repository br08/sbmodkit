using SbModKit.Core.Domain;
using SbModKit.Core.Values;
using SbModKit.Diff;

namespace SbModKit.Edit;

/// <summary>
/// Invariante anti-corrupção (§5.1): o resultado tem de diferir do jogo exatamente pelas mudanças
/// aceitas, sem faltar e sem sobrar nenhuma.
/// </summary>
public static class ChangeCheck
{
    /// <summary>Confere um asset relido do pacote pronto, inclusive o que numa tabela não pertence a nenhuma linha.</summary>
    /// <param name="accepted">O que foi pedido.</param>
    /// <returns>Cada caminho divergente; vazio se está tudo certo.</returns>
    public static IReadOnlyList<string> FindProblems(IReadOnlyCollection<Change> accepted, AssetTree vanilla, AssetTree result, Func<AssetTree, AssetTree, AssetDiff> compare)
    {
        var diff = compare(vanilla, result);
        if (diff.Kind != AssetDiffKind.Values) return [$"{diff.GamePath}: {string.Join(" ", diff.Warnings)}"];
        var problems = new List<string>(FindProblems(accepted, diff.Changes));
        if (vanilla.Table is not { } before || result.Table is not { } after) return problems;
        if (!before.Properties.SameValue(after.Properties)) problems.Add(Tr($"{diff.GamePath}: the table's properties changed without anyone asking"));
        if (!before.RowNames.Where(after.Contains).SequenceEqual(after.RowNames.Where(before.Contains), StringComparer.OrdinalIgnoreCase)) problems.Add(Tr($"{diff.GamePath}: the order of the rows changed without anyone asking"));
        return problems;
    }

    /// <param name="accepted">O que foi pedido.</param>
    /// <param name="found">Diff entre o jogo e o resultado.</param>
    public static IReadOnlyList<string> FindProblems(IReadOnlyCollection<Change> accepted, IEnumerable<Change> found)
    {
        var problems = new List<string>();
        var left = found.GroupBy(AddressOf).ToDictionary(g => g.Key, g => g.ToList());
        foreach (var wanted in accepted)
        {
            var candidates = left.GetValueOrDefault(AddressOf(wanted)) ?? [];
            var actual = candidates.Find(c => IsSame(wanted, c)) ?? candidates.FirstOrDefault();
            if (actual is not null) candidates.Remove(actual);
            if (IsOrder(wanted.Path))
            {
                if (!SameOrder(wanted, actual, accepted)) problems.Add(Tr($"{wanted.Path}: the elements aren't in the requested order"));
            }
            else if (actual is null)
            {
                problems.Add(Tr($"{wanted.Path}: the requested change isn't in the package"));
            }
            else if (!IsSame(wanted, actual))
            {
                problems.Add(Tr($"{wanted.Path}: it should be {wanted.Value?.ToDisplay() ?? Tr("no such entry")}, but it's {actual.Value?.ToDisplay() ?? Tr("no such entry")}"));
            }
        }
        problems.AddRange(left.Values.SelectMany(c => c).Select(c => Tr($"{c.Path}: it changed without anyone asking ({ChangeText.Values(c)})")));
        return problems;
    }

    /// <summary>
    /// Entre elementos da mesma chave que entram ou saem, o número é só a ordem em que aparecem: se um
    /// deles foi desligado, o seguinte passa a ter o número dele. O que os distingue é o conteúdo.
    /// </summary>
    private static EntryPath AddressOf(Change change) =>
        change is { Kind: ChangeKind.Added or ChangeKind.Removed, Path.Field.Segments: [.., { Kind: SegmentKind.Element, Occurrence: > 1 } element] }
            ? change.Path.WithField(ParentOf(change.Path).Field.Append(PathSegment.Element(element.Name, element.Key)))
            : change.Path;

    private static bool IsSame(Change wanted, Change actual) => wanted.Value is null
        ? actual.Value is null && wanted.Vanilla!.SameValue(actual.Vanilla)
        : wanted.Value.SameValue(actual.Value);

    private static bool IsOrder(EntryPath path) => path.Field.Segments is [.., { Kind: SegmentKind.Order }];

    /// <summary>
    /// Compara só os elementos que sobraram: outra mudança aceita pode ter tirado um dos que a ordem
    /// cita, e a ordem do resultado cita também os que o mod tirava e continuaram lá.
    /// </summary>
    private static bool SameOrder(Change wanted, Change? actual, IReadOnlyCollection<Change> accepted)
    {
        var list = ParentOf(wanted.Path);
        var removed = accepted
            .Where(c => c.Kind == ChangeKind.Removed && !c.Path.Field.IsEmpty && ParentOf(c.Path).Equals(list))
            .Select(c => c.Path.Field.Segments[^1])
            .ToHashSet();
        var expected = Ids(wanted.Value).Where(id => !removed.Contains(id)).ToList();
        var cited = expected.ToHashSet();
        return expected.SequenceEqual(Ids(actual?.Value ?? wanted.Vanilla).Where(cited.Contains));
    }

    private static EntryPath ParentOf(EntryPath path) => path.WithField(ValuePath.Of([.. path.Field.Segments.SkipLast(1)]));

    private static IEnumerable<PathSegment> Ids(ValueNode? order) => ((ListNode)order!).Items.Select(i => (PathSegment)i.Source!);
}

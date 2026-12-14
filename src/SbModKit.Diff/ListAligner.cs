using SbModKit.Core.Domain;
using SbModKit.Core.Values;

namespace SbModKit.Diff;

/// <summary>
/// Identidade de cada elemento de duas versões de uma lista. Elementos com o mesmo segmento são o
/// mesmo elemento.
/// </summary>
public sealed record ListAlignment(IReadOnlyList<PathSegment> Vanilla, IReadOnlyList<PathSegment> Mod);

public static class ListAligner
{
    /// <summary>Casa os elementos das duas listas; nulo quando elas não têm chave natural e só podem ser comparadas inteiras.</summary>
    public static ListAlignment? Align(ArrayRules rules, string scope, string column, ListNode vanilla, ListNode mod)
    {
        if (rules.IsPositional(scope, column)) return null;
        var all = vanilla.Items.Concat(mod.Items).ToList();
        if (all.Count == 0) return null;

        if (all.TrueForAll(i => i is StructNode))
        {
            var key = rules.Keys.FirstOrDefault(k => all.TrueForAll(i => KeyOf((StructNode)i, k) is not null));
            return key is null ? null : AlignByKey(key, vanilla, mod);
        }
        if (all.TrueForAll(i => i is ScalarNode s && !IsBlank(s)) && rules.IsSet(scope, column))
        {
            var ours = vanilla.Items.Select(ItemSegment).ToList();
            var theirs = mod.Items.Select(ItemSegment).ToList();
            // Com repetição não é um conjunto, seja qual for a regra.
            if (HasRepetition(ours) || HasRepetition(theirs)) return null;
            return new ListAlignment(ours, theirs);
        }
        return null;
    }

    /// <summary>
    /// Identidade de cada elemento da lista original, do mesmo jeito que <see cref="Align"/> os
    /// identificou ao comparar. É assim que quem aplica uma mudança acha o elemento dela.
    /// </summary>
    /// <param name="sample">Qualquer segmento de uma mudança nesta lista; diz qual foi o critério.</param>
    /// <returns>Nulo se o critério não serve para todos os elementos.</returns>
    public static IReadOnlyList<PathSegment>? Identify(ListNode list, PathSegment sample)
    {
        switch (sample.Kind)
        {
            case SegmentKind.Element when list.Items.All(i => i is StructNode node && KeyOf(node, sample.Name) is not null):
                return Number(sample.Name, list);
            case SegmentKind.Item when list.Items.All(i => i is ScalarNode s && !IsBlank(s)):
                var items = list.Items.Select(ItemSegment).ToList();
                return HasRepetition(items) ? null : items;
            default:
                return null;
        }
    }

    /// <summary>Identidade de cada entrada de um mapa; nulo se as chaves não são valores simples e distintos.</summary>
    public static IReadOnlyList<PathSegment>? Identify(MapNode map)
    {
        if (!map.Entries.All(e => e.Key is ScalarNode)) return null;
        var entries = map.Entries.Select(e => PathSegment.Entry(((ScalarNode)e.Key).Text)).ToList();
        return HasRepetition(entries) ? null : entries;
    }

    /// <summary>
    /// Casa por chave. Quando a chave se repete (o mesmo efeito aplicado em dois momentos), os
    /// elementos idênticos são casados primeiro, de preferência na mesma posição entre os repetidos, e
    /// só o resto vai pela ordem. Assim, remover o primeiro de dois não aparece como "o primeiro mudou e
    /// o segundo sumiu", nem mudar o primeiro aparece como uma troca de ordem.
    /// </summary>
    private static ListAlignment AlignByKey(string keyField, ListNode vanilla, ListNode mod)
    {
        var ours = Number(keyField, vanilla);
        var vanillaByKey = Enumerable.Range(0, ours.Count).ToLookup(i => ours[i].Key, StringComparer.OrdinalIgnoreCase);
        var theirs = new PathSegment?[mod.Items.Count];
        foreach (var group in Enumerable.Range(0, theirs.Length).GroupBy(i => KeyOf((StructNode)mod.Items[i], keyField)!, StringComparer.OrdinalIgnoreCase))
        {
            var known = vanillaByKey[group.Key].ToList();
            var free = known.ToList();
            var here = group.ToList();
            for (var n = 0; n < Math.Min(known.Count, here.Count); n++)
            {
                if (Same(known[n], here[n])) Match(known[n], here[n]);
            }
            foreach (var i in here.Where(i => theirs[i] is null))
            {
                if (free.FindIndex(v => Same(v, i)) is var same and >= 0) Match(free[same], i);
            }
            var occurrences = known.Count;
            foreach (var i in here.Where(i => theirs[i] is null))
            {
                if (free.Count > 0) Match(free[0], i);
                else theirs[i] = PathSegment.Element(keyField, group.Key, ++occurrences);
            }

            void Match(int original, int i)
            {
                theirs[i] = ours[original];
                free.Remove(original);
            }
        }
        return new ListAlignment(ours, theirs!);

        bool Same(int original, int i) => vanilla.Items[original].SameValue(mod.Items[i]);
    }

    private static List<PathSegment> Number(string keyField, ListNode list)
    {
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var segments = new List<PathSegment>(list.Items.Count);
        foreach (var item in list.Items)
        {
            var key = KeyOf((StructNode)item, keyField)!;
            segments.Add(PathSegment.Element(keyField, key, seen[key] = seen.GetValueOrDefault(key) + 1));
        }
        return segments;
    }

    private static string? KeyOf(StructNode node, string field) => node[field] is ScalarNode s && !IsBlank(s) ? s.Text : null;

    private static bool IsBlank(ScalarNode s) => s.Text.Length == 0 || s.Text.Equals("None", StringComparison.OrdinalIgnoreCase);

    private static PathSegment ItemSegment(ValueNode node) => PathSegment.Item(((ScalarNode)node).Text);

    private static bool HasRepetition(List<PathSegment> segments) => segments.ToHashSet().Count != segments.Count;
}

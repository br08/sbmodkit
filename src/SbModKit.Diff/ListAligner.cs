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
    /// Casa por chave. Quando a chave se repete (o mesmo efeito aplicado em dois momentos), os
    /// elementos idênticos são casados primeiro e só o resto vai pela ordem. Assim, remover o primeiro
    /// de dois não aparece como "o primeiro mudou e o segundo sumiu".
    /// </summary>
    private static ListAlignment AlignByKey(string keyField, ListNode vanilla, ListNode mod)
    {
        var vanillaByKey = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
        var ours = new PathSegment[vanilla.Items.Count];
        for (var i = 0; i < ours.Length; i++)
        {
            var key = KeyOf((StructNode)vanilla.Items[i], keyField)!;
            if (!vanillaByKey.TryGetValue(key, out var indices)) vanillaByKey[key] = indices = [];
            indices.Add(i);
            ours[i] = PathSegment.Element(keyField, key, indices.Count);
        }

        var theirs = new PathSegment[mod.Items.Count];
        foreach (var group in Enumerable.Range(0, theirs.Length).GroupBy(i => KeyOf((StructNode)mod.Items[i], keyField)!, StringComparer.OrdinalIgnoreCase))
        {
            List<int> free = vanillaByKey.TryGetValue(group.Key, out var known) ? [.. known] : [];
            var occurrences = free.Count;
            var pending = new List<int>();
            foreach (var i in group)
            {
                var same = free.FindIndex(v => vanilla.Items[v].SameValue(mod.Items[i]));
                if (same < 0)
                {
                    pending.Add(i);
                    continue;
                }
                theirs[i] = ours[free[same]];
                free.RemoveAt(same);
            }
            foreach (var i in pending)
            {
                if (free.Count > 0)
                {
                    theirs[i] = ours[free[0]];
                    free.RemoveAt(0);
                }
                else
                {
                    theirs[i] = PathSegment.Element(keyField, group.Key, ++occurrences);
                }
            }
        }
        return new ListAlignment(ours, theirs);
    }

    private static string? KeyOf(StructNode node, string field) => node[field] is ScalarNode s && !IsBlank(s) ? s.Text : null;

    private static bool IsBlank(ScalarNode s) => s.Text.Length == 0 || s.Text.Equals("None", StringComparison.OrdinalIgnoreCase);

    private static PathSegment ItemSegment(ValueNode node) => PathSegment.Item(((ScalarNode)node).Text);

    private static bool HasRepetition(List<PathSegment> segments) => segments.ToHashSet().Count != segments.Count;
}

using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Core.Values;

namespace SbModKit.Knowledge.Grouping;

/// <summary>
/// Junta as mudanças de um mod em grupos (§6). Primeiro valem as citações entre linhas mudadas: são
/// dependências de verdade. O que sobra é juntado por semelhança: mesmo efeito citado, mesma troca de
/// texto, ou linhas da mesma família com as mesmas colunas.
/// </summary>
public sealed class ChangeGrouper(KnowledgeBase knowledge)
{
    /// <summary>Dois conjuntos de linhas com esta parte em comum são tratados como a mesma mudança.</summary>
    private const double SameRows = 0.8;

    /// <param name="callers">Quem, no jogo, cita as linhas mudadas.</param>
    /// <param name="names">Nomes que o jogo mostra; sem eles, a explicação usa só os internos.</param>
    public IReadOnlyList<ChangeGroup> Group(ModDiff diff, IEnumerable<RowCallers> callers, GameNames? names = null)
    {
        var explainer = new Explainer(knowledge, callers, names);
        var groups = new List<Draft>();
        var rest = new List<Item>();
        var files = new List<Item>();
        foreach (var change in diff.Changes)
        {
            var item = new Item(change, knowledge.References.Touched(change));
            (change.Path.Export is null ? files : rest).Add(item);
        }

        // O que é só palpite fica à parte do que tem evidência, e a citação quebrada à parte da tabela velha,
        // para cada coisa ser decidida à parte.
        foreach (var suspect in rest.Where(i => i.Change.Suspicion is not null).GroupBy(i => (i.Table, i.Change.Suspicion!.Reason switch
        {
            SuspicionReason.OffTheme => SuspectKind.Guess,
            SuspicionReason.MissingAsset => SuspectKind.Missing,
            _ => SuspectKind.Stale,
        })))
        {
            groups.Add(new Draft([.. suspect], Linked: false, suspect.Key.Item2 switch
            {
                SuspectKind.Guess => Tr($"{suspect.Key.Table}: maybe an old table"),
                SuspectKind.Missing when suspect.All(i => i.Change.Suspicion!.IsMissingShow) => Tr($"{suspect.Key.Table}: shows that don't exist"),
                SuspectKind.Missing => Tr($"{suspect.Key.Table}: files that don't exist"),
                _ => Tr($"{suspect.Key.Table}: probably an old table"),
            }));
        }
        rest.RemoveAll(i => i.Change.Suspicion is not null);
        groups.AddRange(Link(rest));
        if (files.Count > 0) groups.Add(new Draft(files, Linked: false, files.Count == 1 ? GamePath.ShortName(files[0].Change.Path.Asset) : Tr("Whole files replaced")));

        var titles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return
        [
            .. groups
                .OrderBy(g => g.Items.All(i => i.Change.Suspicion is not null))
                // Mecânicas novas primeiro; depois, o que mexe em mais lugares.
                .ThenByDescending(g => g.Linked && g.Items.Any(i => i.IsNewRow))
                .ThenByDescending(g => g.Items.Count)
                .Select(g => Finish(g, titles, explainer)),
        ];
    }

    private sealed record Draft(IReadOnlyList<Item> Items, bool Linked, string? Title = null);

    private enum SuspectKind
    {
        Stale,
        Guess,
        Missing,
    }

    private sealed class Item(Change change, IReadOnlyList<RowReference> references)
    {
        public Change Change { get; } = change;

        public IReadOnlyList<RowReference> References { get; } = references;

        /// <summary>A tabela, ou a classe do objeto num asset que não é uma.</summary>
        public string Table { get; } = change.Path.Scope;

        /// <summary>A linha, ou o objeto num asset que não é tabela.</summary>
        public string Row { get; } = change.Path.Container ?? "";

        public RowId Id => new(Table, Row);

        /// <summary>Elemento de array em que a mudança mexe, como o <c>X</c> de <c>[Alias=X].Valor</c>.</summary>
        public string? Subject { get; } = change.Path.Field.Segments.LastOrDefault(s => s.Kind is SegmentKind.Element or SegmentKind.Item)?.Key;

        public bool IsNewRow => Change is { Kind: ChangeKind.Added, Path.Field.IsEmpty: true };

        public string Column => Change.Path.Field.FieldNames;

        /// <summary>Textos pelos quais a mudança pode ser reconhecida.</summary>
        /// <param name="linked">
        /// A mudança faz parte de uma mecânica. Nesse caso a coluna não conta: ela diz muito sobre uma
        /// mudança solta ("duração") e nada sobre a mecânica.
        /// </param>
        public IEnumerable<string> Names(bool linked)
        {
            if (Subject is not null) yield return Subject;
            yield return Row;
            foreach (var reference in References) yield return reference.Name;
            if (Change.Value is ScalarNode { Type: ScalarType.Str or ScalarType.Name } text) yield return text.Text;
            if (!linked) yield return Column;
        }
    }

    private List<Draft> Link(List<Item> items)
    {
        var sets = new DisjointSets(items.Count);
        var linked = new HashSet<int>();
        var rows = Enumerable.Range(0, items.Count).GroupBy(i => items[i].Id).ToDictionary(g => g.Key, g => g.ToList());

        // Mudanças iguais espalhadas por várias linhas, como "[Alias=BurstGauge].CalculationValue" em
        // 35 golpes, formam o próprio grupo em vez de seguir o resto de cada linha.
        var shared = items.Where(i => i.Subject is not null)
            .GroupBy(i => new RowId(i.Table, i.Subject!))
            .Where(g => g.Select(i => i.Id).Distinct().Count() > 1 && !g.SelectMany(i => i.References).SelectMany(r => r.Targets).Any(rows.ContainsKey))
            .Select(g => g.Key)
            .ToHashSet();
        bool IsShared(Item item) => item.Subject is not null && shared.Contains(new RowId(item.Table, item.Subject));

        for (var i = 0; i < items.Count; i++)
        {
            foreach (var reference in items[i].References)
            {
                foreach (var target in reference.Targets.Where(t => !t.Equals(items[i].Id) && rows.ContainsKey(t)))
                {
                    var others = rows[target];
                    var isNew = items[others[0]].IsNewRow;
                    // Verificar se uma linha que já existia está ativa não liga as duas mudanças.
                    if (reference.IsCheck && !isNew) continue;
                    foreach (var other in others.Where(o => !IsShared(items[o])))
                    {
                        sets.Union(i, other);
                        linked.Add(i);
                        linked.Add(other);
                    }
                }
            }
        }

        // O resto de uma linha acompanha o único grupo de que ela participa.
        foreach (var row in rows.Values)
        {
            var roots = row.Where(linked.Contains).Select(sets.Find).Distinct().ToList();
            if (roots.Count != 1) continue;
            foreach (var i in row.Where(i => !linked.Contains(i) && !IsShared(items[i])))
            {
                sets.Union(roots[0], i);
                linked.Add(i);
            }
        }

        var free = Enumerable.Range(0, items.Count).Where(i => !linked.Contains(i)).ToList();
        JoinSimilar(items, free, sets, IsShared);
        var drafts = Enumerable.Range(0, items.Count).GroupBy(sets.Find).Select(g => new Draft([.. g.Select(i => items[i])], linked.Contains(g.Key))).ToList();
        // Uma mecânica e mudanças soltas com o mesmo nome conhecido são a mesma coisa para quem lê.
        return
        [
            .. drafts.Select(d => (Draft: d, Known: KnownGroupOf(d))).GroupBy(d => d.Known ?? (object)d.Draft).Select(g => g.Count() == 1
                ? g.First().Draft
                : new Draft([.. g.SelectMany(d => d.Draft.Items)], g.Any(d => d.Draft.Linked))),
        ];
    }

    private KnownGroup? KnownGroupOf(Draft draft) => knowledge.KnownGroupOf(draft.Items.Select(i => (i.Table, i.Names(draft.Linked))));

    private void JoinSimilar(List<Item> items, List<int> free, DisjointSets sets, Func<Item, bool> isShared)
    {
        var known = free.ToLookup(i => knowledge.KnownGroupOf(items[i].Table, items[i].Subject is { } subject && isShared(items[i]) ? [subject] : items[i].Names(linked: false)));
        foreach (var group in known.Where(g => g.Key is not null)) sets.UnionAll(group);

        var byTopic = known[null].ToLookup(i => isShared(items[i])
            ? new RowId(items[i].Table, items[i].Subject!)
            : TextEdit.Of(items[i].Change) is { } edit ? (items[i].Table, edit) : (object?)null);
        foreach (var topic in byTopic.Where(t => t.Key is not null)) sets.UnionAll(topic);
        JoinRows(items, [.. byTopic[null]], sets);
        JoinSameRows(items, [.. known[null]], sets);
    }

    /// <summary>Linhas com as mesmas colunas mudadas ficam juntas se os valores, ou os nomes das linhas, forem parecidos.</summary>
    private static void JoinRows(List<Item> items, List<int> loose, DisjointSets sets)
    {
        var rows = loose.GroupBy(i => items[i].Id).Select(g => (First: g.First(), Id: g.Key, Items: g.ToList())).ToList();
        foreach (var row in rows) sets.UnionAll(row.Items);
        foreach (var alike in rows.GroupBy(r => r.Id.Table.ToLowerInvariant() + "|" + string.Join('|', r.Items.Select(i => items[i].Change.Path.Field.ToString().ToLowerInvariant()).Order())))
        {
            if (alike.First().Items.Count >= 3)
            {
                sets.UnionAll(alike.Select(r => r.First));
                continue;
            }
            foreach (var equal in alike.GroupBy(r => string.Join('|', r.Items.Select(i => $"{items[i].Column}:{items[i].Change.Vanilla?.ToDisplay()}→{items[i].Change.Value?.ToDisplay()}").Order())))
            {
                sets.UnionAll(equal.Select(r => r.First));
            }
            var families = alike.Select(r => (r.First, Family: FamilyOf(r.Id.Row))).OrderBy(r => r.Family.Length).ToList();
            foreach (var (first, family) in families)
            {
                var parent = families.First(f => family.Equals(f.Family, StringComparison.OrdinalIgnoreCase)
                    || (f.Family.Contains('_') && family.StartsWith(f.Family + "_", StringComparison.OrdinalIgnoreCase)));
                sets.Union(parent.First, first);
            }
        }
    }

    /// <summary>Junta grupos que mexem nas mesmas linhas, como tirar um efeito e pôr outro em todos os golpes.</summary>
    private static void JoinSameRows(List<Item> items, List<int> free, DisjointSets sets)
    {
        var groups = free.GroupBy(sets.Find).Select(g => (Root: g.Key, Rows: g.Select(i => items[i].Id).ToHashSet())).ToList();
        for (var a = 0; a < groups.Count; a++)
        {
            for (var b = a + 1; b < groups.Count; b++)
            {
                var common = groups[a].Rows.Count(groups[b].Rows.Contains);
                if (common > 0 && common >= SameRows * (groups[a].Rows.Count + groups[b].Rows.Count - common)) sets.Union(groups[a].Root, groups[b].Root);
            }
        }
    }

    /// <summary>Nome da linha até o primeiro número: <c>Gear_AttackSpeed_2_MK2</c> → <c>Gear_AttackSpeed</c>.</summary>
    internal static string FamilyOf(string row)
    {
        var digit = row.AsSpan().IndexOfAnyInRange('0', '9');
        if (digit < 0) return row;
        var family = row[..digit].TrimEnd('_');
        // "P_Eve_1" e "P_Eve_2" não são família só por começarem com "P_Eve".
        return family.Count(c => c == '_') >= 1 && family.Length >= 6 ? family : row;
    }

    private ChangeGroup Finish(Draft draft, HashSet<string> titles, Explainer explainer)
    {
        var changes = draft.Items.Select(i => i.Change).ToList();
        var known = draft.Title is null ? KnownGroupOf(draft) : null;
        var name = draft.Title ?? known?.Title ?? Anchor(draft);
        var title = name;
        for (var n = 2; !titles.Add(title); n++) title = $"{name} ({n})";
        return new ChangeGroup
        {
            Title = title,
            Changes = changes,
            Tags = known is { Tags.Count: > 0 } ? known.Tags : TagsOf(draft.Items),
            Explanation = explainer.Explain(changes),
        };
    }

    /// <summary>Nome que melhor representa o grupo: a linha mais citada dentro dele, ou o que as mudanças têm em comum.</summary>
    private static string Anchor(Draft draft)
    {
        var rows = draft.Items.Select(i => i.Id).Distinct().ToList();
        if (rows.Count == 1) return rows[0].Row;
        if (draft.Linked)
        {
            var cited = draft.Items.SelectMany(i => i.References.Where(r => !r.IsCheck).SelectMany(r => r.Targets).Where(t => !t.Equals(i.Id))).CountBy(t => t).ToDictionary();
            return rows.OrderByDescending(r => cited.GetValueOrDefault(r)).First().Row;
        }
        if (draft.Items.Select(i => i.Subject?.ToLowerInvariant()).Distinct().ToList() is [{ }]) return draft.Items[0].Subject!;
        if (draft.Items.Select(i => TextEdit.Of(i.Change)).Distinct().ToList() is [{ } edit]) return edit.After.Length > 0 ? edit.After : edit.Before;
        var families = rows.Select(r => FamilyOf(r.Row)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(f => f.Length).ToList();
        if (families.All(f => f.StartsWith(families[0], StringComparison.OrdinalIgnoreCase))) return families[0];
        // Linhas sem parentesco: o que elas têm em comum são as colunas.
        return $"{rows[0].Table}: {string.Join(", ", draft.Items.Select(i => i.Subject ?? i.Column).Distinct(StringComparer.OrdinalIgnoreCase).Take(2))}";
    }

    private List<string> TagsOf(IReadOnlyList<Item> items)
    {
        var score = new Dictionary<string, int>();
        foreach (var item in items)
        {
            var names = item.Names(linked: false).Append(item.Change.Path.Asset).ToList();
            foreach (var tag in knowledge.TagsOf(item.Table, names)) score[tag] = score.GetValueOrDefault(tag) + 1;
        }
        // Uma etiqueta que só aparece de raspão confunde mais do que ajuda.
        return [.. score.Where(s => s.Value * 4 >= items.Count).OrderByDescending(s => s.Value).Select(s => s.Key).Take(3)];
    }
}

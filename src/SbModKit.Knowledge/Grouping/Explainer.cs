using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Core.Values;

namespace SbModKit.Knowledge.Grouping;

/// <summary>Descreve em árvore o que um grupo de mudanças faz, seguindo quem aciona quem (§6).</summary>
internal sealed class Explainer(KnowledgeBase knowledge, IEnumerable<RowCallers> callers, GameNames? names)
{
    /// <summary>Com mais valores diferentes que isto, a mesma troca de texto é contada uma vez só.</summary>
    private const int MaxValues = 3;

    /// <summary>De várias linhas parecidas, quantas são explicadas uma a uma; das demais, só o nome.</summary>
    private const int MaxAlike = 2;

    /// <summary>A partir daqui, colunas que voltam ao padrão viram um item só.</summary>
    private const int ManyDefaults = 5;

    private readonly ILookup<RowId, RowCallers> _callers = callers.ToLookup(c => new RowId(c.Table, c.Row));

    public IReadOnlyList<OutlineNode> Explain(IReadOnlyList<Change> changes)
    {
        if (changes.All(c => c.Path.Export is null)) return Files(changes);
        if (changes.All(c => c.Suspicion is not null)) return Suspects(changes);
        var rows = changes
            .GroupBy(c => new RowId(c.Path.Scope, c.Path.Container ?? ""))
            .Select(g => new Row(g.Key, [.. g], Links(g.Key.Table, g)))
            .ToList();
        var inside = rows.ToDictionary(r => r.Id);
        return rows.Any(r => Next(r, inside).Any()) ? Chain(rows, inside) : Summary(rows);
    }

    /// <summary>Citação feita por uma linha do mod, e se a mudança a desfez.</summary>
    private sealed record Link(RowReference Reference, bool Removed);

    private sealed record Row(RowId Id, IReadOnlyList<Change> Changes, IReadOnlyList<Link> Links)
    {
        public bool IsNew => Changes is [{ Kind: ChangeKind.Added, Path.Field.IsEmpty: true }];

        public StructNode? Content => Changes[0].Value as StructNode;
    }

    private List<Link> Links(string table, IEnumerable<Change> changes)
    {
        var links = new List<Link>();
        foreach (var change in changes)
        {
            var after = knowledge.References.In(table, change.Path.Field, change.Value).ToList();
            var before = knowledge.References.In(table, change.Path.Field, change.Vanilla).ToList();
            links.AddRange(after.Where(a => !before.Any(a.SameTarget)).Select(a => new Link(a, Removed: false)));
            links.AddRange(before.Where(b => !after.Any(b.SameTarget)).Select(b => new Link(b, Removed: true)));
        }
        return links;
    }

    private static RowId? Target(Link link, Dictionary<RowId, Row> inside) =>
        link.Reference.Targets.Where(inside.ContainsKey).Select(t => (RowId?)t).FirstOrDefault();

    /// <summary>Linhas do grupo que esta aciona.</summary>
    private static IEnumerable<RowId> Next(Row row, Dictionary<RowId, Row> inside) =>
        row.Links.Where(l => !l.Removed && l.Reference.IsTrigger).Select(l => Target(l, inside)).OfType<RowId>().Where(t => !t.Equals(row.Id)).Distinct();

    private List<OutlineNode> Chain(List<Row> rows, Dictionary<RowId, Row> inside)
    {
        // Uma linha que o próprio jogo aciona é o começo de uma história, mesmo que outra do grupo também a acione.
        var starts = rows.Where(r => Trigger(r.Id) is not null).Select(r => r.Id).ToHashSet();
        var called = rows.SelectMany(r => Next(r, inside)).ToHashSet();
        var roots = rows
            .Where(r => starts.Contains(r.Id) || !called.Contains(r.Id))
            .OrderByDescending(r => starts.Contains(r.Id))
            .ThenByDescending(r => Reachable(r, inside, starts, []).Count)
            .Concat(rows);

        var nodes = new List<OutlineNode>();
        var seen = new HashSet<RowId>(starts);
        var alike = new Dictionary<string, List<Row>>();
        foreach (var root in roots)
        {
            var trigger = Trigger(root.Id);
            if (trigger is null ? !seen.Add(root.Id) : !starts.Remove(root.Id)) continue;
            var lead = trigger is null ? null : Label(trigger.SourceTable, trigger.Column);
            if (!alike.TryGetValue(lead + Shape(root), out var same)) alike[lead + Shape(root)] = same = [];
            same.Add(root);
            if (same.Count > MaxAlike)
            {
                Reachable(root, inside, starts, seen);
                continue;
            }
            var node = Follow(root, inside, seen);
            if (trigger is not null)
            {
                var origin = new OutlineNode { Key = Tr("in the game, from"), Value = $"{trigger.SourceTable}/{trigger.Examples[0]}", Note = trigger.Count > 1 ? Tr($"and {trigger.Count - 1} more") : null };
                node = node with { Key = lead, Children = [origin, .. node.Children] };
            }
            nodes.Add(node);
        }
        nodes.AddRange(alike.Values.Where(a => a.Count > MaxAlike).Select(a => Rest([.. a.Skip(MaxAlike)])));
        return nodes;
    }

    /// <summary>As linhas parecidas com as que já foram explicadas, só pelo nome.</summary>
    private OutlineNode Rest(IReadOnlyList<Row> rows) => new() { Value = Plural(rows.Count, "{0} more like these", "{0} more like these"), Children = [.. rows.Select(r => Name(r.Id))] };

    /// <summary>O que a linha tem de particular, sem os nomes e números que variam entre linhas irmãs.</summary>
    private static string Shape(Row row) => row.Content is { } content && row.IsNew
        ? string.Join('|', content.Members.Where(m => !StructNode.IsUninteresting(m.Value)).Select(m => m.Value is ScalarNode { Type: ScalarType.Enum or ScalarType.Bool } fixedValue ? $"{m.Name}={fixedValue.Text}" : m.Name))
        : string.Join('|', row.Changes.Select(c => $"{c.Kind}{c.Path.Field.FieldNames}"));

    /// <summary>A coluna do jogo que mais aciona a linha; nulo se nenhuma a aciona.</summary>
    private RowCallers? Trigger(RowId row) =>
        _callers[row].Where(c => new RowReference(c.Column, c.Row, []).IsTrigger).MaxBy(c => c.Count);

    private static HashSet<RowId> Reachable(Row row, Dictionary<RowId, Row> inside, HashSet<RowId> starts, HashSet<RowId> seen)
    {
        if (!seen.Add(row.Id)) return seen;
        foreach (var next in Next(row, inside).Where(n => !starts.Contains(n))) Reachable(inside[next], inside, starts, seen);
        return seen;
    }

    /// <summary>Uma linha do mod: o que ela faz ou o que mudou nela, e o que ela aciona, até o fim da cadeia.</summary>
    private OutlineNode Follow(Row row, Dictionary<RowId, Row> inside, HashSet<RowId> seen)
    {
        var children = row.IsNew ? Describe(row.Id.Table, row.Content!) : Fields([.. row.Changes.Where(c => !IsCitation(row.Id.Table, c)).Select(EditOf)]);

        // Quem é acionado direto daqui é explicado aqui, e não dentro de um irmão que também o aciona.
        var claimed = Next(row, inside).Where(seen.Add).ToHashSet();
        foreach (var column in row.Links.Where(l => !l.Reference.IsCheck && !(row.IsNew && IsActionArgument(l))).GroupBy(l => l.Reference.Column))
        {
            var targets = new List<OutlineNode>();
            var plain = new List<OutlineNode>();
            var followed = new List<Row>();
            foreach (var link in column.OrderByDescending(l => l.Removed).DistinctBy(l => (l.Removed, l.Reference.Name.ToUpperInvariant())))
            {
                if (link.Removed) targets.Add(Name(link.Reference) with { Mark = ChangeKind.Removed });
                else if (Target(link, inside) is { } target && claimed.Remove(target)) followed.Add(inside[target]);
                // Numa linha que já existia, a citação é que é nova.
                else plain.Add(Name(link.Reference) with { Mark = row.IsNew ? null : ChangeKind.Added });
            }
            foreach (var alike in followed.GroupBy(Shape))
            {
                var rest = alike.Count() > MaxAlike + 1 ? alike.Skip(MaxAlike).ToList() : [];
                targets.AddRange(alike.Take(alike.Count() - rest.Count).Select(next => Follow(next, inside, seen)));
                if (rest.Count == 0) continue;
                foreach (var next in rest.SelectMany(r => Next(r, inside))) Reachable(inside[next], inside, [], seen);
                targets.Add(Rest(rest));
            }
            children.Add(OutlineNode.Nest(Label(row.Id.Table, column.Key), [.. targets, .. plain]));
        }
        return Name(row.Id) with { Mark = row.IsNew ? ChangeKind.Added : null, Children = children };
    }

    /// <summary>O argumento já aparece na descrição da ação.</summary>
    private static bool IsActionArgument(Link link) => link.Reference.Column.StartsWith("ActionValue", StringComparison.OrdinalIgnoreCase);

    /// <summary>A mudança é só de citações, que aparecem como ligações, ou troca um vazio por outro.</summary>
    private bool IsCitation(string table, Change change) =>
        (IsBlank(change.Vanilla) && IsBlank(change.Value))
        || new[] { change.Vanilla, change.Value }.SelectMany(v => knowledge.References.In(table, change.Path.Field, v)).Any(r => !r.IsCheck);

    private List<OutlineNode> Summary(List<Row> rows)
    {
        var nodes = rows.Where(r => r.IsNew).Select(r => Name(r.Id) with { Mark = ChangeKind.Added, Children = Describe(r.Id.Table, r.Content!) }).ToList();
        var edits = rows.Where(r => !r.IsNew).SelectMany(r => r.Changes).Select(EditOf).ToList();
        if (edits.Count == 0) return nodes;
        if (SameTextEdit(edits) is { } sameEdit)
        {
            nodes.Add(sameEdit);
            return nodes;
        }
        // Poucas linhas com muitas colunas se leem melhor linha a linha; muitas linhas com as mesmas colunas, coluna a coluna.
        var places = edits.GroupBy(e => e.Place).ToList();
        var columns = edits.Select(e => (ColumnOf(e.Change).ToUpperInvariant(), SubjectOf(e.Change)?.ToUpperInvariant())).Distinct().Count();
        nodes.AddRange(places.Count <= columns ? places.Select(p => p.Key.ToNode() with { Children = Fields([.. p]) }) : Fields(edits, saysWhere: true));
        return nodes;
    }

    /// <summary>Onde está um valor: a linha da tabela ou, nos demais assets, o arquivo.</summary>
    private readonly record struct Place(string Name, string? Note)
    {
        public OutlineNode ToNode() => new() { Value = Name, Note = Note };
    }

    private sealed record Edit(Place Place, Change Change);

    /// <summary>Um golpe tem várias chaves do mesmo tipo, numeradas; o que interessa a quem lê é o golpe, que é o arquivo.</summary>
    private Edit EditOf(Change change) => new(change.Path.Row is { } row ? new Place(row, names?.OfRow(change.Path.Scope, row)) : new Place(GamePath.ShortName(change.Path.Asset), null), change);

    private static string ColumnOf(Change change) => change.Path.Field.FieldNames;

    /// <summary>Os valores que mudaram, por coluna e, dentro dela, por elemento de array.</summary>
    /// <param name="saysWhere">As mudanças são de várias linhas, e cada valor diz em quais.</param>
    private List<OutlineNode> Fields(IReadOnlyList<Edit> edits, bool saysWhere = false)
    {
        var nodes = new List<OutlineNode>();
        var defaults = edits.Where(e => e.Change.Value is DefaultNode).ToList();
        if (!saysWhere && defaults.Count >= ManyDefaults)
        {
            nodes.Add(new OutlineNode { Value = Tr($"{defaults.Count} columns go back to the default value"), Children = [.. defaults.Select(e => new OutlineNode { Value = e.Change.Path.Field.ToString() })] });
            edits = [.. edits.Except(defaults)];
        }
        var columns = edits.GroupBy(e => (Table: e.Change.Path.Scope, Column: ColumnOf(e.Change))).ToList();
        var repeated = columns.CountBy(c => Label(c.Key.Table, c.Key.Column)).Where(l => l.Value > 1).Select(l => l.Key).ToHashSet();
        foreach (var column in columns)
        {
            var label = Label(column.Key.Table, column.Key.Column);
            if (repeated.Contains(label)) label += $" [{column.Key.Column}]";
            var subjects = column.GroupBy(e => SubjectOf(e.Change), StringComparer.OrdinalIgnoreCase).ToList();
            nodes.Add(OutlineNode.Nest(label, [.. subjects.SelectMany(s => s.Key is null ? Values([.. s], saysWhere) : [OutlineNode.Nest(s.Key, Values([.. s], saysWhere))])]));
        }
        return nodes;
    }

    /// <summary>As trocas de um campo, da mais comum para a menos.</summary>
    private List<OutlineNode> Values(IReadOnlyList<Edit> edits, bool saysWhere)
    {
        var transitions = edits.GroupBy(e => Transition(e.Change)).OrderByDescending(g => g.Count()).ToList();
        return [.. transitions.Select(t =>
        {
            var places = t.Select(e => e.Place).Distinct().ToList();
            if (!saysWhere) return t.Key;
            if (places.Count > 1) return t.Key with { Value = t.Key.Value ?? (transitions.Count == 1 ? null : t.Key.Mark == ChangeKind.Added ? Tr("now has") : Tr("no longer has")), Note = Where(t.First().Change, places.Count), Children = [.. places.Select(p => p.ToNode())] };
            return transitions.Count == 1 ? t.Key with { Note = Tr($"in {places[0].Name}") } : t.Key with { Key = places[0].Name, Note = places[0].Note };
        })];
    }

    private static string Where(Change change, int count) => change.Path.Row is null ? Plural(count, "{0} file", "{0} files") : Plural(count, "{0} row", "{0} rows");

    private static string? SubjectOf(Change change) =>
        change.Path.Field.Segments.LastOrDefault(s => s.Kind is SegmentKind.Element or SegmentKind.Item)?.Key;

    /// <summary>A mudança sem dizer de quem é. Duas iguais dão nós iguais.</summary>
    private OutlineNode Transition(Change change)
    {
        // Quem contém este nó já diz qual é o elemento; repetir a chave dele só alonga a linha.
        var last = change.Path.Field.Segments.LastOrDefault();
        return change.Kind switch
        {
            ChangeKind.Added => new OutlineNode
            {
                Mark = ChangeKind.Added,
                Value = change.Value switch
                {
                    StructNode added => WithoutKey(added, last is { Kind: SegmentKind.Element } ? last.Name : null),
                    _ when last is { Kind: SegmentKind.Item } => null,
                    _ => Text(change.Value),
                },
            },
            ChangeKind.Removed => new OutlineNode { Mark = ChangeKind.Removed },
            _ => new OutlineNode { Before = Text(change.Vanilla), Value = Text(change.Value) },
        };
    }

    private string? WithoutKey(StructNode node, string? key) =>
        string.Join(", ", node.Members.Where(m => !string.Equals(m.Name, key, StringComparison.OrdinalIgnoreCase)).Select(m => $"{m.Name} {Text(m.Value)}")) is { Length: > 0 } text ? text : null;

    /// <summary>A mesma troca de texto em muitos lugares, contada uma vez só.</summary>
    private OutlineNode? SameTextEdit(List<Edit> edits)
    {
        if (edits.Select(e => Transition(e.Change)).Distinct().Count() <= MaxValues) return null;
        if (edits.Select(e => TextEdit.Of(e.Change)).Distinct().ToList() is not [{ } edit]) return null;
        var labels = edits.Select(e => Label(e.Change.Path.Scope, ColumnOf(e.Change))).Distinct().ToList();
        var columns = edits.Select(e => ColumnOf(e.Change)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var places = edits.Select(e => e.Place).Distinct().ToList();
        return new OutlineNode
        {
            Key = string.Join(", ", labels.Take(MaxValues)),
            Value = edit.Describe(edits.Count),
            Children =
            [
                Transition(edits[0].Change) with { Key = Tr("example") },
                OutlineNode.Nest(Plural(columns.Count, "column", "{0} columns"), [.. columns.Select(c => new OutlineNode { Value = c })]),
                OutlineNode.Nest(places.Count == 1 ? Tr("in") : Where(edits[0].Change, places.Count), [.. places.Select(p => p.ToNode())]),
            ],
        };
    }

    private static List<OutlineNode> Files(IReadOnlyList<Change> changes) =>
        [.. changes.GroupBy(c => c.Kind).Select(g => OutlineNode.Nest(
            g.Key == ChangeKind.Added ? Tr("files that the game doesn't have") : Tr("replaces"),
            [.. g.Select(c => new OutlineNode { Value = GamePath.ShortName(c.Path.Asset) })]))];

    private List<OutlineNode> Suspects(IReadOnlyList<Change> changes)
    {
        var nodes = new List<OutlineNode>();
        foreach (var reason in changes.GroupBy(c => c.Suspicion!.Reason).OrderBy(g => g.Key))
        {
            var where = reason.Select(c => EditOf(c).Place).Distinct().ToList();
            var shows = reason.All(c => c.Suspicion!.IsMissingShow);
            nodes.Add(OutlineNode.Nest(
                reason.Key switch
                {
                    SuspicionReason.MissingRow => Plural(where.Count, "row that the current game has and the mod doesn't", "{0} rows that the current game has and the mod doesn't"),
                    SuspicionReason.OldVersion => Plural(reason.Count(), "{0} value would go back to what the game had before, in", "{0} values would go back to what the game had before, in"),
                    SuspicionReason.MissingAsset when shows => Plural(reason.Count(), "{0} change points to shows that don't exist, in", "{0} changes point to shows that don't exist, in"),
                    SuspicionReason.MissingAsset => Plural(reason.Count(), "{0} change points to files that don't exist, in", "{0} changes point to files that don't exist, in"),
                    _ => Plural(where.Count, "{0} row strays from what the mod changes in the rest of the table", "{0} rows stray from what the mod changes in the rest of the table"),
                },
                [.. where.Select(p => p.ToNode())]));
            // Cada citação quebrada aponta para um arquivo diferente; o resto tem um motivo só.
            nodes.Add(reason.Key == SuspicionReason.MissingAsset
                ? OutlineNode.Nest(shows ? Tr("missing shows") : Tr("missing files"), [.. reason.Select(c => AssetReferenceFinder.Display(c.Suspicion!.Target ?? "")).Distinct(StringComparer.OrdinalIgnoreCase).Select(t => new OutlineNode { Value = t })])
                : new OutlineNode { Key = Tr("reason"), Value = reason.First().Suspicion!.Detail });
        }
        return nodes;
    }

    /// <summary>O que uma linha nova faz.</summary>
    private List<OutlineNode> Describe(string table, StructNode row)
    {
        if (!table.Equals("EffectTable", StringComparison.OrdinalIgnoreCase))
        {
            return [.. row.Members
                .Where(m => !StructNode.IsUninteresting(m.Value) && !knowledge.References.In(table, ValuePath.Of(PathSegment.Field(m.Name)), m.Value).Any(r => !r.IsCheck))
                .Select(m => OutlineNode.Of(Label(table, m.Name), m.Value))];
        }
        var parts = new List<OutlineNode>();
        for (var i = 1; i <= 5; i++)
        {
            if (Text(row, $"Action{i}") is not { } action) continue;
            var column = $"ActionValue{i}";
            var argument = Text(row, column) is { } value ? Named(table, column, value) : null;
            parts.Add(knowledge.Catalog.Value(action) switch
            {
                null => (argument ?? new OutlineNode()) with { Key = action },
                var text when text.EndsWith(" {0}", StringComparison.Ordinal) => (argument ?? new OutlineNode()) with { Key = text[..^4] },
                var text => new OutlineNode { Value = text.Replace("{0}", argument?.Value, StringComparison.Ordinal).TrimEnd() },
            });
        }
        if (Text(row, "StatType") is { } stat)
        {
            var multiple = row["CalculationMultipleValue"]?.ToDisplay(20) is { } times and not ("1" or "0") ? " × " + times : "";
            parts.Add(new OutlineNode { Key = Known(stat), Value = row["CalculationValue"]?.ToDisplay(20) + multiple });
        }
        for (var i = 1; i <= 10; i++)
        {
            if (Text(row, $"ActorState{i}") is { } state) parts.Add(new OutlineNode { Value = Known(state) });
        }
        if (Text(row, "ActiveShowPath") is { } show) parts.Add(new OutlineNode { Key = Tr("plays"), Value = show });
        if (Text(row, "ConditionActive_ActorStat1") is { } condition)
        {
            parts.Add(new OutlineNode { Key = Tr("only with"), Value = $"{Known(condition)} {Known(Text(row, "ConditionActive_ActorStatCheck1") ?? "")} {row["ConditionActive_ActorStatCheckValue1"]?.ToDisplay(20)}" });
        }
        if (parts.Count > 0 && row["LifeTime"] is { } life && !StructNode.IsUninteresting(life))
        {
            parts.Add(new OutlineNode { Key = Tr("lasts"), Value = life.ToDisplay(20) is var seconds && seconds.StartsWith('-') ? Tr("until it's ended") : seconds + " s" });
        }
        return parts;
    }

    private static string? Text(StructNode row, string column) =>
        row[column] is { } value && !StructNode.IsUninteresting(value) ? (value as ScalarNode)?.Text ?? value.ToDisplay(60) : null;

    private static bool IsBlank(ValueNode? value) =>
        value is null || StructNode.IsUninteresting(value) || (value is ScalarNode { Text: var text } && string.IsNullOrWhiteSpace(text));

    /// <summary>Um valor de enum sem o nome do enum, ou como o jogo ou o catálogo o chamam.</summary>
    private string Known(string value) =>
        knowledge.Catalog.Value(value) ?? names?.OfValue(value) ?? (value.EndsWith("_None", StringComparison.Ordinal) ? Tr("none") : value[(value.IndexOf('_') + 1)..]);

    private string Text(ValueNode? value) => value switch
    {
        null => Tr("nothing"),
        // O texto de uma ação espera o argumento dela, que está em outra coluna.
        ScalarNode { Type: ScalarType.Enum, Text: { Length: > 0 } text } => Known(text) is var known && known.Contains("{0}", StringComparison.Ordinal) ? text[(text.IndexOf('_') + 1)..] : known,
        _ => OutlineNode.TextOf(value),
    };

    private string Label(string table, string column) => knowledge.Catalog.Column(table, column) ?? column;

    private OutlineNode Name(RowId row) => new() { Value = row.Row, Note = names?.OfRow(row.Table, row.Row) };

    private OutlineNode Name(RowReference reference) =>
        new() { Value = reference.Name, Note = reference.Tables.Select(t => names?.OfRow(t, reference.Name)).FirstOrDefault(n => n is not null) };

    private OutlineNode Named(string table, string column, string value) =>
        knowledge.References.In(table, ValuePath.Of(PathSegment.Field(column)), new ScalarNode(ScalarType.Str, value)).Select(Name).FirstOrDefault() ?? new OutlineNode { Value = value };
}

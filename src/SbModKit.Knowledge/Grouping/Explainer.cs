using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Core.Values;

namespace SbModKit.Knowledge.Grouping;

/// <summary>Descreve em frases o que um grupo de mudanças faz, seguindo quem aciona quem (§6).</summary>
internal sealed class Explainer(KnowledgeBase knowledge, IEnumerable<RowCallers> callers, GameNames? names)
{
    private const int MaxNames = 6;
    private const int MaxValues = 3;

    /// <summary>De várias linhas parecidas, quantas são explicadas uma a uma; das demais, só o nome.</summary>
    private const int MaxAlike = 2;

    /// <summary>A partir daqui, colunas que voltam ao padrão viram uma frase só.</summary>
    private const int ManyDefaults = 5;

    private readonly ILookup<RowId, RowCallers> _callers = callers.ToLookup(c => new RowId(c.Table, c.Row));

    public IReadOnlyList<ExplanationLine> Explain(IReadOnlyList<Change> changes)
    {
        if (changes.All(c => c.Path.Export is null)) return Files(changes);
        var rows = changes
            .GroupBy(c => new RowId(c.Path.Scope, c.Path.Container ?? ""))
            .Select(g => new Row(g.Key, [.. g], Links(g.Key.Table, g)))
            .ToList();
        if (changes.All(c => c.Suspicion is not null)) return Suspects(rows);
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

    private List<ExplanationLine> Chain(List<Row> rows, Dictionary<RowId, Row> inside)
    {
        // Uma linha que o próprio jogo aciona é o começo de uma história, mesmo que outra do grupo também a acione.
        var starts = rows.Where(r => Trigger(r.Id) is not null).Select(r => r.Id).ToHashSet();
        var called = rows.SelectMany(r => Next(r, inside)).ToHashSet();
        var roots = rows
            .Where(r => starts.Contains(r.Id) || !called.Contains(r.Id))
            .OrderByDescending(r => starts.Contains(r.Id))
            .ThenByDescending(r => Reachable(r, inside, starts, []).Count)
            .Concat(rows);

        var lines = new List<ExplanationLine>();
        var seen = new HashSet<RowId>(starts);
        var alike = new Dictionary<string, List<RowId>>();
        foreach (var root in roots)
        {
            var trigger = Trigger(root.Id);
            if (trigger is null ? !seen.Add(root.Id) : !starts.Remove(root.Id)) continue;
            var lead = trigger is null ? "" : Label(trigger.SourceTable, trigger.Column) + " ";
            if (!alike.TryGetValue(lead + Shape(root), out var same)) alike[lead + Shape(root)] = same = [];
            same.Add(root.Id);
            if (same.Count > MaxAlike)
            {
                Reachable(root, inside, starts, seen);
                continue;
            }
            var origin = trigger is null ? "" : $" [no jogo: {trigger.SourceTable}/{trigger.Examples[0]}{(trigger.Count > 1 ? $" e mais {trigger.Count - 1}" : "")}]";
            Append(lines, 0, lead, origin, root, inside, seen);
        }
        foreach (var rest in alike.Values.Where(a => a.Count > MaxAlike).Select(a => a.Skip(MaxAlike).ToList()))
        {
            lines.Add(new ExplanationLine(0, $"e mais {Count(rest.Count, "linha parecida", "linhas parecidas")}: {List([.. rest.Select(Name)])}"));
        }
        return lines;
    }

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

    private void Append(List<ExplanationLine> lines, int depth, string lead, string origin, Row row, Dictionary<RowId, Row> inside, HashSet<RowId> seen)
    {
        var what = row.IsNew ? Describe(row.Id.Table, row.Content!) : Edits(row);
        lines.Add(new ExplanationLine(depth, $"{lead}{Name(row.Id)}{(row.IsNew ? " (nova)" : "")}{origin}{(what.Length > 0 ? ": " + what : "")}"));

        // Quem é acionado direto daqui é explicado aqui, e não dentro de um irmão que também o aciona.
        var claimed = Next(row, inside).Where(seen.Add).ToHashSet();
        foreach (var column in row.Links.Where(l => !l.Reference.IsCheck && !(row.IsNew && IsActionArgument(l))).GroupBy(l => (l.Reference.Column, l.Removed)))
        {
            var label = (column.Key.Removed ? "não mais: " : "") + Label(row.Id.Table, column.Key.Column);
            var plain = new List<string>();
            var followed = new List<Row>();
            foreach (var link in column.DistinctBy(l => l.Reference.Name, StringComparer.OrdinalIgnoreCase))
            {
                if (!link.Removed && Target(link, inside) is { } target && claimed.Remove(target)) followed.Add(inside[target]);
                else plain.Add(Name(link.Reference));
            }
            foreach (var alike in followed.GroupBy(Shape))
            {
                var rest = alike.Count() > MaxAlike + 1 ? alike.Skip(MaxAlike).ToList() : [];
                foreach (var next in alike.Take(alike.Count() - rest.Count)) Append(lines, depth + 1, label + " ", "", next, inside, seen);
                if (rest.Count == 0) continue;
                foreach (var next in rest.SelectMany(r => Next(r, inside))) Reachable(inside[next], inside, [], seen);
                lines.Add(new ExplanationLine(depth + 1, $"{label} mais {rest.Count} linhas parecidas: {List([.. rest.Select(r => Name(r.Id))])}"));
            }
            if (plain.Count > 0) lines.Add(new ExplanationLine(depth + 1, $"{label} {List(plain)}"));
        }
    }

    /// <summary>O argumento já aparece na descrição da ação.</summary>
    private static bool IsActionArgument(Link link) => link.Reference.Column.StartsWith("ActionValue", StringComparison.OrdinalIgnoreCase);

    /// <summary>O que mudou numa linha do jogo, fora as citações, que aparecem como ligações.</summary>
    private string Edits(Row row)
    {
        var edits = row.Changes
            .Where(c => !IsBlank(c.Vanilla) || !IsBlank(c.Value))
            .Where(c => !new[] { c.Vanilla, c.Value }.SelectMany(v => knowledge.References.In(row.Id.Table, c.Path.Field, v)).Any(r => !r.IsCheck))
            .Select(c => $"{Label(row.Id.Table, c.Path.Field.FieldNames)}: {Short(c.Vanilla)} → {Short(c.Value)}")
            .ToList();
        return string.Join("; ", edits.Take(MaxValues)) + (edits.Count > MaxValues ? $"; e mais {edits.Count - MaxValues}" : "");
    }

    private List<ExplanationLine> Summary(List<Row> rows)
    {
        var lines = new List<ExplanationLine>();
        foreach (var added in rows.Where(r => r.IsNew))
        {
            var what = Describe(added.Id.Table, added.Content!);
            lines.Add(new ExplanationLine(0, $"{Name(added.Id)} (nova){(what.Length > 0 ? ": " + what : "")}"));
        }

        var edited = rows.Where(r => !r.IsNew).ToList();
        var edits = new List<(RowId Row, Change Change)>();
        foreach (var row in edited)
        {
            var defaults = row.Changes.Count(c => c.Value is DefaultNode);
            if (defaults >= ManyDefaults) lines.Add(new ExplanationLine(0, $"{Name(row.Id)} perde o conteúdo de {defaults} colunas, que voltam ao valor padrão"));
            edits.AddRange(row.Changes.Where(c => defaults < ManyDefaults || c.Value is not DefaultNode).Select(c => (row.Id, c)));
        }

        var named = new HashSet<RowId>();
        if (SameTextEdit(edits) is { } sameEdit) lines.AddRange(sameEdit);
        else lines.AddRange(Columns(edits, edited.Count, named));

        var unnamed = edited.Where(r => !named.Contains(r.Id)).ToList();
        if (unnamed.Count > 0) lines.Add(new ExplanationLine(0, Where(edited)));
        return lines;
    }

    private string Where(List<Row> rows)
    {
        // Um golpe tem várias chaves do mesmo tipo, numeradas; o que interessa a quem lê é o golpe.
        if (rows[0].Changes[0].Path.Row is null) rows = [.. rows.DistinctBy(r => r.Changes[0].Path.Asset, StringComparer.OrdinalIgnoreCase)];
        return rows[0].Changes[0].Path.Row is null
            ? (rows.Count == 1 ? "No arquivo " : "Nos arquivos ") + List([.. rows.Select(r => GamePath.ShortName(r.Changes[0].Path.Asset))])
            : (rows.Count == 1 ? "Na linha " : "Nas linhas ") + List([.. rows.Select(r => Name(r.Id))]);
    }

    /// <summary>A mesma troca de texto em muitos lugares, contada uma vez só.</summary>
    private List<ExplanationLine>? SameTextEdit(List<(RowId Row, Change Change)> edits)
    {
        if (edits.Select(e => Transition(e.Change)).Distinct().Count() <= MaxValues) return null;
        if (edits.Select(e => TextEdit.Of(e.Change)).Distinct().ToList() is not [{ } edit]) return null;
        var columns = edits.Select(e => e.Change.Path.Field.FieldNames).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var labels = edits.Select(e => Label(e.Row.Table, e.Change.Path.Field.FieldNames)).Distinct().ToList();
        return
        [
            new ExplanationLine(0, $"{string.Join(", ", labels.Take(MaxValues))}: {edit.Describe(Count(edits.Count, "texto", "textos"))}, como em {Transition(edits[0].Change)}"),
            new ExplanationLine(0, (columns.Count == 1 ? "Na coluna " : "Nas colunas ") + List(columns)),
        ];
    }

    /// <summary>Uma linha por coluna e elemento de array, com os valores mais comuns.</summary>
    /// <param name="rowCount">Quantas linhas da tabela o grupo mexe.</param>
    /// <param name="named">Recebe as linhas que já foram citadas pelo nome.</param>
    private List<ExplanationLine> Columns(List<(RowId Row, Change Change)> edits, int rowCount, HashSet<RowId> named)
    {
        var isTable = edits.TrueForAll(e => e.Change.Path.Row is not null);
        var columns = edits.GroupBy(e => (e.Row.Table, Column: e.Change.Path.Field.FieldNames, Subject: SubjectOf(e.Change)?.ToLowerInvariant())).ToList();
        var repeated = columns.Select(c => (c.Key.Table, c.Key.Column)).Distinct().CountBy(c => Label(c.Table, c.Column)).Where(l => l.Value > 1).Select(l => l.Key).ToHashSet();
        var lines = new List<ExplanationLine>();
        foreach (var column in columns)
        {
            var label = Label(column.Key.Table, column.Key.Column);
            if (repeated.Contains(label)) label += $" [{column.Key.Column}]";
            if (SubjectOf(column.First().Change) is { } subject) label += $" ({subject})";
            var transitions = column.GroupBy(e => Transition(e.Change)).OrderByDescending(g => g.Count()).ToList();
            var texts = transitions.Take(MaxValues).Select(t => t.Key + Where([.. t.Select(e => e.Row).Distinct()])).ToList();
            if (transitions.Count > MaxValues) texts.Add($"e mais {Count(transitions.Count - MaxValues, "valor", "valores")}");
            lines.Add(new ExplanationLine(0, $"{label}: {string.Join("; ", texts)}"));
        }
        return lines;

        // Só vale dizer onde se o valor não é o mesmo em todas as linhas do grupo.
        string Where(List<RowId> rows)
        {
            if (rows.Count == rowCount) return "";
            if (rows.Count > 1) return $" em {rows.Count} {(isTable ? "linhas" : "lugares")}";
            named.Add(rows[0]);
            return $" em {Name(rows[0])}";
        }
    }

    private static string? SubjectOf(Change change) =>
        change.Path.Field.Segments.LastOrDefault(s => s.Kind is SegmentKind.Element or SegmentKind.Item)?.Key;

    private static string Transition(Change change)
    {
        // O sujeito já diz quem é o elemento; repetir a chave dele só alonga a frase.
        var key = change.Path.Field.Segments.LastOrDefault() is { Kind: SegmentKind.Element } element ? element.Name : null;
        return change.Kind switch
        {
            ChangeKind.Added when change.Value is StructNode added => WithoutKey(added, key) is { Length: > 0 } rest ? "passa a ter, com " + rest : "passa a ter",
            ChangeKind.Added => "passa a ter",
            ChangeKind.Removed => "deixa de ter",
            _ => $"{Short(change.Vanilla)} → {Short(change.Value)}",
        };
    }

    private static string WithoutKey(StructNode node, string? key) =>
        string.Join(", ", node.Members.Where(m => !string.Equals(m.Name, key, StringComparison.OrdinalIgnoreCase)).Select(m => $"{m.Name} {Short(m.Value)}"));

    private static List<ExplanationLine> Files(IReadOnlyList<Change> changes) =>
    [
        .. changes.GroupBy(c => c.Kind).Select(g => new ExplanationLine(
            0,
            (g.Key == ChangeKind.Added ? "Arquivos que o jogo não tem: " : "Substitui ") + List([.. g.Select(c => GamePath.ShortName(c.Path.Asset))]))),
    ];

    private List<ExplanationLine> Suspects(List<Row> rows)
    {
        var lines = new List<ExplanationLine>();
        foreach (var reason in rows.SelectMany(r => r.Changes.Select(c => (Row: r.Id, Change: c))).GroupBy(c => c.Change.Suspicion!.Reason).OrderBy(g => g.Key))
        {
            var where = reason.Select(c => c.Row).Distinct().ToList();
            var names = List([.. where.Select(Name)]);
            var shows = reason.All(c => c.Change.Suspicion!.IsMissingShow);
            lines.Add(new ExplanationLine(0, reason.Key switch
            {
                SuspicionReason.MissingRow => $"O jogo atual tem {(where.Count == 1 ? "esta linha" : "estas linhas")} e o mod não: {names}",
                SuspicionReason.OldVersion => $"{Count(reason.Count(), "valor voltaria", "valores voltariam")} ao que o jogo tinha antes, em {names}",
                SuspicionReason.MissingAsset => $"{Count(reason.Count(), "mudança aponta", "mudanças apontam")} para {(shows ? "shows" : "arquivos")} que não existem no jogo nem no mod, em {names}",
                _ => $"{Count(where.Count, "linha foge", "linhas fogem")} do que o mod muda no resto da tabela: {names}",
            }));
            // Cada citação quebrada aponta para um arquivo diferente; o resto tem um motivo só.
            lines.Add(new ExplanationLine(0, reason.Key == SuspicionReason.MissingAsset
                ? $"{(shows ? "Shows" : "Arquivos")} que faltam: {List([.. reason.Select(c => AssetReferenceFinder.Display(c.Change.Suspicion!.Target ?? "")).Distinct(StringComparer.OrdinalIgnoreCase)])}"
                : reason.First().Change.Suspicion!.Detail));
        }
        lines.Add(new ExplanationLine(0, "Desligar o grupo devolve o conteúdo do jogo."));
        return lines;
    }

    /// <summary>O que uma linha nova faz.</summary>
    private string Describe(string table, StructNode row)
    {
        if (!table.Equals("EffectTable", StringComparison.OrdinalIgnoreCase)) return row.ToDisplay(100);
        var parts = new List<string>();
        for (var i = 1; i <= 5; i++)
        {
            if (Text(row, $"Action{i}") is not { } action) continue;
            var argument = Text(row, $"ActionValue{i}") is { } value ? WithName("EffectTable", $"ActionValue{i}", value) : "";
            parts.Add(knowledge.Catalog.Value(action) is { } text ? text.Replace("{0}", argument, StringComparison.Ordinal).TrimEnd() : $"{action} {argument}".TrimEnd());
        }
        if (Text(row, "StatType") is { } stat)
        {
            parts.Add($"{Value(stat)}: {row["CalculationValue"]?.ToDisplay(20)}{(row["CalculationMultipleValue"]?.ToDisplay(20) is { } multiple and not ("1" or "0") ? " × " + multiple : "")}");
        }
        for (var i = 1; i <= 10; i++)
        {
            if (Text(row, $"ActorState{i}") is { } state) parts.Add(Value(state));
        }
        if (Text(row, "ActiveShowPath") is { } show) parts.Add("toca " + show);
        if (Text(row, "ConditionActive_ActorStat1") is { } condition)
        {
            parts.Add($"só com {Value(condition)} {Value(Text(row, "ConditionActive_ActorStatCheck1") ?? "")} {row["ConditionActive_ActorStatCheckValue1"]?.ToDisplay(20)}");
        }
        if (parts.Count == 0) return "";
        if (row["LifeTime"] is { } life && !StructNode.IsUninteresting(life))
        {
            parts.Add(life.ToDisplay(20) is var seconds && seconds.StartsWith('-') ? "até ser encerrado" : $"por {seconds} s");
        }
        return string.Join("; ", parts);
    }

    private static string? Text(StructNode row, string column) =>
        row[column] is { } value && !StructNode.IsUninteresting(value) ? (value as ScalarNode)?.Text ?? value.ToDisplay(60) : null;

    private static bool IsBlank(ValueNode? value) =>
        value is null || StructNode.IsUninteresting(value) || (value is ScalarNode { Text: var text } && string.IsNullOrWhiteSpace(text));

    private string Value(string value) =>
        knowledge.Catalog.Value(value) ?? names?.OfValue(value) ?? value[(value.IndexOf('_') + 1)..];

    private string Label(string table, string column) => knowledge.Catalog.Column(table, column) ?? column;

    private string Name(RowId row) => names?.OfRow(row.Table, row.Row) is { } name ? $"{row.Row} ({name})" : row.Row;

    private string Name(RowReference reference) =>
        reference.Tables.Select(t => names?.OfRow(t, reference.Name)).FirstOrDefault(n => n is not null) is { } name ? $"{reference.Name} ({name})" : reference.Name;

    private string WithName(string table, string column, string value) =>
        knowledge.References.In(table, ValuePath.Of(PathSegment.Field(column)), new ScalarNode(ScalarType.Str, value)).Select(Name).FirstOrDefault() ?? value;

    private static string Short(ValueNode? value) => value?.ToDisplay(60) ?? "nada";

    private static string List(IReadOnlyList<string> texts) =>
        string.Join(", ", texts.Take(MaxNames)) + (texts.Count > MaxNames ? $" e mais {texts.Count - MaxNames}" : "");

    private static string Count(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";
}

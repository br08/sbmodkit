using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Core.Values;

namespace SbModKit.Diff;

/// <summary>Compara a versão de um asset que veio num mod com a do vanilla atual.</summary>
public sealed class AssetDiffer(ArrayRules rules)
{
    /// <summary>Aumentar sempre que o resultado do diff mudar, para invalidar o que está em cache.</summary>
    public const int EngineVersion = 7;

    /// <summary>Identifica motor e regras; diffs com versões diferentes não são comparáveis.</summary>
    public string Version => $"{EngineVersion}-{rules.Version}";

    public AssetDiff Compare(string gamePath, AssetTree vanilla, AssetTree mod)
    {
        if ((vanilla.OpaqueReason ?? mod.OpaqueReason) is { } reason)
        {
            return Whole(gamePath, mod.ClassName, AssetDiffKind.Replaced, Message.Of($"Compared as a single file: {reason}."));
        }
        if (vanilla.Objects is { } ours && mod.Objects is { } theirs) return CompareObjects(gamePath, mod.ClassName, ours, theirs);
        if (vanilla.Table is null || mod.Table is null) return Whole(gamePath, mod.ClassName, AssetDiffKind.Replaced, Message.Of($"The game has {vanilla.ClassName} here, and the mod has {mod.ClassName}."));
        if (!vanilla.Table.RowStruct.Equals(mod.Table.RowStruct, StringComparison.OrdinalIgnoreCase))
        {
            return Whole(gamePath, mod.ClassName, AssetDiffKind.Replaced, Message.Of($"The mod's table uses another row struct ({mod.Table.RowStruct}), so it can't be compared column by column."));
        }
        return CompareTables(gamePath, vanilla.Table, mod.Table, mod.Warnings);
    }

    /// <summary>Asset tratado como um valor só: binário, ou que o vanilla não tem.</summary>
    public static AssetDiff Whole(string gamePath, string className, AssetDiffKind kind, Message? warning = null) => new()
    {
        GamePath = gamePath,
        ClassName = className,
        Kind = kind,
        Changes = [new Change { Path = new EntryPath(gamePath), Kind = kind == AssetDiffKind.New ? ChangeKind.Added : ChangeKind.Modified }],
        Warnings = warning is null ? [] : [warning],
    };

    /// <summary>Compara duas versões de uma entrada só: uma linha ou um valor dentro dela.</summary>
    public TreeDiffer CompareValues(EntryPath path, ValueNode vanilla, ValueNode mod)
    {
        var differ = new TreeDiffer(rules, path.Scope);
        differ.Compare(path, vanilla, mod);
        return differ;
    }

    /// <summary>
    /// Compara objeto a objeto. Só vale a pena, e só é seguro refazer depois, se os dois lados têm os mesmos
    /// objetos e o mod não passa a usar nenhum que o original desconhece; senão, conta como arquivo inteiro.
    /// </summary>
    private AssetDiff CompareObjects(string gamePath, string className, ObjectTree vanilla, ObjectTree mod)
    {
        var theirs = mod.Nodes.ToDictionary(n => n.Path, StringComparer.OrdinalIgnoreCase);
        var removed = vanilla.Nodes.Where(n => !theirs.ContainsKey(n.Path)).Select(n => n.Path).ToList();
        var added = theirs.Keys.Except(vanilla.Nodes.Select(n => n.Path), StringComparer.OrdinalIgnoreCase).ToList();
        switch (added.Count, removed.Count)
        {
            case ( > 0, > 0): return Replaced(Message.Of($"the mod adds {Cited(added)} and removes {Cited(removed)}"));
            case ( > 0, _): return Replaced(Message.Of($"the mod adds {Cited(added)}"));
            case (_, > 0): return Replaced(Message.Of($"the mod removes {Cited(removed)}"));
        }

        var changes = new List<Change>();
        var warnings = new List<Message>();
        foreach (var ours in vanilla.Nodes)
        {
            var other = theirs[ours.Path];
            if (ours.ClassName != other.ClassName || ours.Rest != other.Rest) return Replaced(Message.Of($"{ours.Path} has data inside that can't be compared"));
            var differ = CompareValues(new EntryPath(gamePath, ours.Path), ours.Properties, other.Properties);
            changes.AddRange(differ.Changes);
            warnings.AddRange(differ.Warnings);
        }
        var foreign = changes.SelectMany(c => ObjectsIn(c.Value)).Where(o => !vanilla.References.Contains(o)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return foreign.Count > 0
            ? Replaced(Message.Of($"the mod starts using {Cited(foreign)}"))
            : new AssetDiff { GamePath = gamePath, ClassName = className, Kind = AssetDiffKind.Values, Changes = changes, Warnings = warnings };

        AssetDiff Replaced(Message reason) => Whole(gamePath, className, AssetDiffKind.Replaced, Message.Of($"It can only be used whole: {reason}."));
    }

    private static Message Cited(List<string> names)
    {
        var first = string.Join(", ", names.Take(3));
        return names.Count > 3 ? Message.Of($"{first} and {names.Count - 3} more") : Message.Raw(first);
    }

    /// <summary>Objetos a que um valor se refere.</summary>
    private static IEnumerable<string> ObjectsIn(ValueNode? value) => value switch
    {
        ScalarNode { Type: ScalarType.Object, Text.Length: > 0 } s => [s.Text],
        StructNode s => s.Members.SelectMany(m => ObjectsIn(m.Value)),
        ListNode l => l.Items.SelectMany(ObjectsIn),
        MapNode m => m.Entries.SelectMany(e => ObjectsIn(e.Key).Concat(ObjectsIn(e.Value))),
        _ => [],
    };

    private AssetDiff CompareTables(string gamePath, TableTree vanilla, TableTree mod, IReadOnlyList<Message> modWarnings)
    {
        var changes = new List<Change>();
        var warnings = new List<Message>(modWarnings);
        var rows = mod.RowNames.Select(PathSegment.Entry).ToList();
        for (var i = 0; i < mod.RowNames.Count; i++)
        {
            var row = mod.RowNames[i];
            var theirs = mod[row]!;
            if (vanilla[row] is not { } ours)
            {
                changes.Add(new Change { Path = new EntryPath(gamePath, EntryPath.TableExport, row), Kind = ChangeKind.Added, Value = theirs, Placement = new Placement(rows, i) });
                continue;
            }
            var differ = CompareValues(new EntryPath(gamePath, EntryPath.TableExport, row), ours, theirs);
            changes.AddRange(differ.Changes);
            warnings.AddRange(differ.Warnings);
        }
        foreach (var row in vanilla.RowNames.Where(r => !mod.Contains(r)))
        {
            changes.Add(new Change
            {
                Path = new EntryPath(gamePath, EntryPath.TableExport, row),
                Kind = ChangeKind.Removed,
                Vanilla = vanilla[row],
                Suspicion = new Suspicion(SuspicionReason.MissingRow, Message.Of("The row exists in the current game and is missing from the mod. That almost always means that the mod started from an older table.")),
            });
        }
        WarnAboutTable(vanilla, mod, warnings);
        return new AssetDiff { GamePath = gamePath, ClassName = "DataTable", Kind = AssetDiffKind.Values, Changes = changes, Warnings = warnings };
    }

    /// <summary>
    /// Diferenças que não pertencem a nenhuma linha. Não têm endereço, então não dá para escolhê-las
    /// uma a uma; nenhum mod conhecido as usa de propósito.
    /// </summary>
    private static void WarnAboutTable(TableTree vanilla, TableTree mod, List<Message> warnings)
    {
        if (!vanilla.Properties.SameValue(mod.Properties))
        {
            warnings.Add(Message.Of("The mod also changes properties of the table itself, outside the rows. Edited or merged packages keep the game's."));
        }
        var before = vanilla.RowNames.Where(mod.Contains);
        var after = mod.RowNames.Where(vanilla.Contains);
        if (!before.SequenceEqual(after, StringComparer.OrdinalIgnoreCase))
        {
            warnings.Add(Message.Of("The mod also changes the order of the game's rows. Edited or merged packages keep the game's order."));
        }
    }
}

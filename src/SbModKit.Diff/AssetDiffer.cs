using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Core.Values;

namespace SbModKit.Diff;

/// <summary>Compara a versão de um asset que veio num mod com a do vanilla atual.</summary>
public sealed class AssetDiffer(ArrayRules rules)
{
    /// <summary>Aumentar sempre que o resultado do diff mudar, para invalidar o que está em cache.</summary>
    public const int EngineVersion = 5;

    /// <summary>Identifica motor e regras; diffs com versões diferentes não são comparáveis.</summary>
    public string Version => $"{EngineVersion}-{rules.Version}";

    public AssetDiff Compare(string gamePath, AssetTree vanilla, AssetTree mod)
    {
        if ((vanilla.OpaqueReason ?? mod.OpaqueReason) is { } reason)
        {
            return Whole(gamePath, mod.ClassName, AssetDiffKind.Replaced, $"Comparado como um arquivo só: {reason}.");
        }
        if (vanilla.Objects is { } ours && mod.Objects is { } theirs) return CompareObjects(gamePath, mod.ClassName, ours, theirs);
        if (vanilla.Table is null || mod.Table is null) return Whole(gamePath, mod.ClassName, AssetDiffKind.Replaced, $"O jogo tem aqui um {vanilla.ClassName}, e o mod, um {mod.ClassName}.");
        if (!vanilla.Table.RowStruct.Equals(mod.Table.RowStruct, StringComparison.OrdinalIgnoreCase))
        {
            return Whole(gamePath, mod.ClassName, AssetDiffKind.Replaced, $"A tabela do mod usa outra struct de linha ({mod.Table.RowStruct}); não dá para comparar coluna a coluna.");
        }
        return CompareTables(gamePath, vanilla.Table, mod.Table, mod.Warnings);
    }

    /// <summary>Asset tratado como um valor só: binário, ou que o vanilla não tem.</summary>
    public static AssetDiff Whole(string gamePath, string className, AssetDiffKind kind, string? warning = null) => new()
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
        if (added.Count + removed.Count > 0)
        {
            return Replaced($"o mod {string.Join(" e ", new[] { Cited("acrescenta", added), Cited("tira", removed) }.Where(t => t.Length > 0))}");
        }

        var changes = new List<Change>();
        var warnings = new List<string>();
        foreach (var ours in vanilla.Nodes)
        {
            var other = theirs[ours.Path];
            if (ours.ClassName != other.ClassName || ours.Rest != other.Rest) return Replaced($"{ours.Path} tem dados que não sei comparar por dentro");
            var differ = CompareValues(new EntryPath(gamePath, ours.Path), ours.Properties, other.Properties);
            changes.AddRange(differ.Changes);
            warnings.AddRange(differ.Warnings);
        }
        var foreign = changes.SelectMany(c => ObjectsIn(c.Value)).Where(o => !vanilla.References.Contains(o)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return foreign.Count > 0
            ? Replaced($"o mod {Cited("passa a usar", foreign)}")
            : new AssetDiff { GamePath = gamePath, ClassName = className, Kind = AssetDiffKind.Values, Changes = changes, Warnings = warnings };

        AssetDiff Replaced(string reason) => Whole(gamePath, className, AssetDiffKind.Replaced, $"Só pode ser usado inteiro: {reason}.");
    }

    private static string Cited(string verb, List<string> names) =>
        names.Count == 0 ? "" : $"{verb} {string.Join(", ", names.Take(3))}{(names.Count > 3 ? $" e mais {names.Count - 3}" : "")}";

    /// <summary>Objetos a que um valor se refere.</summary>
    private static IEnumerable<string> ObjectsIn(ValueNode? value) => value switch
    {
        ScalarNode { Type: ScalarType.Object, Text.Length: > 0 } s => [s.Text],
        StructNode s => s.Members.SelectMany(m => ObjectsIn(m.Value)),
        ListNode l => l.Items.SelectMany(ObjectsIn),
        MapNode m => m.Entries.SelectMany(e => ObjectsIn(e.Key).Concat(ObjectsIn(e.Value))),
        _ => [],
    };

    private AssetDiff CompareTables(string gamePath, TableTree vanilla, TableTree mod, IReadOnlyList<string> modWarnings)
    {
        var changes = new List<Change>();
        var warnings = new List<string>(modWarnings);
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
                Suspicion = new Suspicion(SuspicionReason.MissingRow, "A linha existe no jogo atual e falta no mod. Quase sempre isso quer dizer que o mod partiu de uma tabela mais antiga."),
            });
        }
        WarnAboutTable(vanilla, mod, warnings);
        return new AssetDiff { GamePath = gamePath, ClassName = "DataTable", Kind = AssetDiffKind.Values, Changes = changes, Warnings = warnings };
    }

    /// <summary>
    /// Diferenças que não pertencem a nenhuma linha. Não têm endereço, então não dá para escolhê-las
    /// uma a uma; nenhum mod conhecido as usa de propósito.
    /// </summary>
    private static void WarnAboutTable(TableTree vanilla, TableTree mod, List<string> warnings)
    {
        if (!vanilla.Properties.SameValue(mod.Properties))
        {
            warnings.Add("O mod também muda propriedades da tabela em si, fora das linhas. Pacotes editados ou mesclados ficam com as do jogo.");
        }
        var before = vanilla.RowNames.Where(mod.Contains);
        var after = mod.RowNames.Where(vanilla.Contains);
        if (!before.SequenceEqual(after, StringComparer.OrdinalIgnoreCase))
        {
            warnings.Add("O mod também troca a ordem das linhas do jogo. Pacotes editados ou mesclados ficam com a ordem do jogo.");
        }
    }
}

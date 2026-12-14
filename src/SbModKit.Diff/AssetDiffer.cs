using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Core.Values;

namespace SbModKit.Diff;

/// <summary>Compara a versão de um asset que veio num mod com a do vanilla atual.</summary>
public sealed class AssetDiffer(ArrayRules rules)
{
    /// <summary>Aumentar sempre que o resultado do diff mudar, para invalidar o que está em cache.</summary>
    public const int EngineVersion = 1;

    /// <summary>Identifica motor e regras; diffs com versões diferentes não são comparáveis.</summary>
    public string Version => $"{EngineVersion}-{rules.Version}";

    public AssetDiff Compare(string gamePath, AssetTree vanilla, AssetTree mod)
    {
        if ((vanilla.OpaqueReason ?? mod.OpaqueReason) is { } reason)
        {
            return Whole(gamePath, mod.ClassName, AssetDiffKind.Replaced, $"Comparado como um arquivo só: {reason}.");
        }
        if (!vanilla.Table!.RowStruct.Equals(mod.Table!.RowStruct, StringComparison.OrdinalIgnoreCase))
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

    private AssetDiff CompareTables(string gamePath, TableTree vanilla, TableTree mod, IReadOnlyList<string> modWarnings)
    {
        var changes = new List<Change>();
        var warnings = new List<string>(modWarnings);
        var scope = GamePath.ShortName(gamePath);
        foreach (var row in mod.RowNames)
        {
            var theirs = mod[row]!;
            if (vanilla[row] is not { } ours)
            {
                changes.Add(new Change { Path = new EntryPath(gamePath, EntryPath.TableExport, row), Kind = ChangeKind.Added, Value = theirs });
                continue;
            }
            if (ours.SameValue(theirs)) continue;
            var differ = new TreeDiffer(rules, scope);
            differ.Compare(new EntryPath(gamePath, EntryPath.TableExport, row), ours, theirs);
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
        return new AssetDiff { GamePath = gamePath, ClassName = "DataTable", Kind = AssetDiffKind.Values, Changes = changes, Warnings = warnings };
    }
}

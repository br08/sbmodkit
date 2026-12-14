using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Core.Values;

namespace SbModKit.Diff;

/// <summary>Compara a versão de um asset que veio num mod com a do vanilla atual.</summary>
public sealed class AssetDiffer(ArrayRules rules)
{
    /// <summary>Aumentar sempre que o resultado do diff mudar, para invalidar o que está em cache.</summary>
    public const int EngineVersion = 4;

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

    /// <summary>Compara duas versões de uma entrada só: uma linha ou um valor dentro dela.</summary>
    public TreeDiffer CompareValues(EntryPath path, ValueNode vanilla, ValueNode mod)
    {
        var differ = new TreeDiffer(rules, GamePath.ShortName(path.Asset));
        differ.Compare(path, vanilla, mod);
        return differ;
    }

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

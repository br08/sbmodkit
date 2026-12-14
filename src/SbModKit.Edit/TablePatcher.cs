using SbModKit.Core.Domain;
using SbModKit.Core.Values;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Structs;

namespace SbModKit.Edit;

/// <summary>Aplica mudanças às linhas de uma DataTable carregada.</summary>
public static class TablePatcher
{
    /// <param name="table">Asset com a tabela do jogo; é modificado.</param>
    /// <param name="changes">Mudanças desta tabela, vindas de um diff recém-calculado.</param>
    public static void Apply(UAsset table, IEnumerable<Change> changes)
    {
        var rows = ((DataTableExport)table.Exports[0]).Table;
        var patcher = new PropertyPatcher(table);
        var tree = PathTree<Change>.Build(changes, c => ValuePath.Of([PathSegment.Entry(c.Path.Row!), .. c.Path.Field.Segments]));
        rows.Data = KeyedSequence.Apply(
            rows.Data,
            IdentifyRows(rows.Data),
            tree,
            (row, inner) =>
            {
                patcher.PatchMembers(row.Value, inner);
                return row;
            },
            change => (StructPropertyData)patcher.Create(change));
    }

    /// <summary>De linhas com o mesmo nome, o jogo usa a última; é só ela que uma mudança alcança.</summary>
    private static IReadOnlyList<PathSegment?> IdentifyRows(IReadOnlyList<StructPropertyData> rows)
    {
        var ids = new PathSegment?[rows.Count];
        var seen = new HashSet<PathSegment>();
        for (var i = rows.Count - 1; i >= 0; i--)
        {
            var id = PathSegment.Entry(rows[i].Name.ToString());
            if (seen.Add(id)) ids[i] = id;
        }
        return ids;
    }
}

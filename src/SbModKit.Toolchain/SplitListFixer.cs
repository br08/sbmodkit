using SbModKit.Core.Json;
using SbModKit.Core.Values;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;

namespace SbModKit.Toolchain;

/// <summary>Uma célula de tabela consertada, com o que havia nela.</summary>
/// <param name="Text">O texto com as partes numa lista só.</param>
/// <param name="Original">A célula como está no mod.</param>
/// <param name="OriginalRow">A linha inteira como está no mod, se o jogo não a tem; nula se tem.</param>
public sealed record FixedList(string Row, string Column, string Text, ScalarNode Original, ValueNode? OriginalRow);

/// <summary>
/// Conserta as células em que o autor do mod fechou a lista antes da hora (<see cref="JsonText.JoinLists"/>). O jogo
/// descarta uma célula assim inteira, e com ela o que o autor quis fazer.
/// </summary>
public static class SplitListFixer
{
    /// <summary>
    /// Só mexe na tabela que está na memória; o arquivo do mod não é tocado. É feito antes de ler a árvore de valores,
    /// porque a edição e o merge copiam linhas e células de onde o UAssetAPI as leu.
    /// </summary>
    /// <param name="mod">A tabela do mod; é modificada.</param>
    /// <param name="vanilla">A mesma tabela no jogo. Uma célula que ele traz com o mesmo texto não é defeito do mod, e fica.</param>
    public static IReadOnlyList<FixedList> Fix(LoadedAsset mod, LoadedAsset vanilla)
    {
        var found = new List<FixedList>();
        Dictionary<string, StructPropertyData>? game = null;
        foreach (var (name, row) in RowsOf(mod))
        {
            ValueNode? original = null;
            foreach (var cell in row.Value.OfType<StrPropertyData>())
            {
                if (JsonText.JoinLists(cell.Value?.Value)?.Render() is not { } text) continue;
                game ??= RowsOf(vanilla);
                var column = AssetTreeReader.MemberName(cell);
                if (game.TryGetValue(name, out var ours))
                {
                    if (CellOf(ours, column)?.Value?.Value == cell.Value!.Value) continue;
                }
                else
                {
                    // Copiada antes do primeiro conserto, com todas as células como estão no mod.
                    original ??= AssetTreeReader.ReadProperty((StructPropertyData)row.Clone());
                }
                found.Add(new FixedList(name, column, text, (ScalarNode)AssetTreeReader.ReadProperty((StrPropertyData)cell.Clone()), original));
                cell.Value = new FString(text);
            }
        }
        return found;
    }

    /// <summary>As linhas pelo nome. De linhas repetidas, o jogo usa a última.</summary>
    private static Dictionary<string, StructPropertyData> RowsOf(LoadedAsset asset)
    {
        var rows = new Dictionary<string, StructPropertyData>(StringComparer.OrdinalIgnoreCase);
        if (asset.Asset.Exports is not [DataTableExport table]) return rows;
        foreach (var row in table.Table.Data) rows[row.Name.ToString()] = row;
        return rows;
    }

    private static StrPropertyData? CellOf(StructPropertyData row, string column) =>
        row.Value.OfType<StrPropertyData>().FirstOrDefault(c => AssetTreeReader.MemberName(c).Equals(column, StringComparison.OrdinalIgnoreCase));
}

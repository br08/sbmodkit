using SbModKit.Core;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;

namespace SbModKit.Toolchain.Probes;

/// <summary>
/// A tabela das dicas da tela de carregamento, que as sondas usam para responder perguntas no jogo. Trocar
/// todas as dicas por uma só mostra, na primeira tela de carregamento, qual versão da tabela o jogo leu, sem
/// mudar nada da jogabilidade.
/// </summary>
internal static class LoadingTips
{
    public const string Table = "/Game/Local/Data/LoadingScreenGameTipTable";

    private const string Column = "Description";

    /// <summary>Grava em <paramref name="root"/> a tabela do jogo com todas as dicas trocadas por <paramref name="tipKey"/>.</summary>
    /// <param name="source">A tabela do jogo, em formato legacy.</param>
    /// <returns>Quantas linhas a tabela tem.</returns>
    public static int WriteWithSingleTip(AssetLoader loader, string source, string tipKey, string root)
    {
        var asset = loader.Load(source).Asset;
        var rows = Rows(asset);
        foreach (var row in rows) Cell(row).Value = new FString(tipKey);
        loader.Save(asset, Path.Combine(root, GamePath.ToFilePath(Table)));
        return rows.Count;
    }

    /// <summary>Quantas linhas a tabela gravada em <paramref name="uasset"/> tem, e em quantas a dica é <paramref name="tipKey"/>.</summary>
    public static (int Rows, int WithTip) Count(AssetLoader loader, string uasset, string tipKey)
    {
        var rows = Rows(loader.Load(uasset).Asset);
        return (rows.Count, rows.Count(r => Cell(r).Value?.Value == tipKey));
    }

    private static List<StructPropertyData> Rows(UAsset asset) => asset.Exports.OfType<DataTableExport>().Single().Table.Data;

    private static StrPropertyData Cell(StructPropertyData row) => (StrPropertyData)row.Value.Single(p => p.Name.ToString() == Column);
}

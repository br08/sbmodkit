using SbModKit.Core;
using SbModKit.Core.Values;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;

namespace SbModKit.Toolchain.Probes;

/// <summary>
/// Um mod que só serve para ver, na tela Mods, o quadro "Isso também desfaz". Nenhum dos mods instalados tem um
/// caso assim, porque o agrupamento já junta as mudanças que se citam.
/// <para>
/// O mod tira a última linha da cadeia de tutoriais de teste do jogo e faz a penúltima parar de citá-la. Toda
/// linha que um mod tira vai para um grupo à parte, de tabela velha. Desligar o grupo da penúltima devolve a
/// citação, e a linha tirada tem de voltar junto. São tutoriais de teste dos desenvolvedores, mas mesmo assim o
/// mod não é para instalar.
/// </para>
/// </summary>
public sealed class DependencyProbe(VanillaPaks vanilla, AssetLoader loader, ZenPackager packager, string workDirectory)
{
    public const string Folder = "SBModKit_Dependencia";

    public const string PackageName = "SBModKit_Dependencia_P";

    public const string Table = "/Game/Local/Data/UITutorialTable";

    public const string Column = "NextTutorialAlias";

    /// <summary>A última linha da cadeia, que o mod tira.</summary>
    public const string RemovedRow = "Test_Final";

    /// <summary>A penúltima, que citava a última e passa a terminar a cadeia.</summary>
    public const string ChangedRow = "Test_Middle";

    /// <summary>Gera o trio na subpasta <see cref="Folder"/> de <paramref name="outputDirectory"/>.</summary>
    /// <param name="check">Confere o pacote, pelo <c>.utoc</c>, antes que ele vá para a pasta de saída.</param>
    public async Task<IReadOnlyList<string>> BuildAsync(string outputDirectory, Func<string, CancellationToken, Task>? check = null, CancellationToken cancellation = default)
    {
        var source = await vanilla.GetAsync(Table, cancellation)
            ?? throw new ToolchainException($"O vanilla não tem {Table}.");
        using var package = new TempDirectory(workDirectory, "sonda");
        var (rows, end) = Write(source, package.Path);

        using var staged = await packager.StageAsync(package.Path, PackageName, cancellation: cancellation);
        Check(staged.Reread.Assets.Single().UassetPath, rows, end);
        if (check is not null) await check(staged.Utoc, cancellation);
        return staged.Publish(Path.Combine(outputDirectory, Folder));
    }

    /// <summary>Grava em <paramref name="root"/> a tabela do jogo sem a última linha da cadeia.</summary>
    /// <returns>Quantas linhas a tabela gravada tem, e o valor que termina a cadeia.</returns>
    private (int Rows, string End) Write(string source, string root)
    {
        var asset = loader.Load(source).Asset;
        var rows = Rows(asset);
        var removed = Row(rows, RemovedRow);
        var changed = Row(rows, ChangedRow);
        if (!Text(Cell(changed)).Equals(RemovedRow, StringComparison.OrdinalIgnoreCase))
        {
            throw new ToolchainException($"No jogo atual, {ChangedRow} não cita {RemovedRow} em {Column}. O mod de teste precisa ser revisto.");
        }
        var end = Cell(removed);
        if (rows.Any(r => Is(r, Text(end))))
        {
            throw new ToolchainException($"No jogo atual, {RemovedRow} não é mais a última linha da cadeia. O mod de teste precisa ser revisto.");
        }

        // A penúltima passa a terminar a cadeia como a última terminava. O valor vem da mesma tabela, então o
        // NameMap já tem o nome dele, e nenhum nome novo entra.
        changed.Value[changed.Value.IndexOf(Cell(changed))] = (PropertyData)end.Clone();
        rows.Remove(removed);
        loader.Save(asset, Path.Combine(root, GamePath.ToFilePath(Table)));
        return (rows.Count, Text(end));
    }

    private void Check(string uasset, int expectedRows, string end)
    {
        var rows = Rows(loader.Load(uasset).Asset);
        var changed = rows.SingleOrDefault(r => Is(r, ChangedRow));
        if (rows.Count != expectedRows || rows.Any(r => Is(r, RemovedRow)) || changed is null || Text(Cell(changed)) != end)
        {
            throw new ToolchainException($"{PackageName} não saiu como planejado; o pacote foi descartado.");
        }
    }

    private static List<StructPropertyData> Rows(UAsset asset) => asset.Exports.OfType<DataTableExport>().Single().Table.Data;

    private static StructPropertyData Row(List<StructPropertyData> rows, string name) =>
        rows.SingleOrDefault(r => Is(r, name)) ?? throw new ToolchainException($"No jogo atual, {Table} não tem a linha {name}. O mod de teste precisa ser revisto.");

    private static bool Is(StructPropertyData row, string name) => row.Name.ToString().Equals(name, StringComparison.OrdinalIgnoreCase);

    private static PropertyData Cell(StructPropertyData row) => row.Value.Single(p => p.Name.ToString() == Column);

    private static string Text(PropertyData cell) => AssetTreeReader.ReadProperty(cell) is ScalarNode scalar
        ? scalar.Text
        : throw new ToolchainException($"{Column} deixou de ser um valor simples em {Table}. O mod de teste precisa ser revisto.");
}

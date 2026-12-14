using SbModKit.Core;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.UnrealTypes;

namespace SbModKit.Toolchain.Probes;

/// <summary>Um dos paks do teste de prioridade.</summary>
/// <param name="Rule">A regra de carga que faria este pak vencer os outros.</param>
/// <param name="Keyword">Palavra que identifica a dica na tela de carregamento.</param>
public sealed record PriorityCandidate(string Folder, string PackageName, string TipKey, string Keyword, string Portuguese, string English, string Rule);

/// <summary>
/// Mede no jogo qual pak vence quando vários trazem o mesmo asset (F0).
/// <para>
/// Quatro paks trocam todas as dicas da tela de carregamento por uma única dica, diferente em cada
/// um. Pasta e nome foram combinados para que cada regra possível dê um vencedor diferente, então
/// uma única abertura do jogo responde à pergunta. Nenhum valor de jogabilidade muda.
/// </para>
/// </summary>
public sealed class PriorityProbe(VanillaPaks vanilla, AssetLoader loader, ZenPackager packager, string workDirectory)
{
    public const string Table = "/Game/Local/Data/LoadingScreenGameTipTable";

    private const string Column = "Description";

    public static IReadOnlyList<PriorityCandidate> Candidates { get; } =
    [
        new("SBModKit_A", "SBModKit_M1_P", "UI_Tip_009", "PEIXE",
            "Cada peixe tem um local e uma isca preferidos.",
            "Each fish has a preferred location and bait.",
            "vence a primeira pasta em ordem alfabética"),
        new("SBModKit_Z", "SBModKit_M2_P", "UI_Tip_020", "TELEFONE",
            "Use o Telefone para viajar rapidamente para outros locais.",
            "Use the Phone to fast travel to other locations.",
            "vence a última pasta em ordem alfabética"),
        new("SBModKit_K1", "SBModKit_A_P", "UI_Tip_021", "RABO DE CAVALO",
            "Você pode ajustar o comprimento do rabo de cavalo da EVE nas configurações de Jogabilidade.",
            "You can adjust EVE's ponytail length in the Gameplay settings.",
            "vence o primeiro nome de arquivo em ordem alfabética"),
        new("SBModKit_K2", "SBModKit_Z_P", "UI_Tip_010", "MAPA",
            "Abra o Mapa para ver os pedidos disponíveis nas proximidades.",
            "Open your Map to see available Requests nearby.",
            "vence o último nome de arquivo em ordem alfabética"),
    ];

    /// <summary>Gera os quatro paks em subpastas de <paramref name="outputDirectory"/>.</summary>
    public async Task<IReadOnlyList<string>> BuildAsync(string outputDirectory, CancellationToken cancellation = default)
    {
        var source = await vanilla.GetAsync(Table, cancellation)
            ?? throw new ToolchainException($"O vanilla não tem {Table}.");
        var published = new List<string>();
        foreach (var candidate in Candidates)
        {
            using var package = new TempDirectory(workDirectory, "sonda");
            var asset = loader.Load(source).Asset;
            var rows = asset.Exports.OfType<DataTableExport>().Single().Table.Data;
            foreach (var row in rows)
            {
                var cell = (StrPropertyData)row.Value.Single(p => p.Name.ToString() == Column);
                cell.Value = new FString(candidate.TipKey);
            }
            loader.Save(asset, package.Combine(GamePath.ToFilePath(Table)));

            using var staged = await packager.StageAsync(package.Path, candidate.PackageName, cancellation);
            Check(staged, rows.Count, candidate);
            published.AddRange(staged.Publish(Path.Combine(outputDirectory, candidate.Folder)));
        }
        return published;
    }

    private void Check(StagedPackage staged, int expectedRows, PriorityCandidate candidate)
    {
        var reread = loader.Load(staged.Reread.Assets.Single().UassetPath).Asset;
        var rows = reread.Exports.OfType<DataTableExport>().Single().Table.Data;
        var right = rows.Count(r => r.Value.OfType<StrPropertyData>().Single(p => p.Name.ToString() == Column).Value?.Value == candidate.TipKey);
        if (rows.Count != expectedRows || right != expectedRows)
        {
            throw new ToolchainException($"{candidate.PackageName} saiu com {right} de {expectedRows} dicas trocadas; o pacote foi descartado.");
        }
    }
}

using SbModKit.Core;

namespace SbModKit.Toolchain.Probes;

/// <summary>Uma das duas cópias da tabela de dicas no pak do teste.</summary>
/// <param name="Place">Onde a cópia fica no trio.</param>
/// <param name="Keyword">Palavra que identifica a dica na tela de carregamento.</param>
/// <param name="Meaning">O que quer dizer a dica desta cópia aparecer no jogo.</param>
public sealed record CopyCandidate(string Place, string TipKey, string Keyword, string Portuguese, string English, string Meaning);

/// <summary>
/// Mede no jogo qual cópia vale quando o mesmo asset está no container (<c>.ucas</c>) e, em formato legacy,
/// no <c>.pak</c> do mesmo trio, como nos mods do Smooth Combat. O SBModKit lê só a do container.
/// <para>
/// Cada cópia troca todas as dicas da tela de carregamento por uma dica diferente, então uma abertura do
/// jogo responde à pergunta. As dicas não são as do teste de prioridade, e nenhum valor de jogabilidade muda.
/// </para>
/// </summary>
public sealed class CopyProbe(VanillaPaks vanilla, AssetLoader loader, ZenPackager packager, Repak repak, string workDirectory)
{
    public const string Folder = "SBModKit_Copias";

    public const string PackageName = "SBModKit_Copias_P";

    public static CopyCandidate Container { get; } = new(
        ".ucas", "UI_Tip_011", "MODO DE FOTOGRAFIA",
        "Encontre suas melhores fotos e edite-as como você quiser no Modo de Fotografia.",
        "Find your best shots and edit them all you want in Photo Mode.",
        "o jogo lê a cópia do .ucas, como o SBModKit supõe");

    public static CopyCandidate Legacy { get; } = new(
        ".pak", "UI_Tip_004", "CLYDE",
        "Se você perdeu itens no Elevador Orbital, fale com o Clyde.",
        "If you missed items in the Orbit Elevator, talk to Clyde.",
        "o jogo lê a cópia legacy do .pak, e não a do .ucas");

    /// <summary>Gera o trio na subpasta <see cref="Folder"/> de <paramref name="outputDirectory"/>.</summary>
    public async Task<IReadOnlyList<string>> BuildAsync(string outputDirectory, CancellationToken cancellation = default)
    {
        var source = await vanilla.GetAsync(LoadingTips.Table, cancellation)
            ?? throw new ToolchainException($"O vanilla não tem {LoadingTips.Table}.");
        using var work = new TempDirectory(workDirectory, "sonda");
        var container = work.Combine("container");
        var legacy = work.Combine("legacy");
        var rows = LoadingTips.WriteWithSingleTip(loader, source, Container.TipKey, container);
        LoadingTips.WriteWithSingleTip(loader, source, Legacy.TipKey, legacy);

        using var staged = await packager.StageAsync(container, PackageName, cancellation: cancellation);
        Check(staged.Reread.Assets.Single().UassetPath, rows, Container);

        // O retoc deixa o .pak vazio. A cópia legacy entra nele, como o UnrealPak a deixaria.
        await repak.PackAsync(legacy, staged.Pak, cancellation: cancellation);
        string[] files = [GamePath.ToFilePath(LoadingTips.Table), GamePath.ToFilePath(LoadingTips.Table, ".uexp")];
        var listed = await repak.ListAsync(staged.Pak, cancellation);
        if (files.Except(listed, StringComparer.OrdinalIgnoreCase).FirstOrDefault() is { } missing)
        {
            throw new ToolchainException($"{missing} não entrou no .pak de {PackageName}; o pacote foi descartado.");
        }
        var reread = work.Combine("pak-relido");
        await repak.UnpackAsync(staged.Pak, reread, cancellation: cancellation);
        Check(Path.Combine(reread, files[0]), rows, Legacy);

        return staged.Publish(Path.Combine(outputDirectory, Folder));
    }

    private void Check(string uasset, int expectedRows, CopyCandidate candidate)
    {
        var (rows, right) = LoadingTips.Count(loader, uasset, candidate.TipKey);
        if (rows != expectedRows || right != expectedRows)
        {
            throw new ToolchainException($"A cópia do {candidate.Place} saiu com {right} de {expectedRows} dicas trocadas; o pacote foi descartado.");
        }
    }
}

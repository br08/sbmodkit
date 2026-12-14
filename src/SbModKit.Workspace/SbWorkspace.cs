using SbModKit.Core;
using SbModKit.Scanner;
using SbModKit.Toolchain;
using SbModKit.Toolchain.Probes;

namespace SbModKit.Workspace;

/// <summary>
/// Ponto de entrada da CLI e da interface: junta jogo, ferramentas e cache e oferece as operações
/// de alto nível. Não escreve na pasta do jogo.
/// </summary>
public sealed class SbWorkspace
{
    private SbWorkspace(GameLayout game, ToolSet tools, string cacheDirectory, string outputDirectory)
    {
        Game = game;
        Tools = tools;
        CacheDirectory = cacheDirectory;
        OutputDirectory = outputDirectory;
        Retoc = new Retoc(tools);
        Repak = new Repak(tools);
        Loader = new AssetLoader(tools.Usmap);
        Vanilla = new VanillaPaks(Retoc, game.Paks, Path.Combine(cacheDirectory, "vanilla"));
        Extractor = new ModExtractor(Retoc, Vanilla, TempRoot);
        Packager = new ZenPackager(Retoc, Extractor, TempRoot);
    }

    public GameLayout Game { get; }

    public ToolSet Tools { get; }

    public string CacheDirectory { get; }

    public string OutputDirectory { get; }

    public Retoc Retoc { get; }

    public Repak Repak { get; }

    public AssetLoader Loader { get; }

    public VanillaPaks Vanilla { get; }

    public ModExtractor Extractor { get; }

    public ZenPackager Packager { get; }

    private string TempRoot => Path.Combine(CacheDirectory, "tmp");

    public static SbWorkspace Open(WorkspaceOptions options)
    {
        var resolved = options.Resolve();

        var game = GameLocator.Find(resolved.Game) ?? throw new WorkspaceException(resolved.Game is null
            ? "Não encontrei o Stellar Blade. Informe a pasta com --game ou na variável SBMODKIT_GAME."
            : $"\"{resolved.Game}\" não parece a pasta do jogo: falta SB/Content/Paks/global.utoc.");

        var toolsDirectory = resolved.Tools
            ?? ToolSet.FindDirectory(AppContext.BaseDirectory, Directory.GetCurrentDirectory())
            ?? throw new WorkspaceException("Não encontrei a pasta tools/ com versions.json. Informe com --tools ou SBMODKIT_TOOLS.");

        var cache = Path.GetFullPath(resolved.Cache ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "SbModKit"));
        var output = Path.GetFullPath(resolved.Output ?? "out");
        game.EnsureOutside(cache);
        game.EnsureOutside(output);
        Directory.CreateDirectory(cache);

        return new SbWorkspace(game, ToolSet.Load(toolsDirectory), cache, output);
    }

    /// <summary>Gera os paks do teste de prioridade (F0). Não instala nada.</summary>
    public Task<IReadOnlyList<string>> BuildPriorityProbeAsync(string outputDirectory, CancellationToken cancellation = default)
    {
        Game.EnsureOutside(outputDirectory);
        return new PriorityProbe(Vanilla, Loader, Packager, TempRoot).BuildAsync(outputDirectory, cancellation);
    }
}

using SbModKit.Cache;
using SbModKit.Core;
using SbModKit.Core.Domain;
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
    private readonly PackageIndexStore _indexStore;
    private readonly string? _downloads;
    private Inventory? _inventory;

    private SbWorkspace(GameLayout game, GameBuild build, ToolSet tools, CacheDatabase database, IFileHasher hasher, string cacheDirectory, string outputDirectory, string? downloads)
    {
        Game = game;
        Build = build;
        Tools = tools;
        Database = database;
        Hasher = hasher;
        CacheDirectory = cacheDirectory;
        OutputDirectory = outputDirectory;
        _downloads = downloads;
        Retoc = new Retoc(tools);
        Repak = new Repak(tools);
        Loader = new AssetLoader(tools.Usmap);
        _indexStore = new PackageIndexStore(database, Retoc);
        // Uma pasta por build: os snapshots antigos são o que permite achar "tabela velha" (§5).
        Vanilla = new VanillaPaks(
            Retoc, game.Paks, Path.Combine(cacheDirectory, "builds", build.ShortId), token => _indexStore.GetAsync(build.Id, game.Paks, token));
        Extractor = new ModExtractor(Retoc, Vanilla, TempRoot);
        Packager = new ZenPackager(Retoc, Extractor, TempRoot);
    }

    public GameLayout Game { get; }

    public GameBuild Build { get; }

    public ToolSet Tools { get; }

    public CacheDatabase Database { get; }

    public IFileHasher Hasher { get; }

    public string CacheDirectory { get; }

    public string OutputDirectory { get; }

    public Retoc Retoc { get; }

    public Repak Repak { get; }

    public AssetLoader Loader { get; }

    public VanillaPaks Vanilla { get; }

    public ModExtractor Extractor { get; }

    public ZenPackager Packager { get; }

    private string TempRoot => Path.Combine(CacheDirectory, "tmp");

    public static async Task<SbWorkspace> OpenAsync(WorkspaceOptions options, CancellationToken cancellation = default)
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

        var tools = ToolSet.Load(toolsDirectory);
        var database = new CacheDatabase(Path.Combine(cache, "cache.db"));
        var hasher = new CachedFileHasher(database);
        var build = await BuildIdentifier.IdentifyAsync(game, hasher, cancellation);
        return new SbWorkspace(game, build, tools, database, hasher, cache, output, resolved.Downloads ?? GameLocator.FindDownloads());
    }

    /// <summary>Inventário da instalação; refeito a cada execução e guardado enquanto o workspace existir.</summary>
    public async Task<Inventory> ScanAsync(bool refresh = false, CancellationToken cancellation = default)
    {
        if (_inventory is not null && !refresh) return _inventory;
        var index = await Vanilla.GetIndexAsync(cancellation);
        return _inventory = await new GameScanner(Retoc, Repak, Hasher).ScanAsync(Game, Build, index, _downloads, cancellation);
    }

    /// <summary>Gera os paks do teste de prioridade (F0). Não instala nada.</summary>
    public Task<IReadOnlyList<string>> BuildPriorityProbeAsync(string outputDirectory, CancellationToken cancellation = default)
    {
        Game.EnsureOutside(outputDirectory);
        return new PriorityProbe(Vanilla, Loader, Packager, TempRoot).BuildAsync(outputDirectory, cancellation);
    }
}

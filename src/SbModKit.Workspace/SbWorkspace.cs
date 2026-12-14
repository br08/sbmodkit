using SbModKit.Cache;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Diff;
using SbModKit.Knowledge;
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
    /// <summary>Onde ficam todas as DataTables do jogo.</summary>
    private const string TablesFolder = "/Game/Local/Data/";

    private readonly ModIndex _modIndex;
    private readonly string? _downloads;
    private Inventory? _inventory;

    private SbWorkspace(
        GameLayout game, GameBuild build, ToolSet tools, KnowledgeBase knowledge, CacheDatabase database, IFileHasher hasher,
        string cacheDirectory, string outputDirectory, string? downloads)
    {
        Game = game;
        Build = build;
        Tools = tools;
        Knowledge = knowledge;
        Hasher = hasher;
        CacheDirectory = cacheDirectory;
        OutputDirectory = outputDirectory;
        _downloads = downloads;
        Retoc = new Retoc(tools);
        Repak = new Repak(tools);
        Loader = new AssetLoader(tools.Usmap);
        _modIndex = new ModIndex(database, build.Id);
        var packages = new PackageIndexStore(database, Retoc);
        var snapshots = new SnapshotStore(Path.Combine(cacheDirectory, "builds"));
        snapshots.Register(build);
        Vanilla = new VanillaPaks(Retoc, game.Paks, snapshots.DirectoryOf(build), token => packages.GetAsync(build.Id, game.Paks, token));
        Extractor = new ModExtractor(Retoc, Vanilla, TempRoot);
        Packager = new ZenPackager(Retoc, Extractor, TempRoot);
        Differ = new ModDiffer(
            build, Vanilla, new ModAssetStore(Extractor, Repak, Path.Combine(cacheDirectory, "mods")), Loader,
            new AssetDiffer(knowledge.Arrays), new DiffStore(database), _modIndex);
    }

    public GameLayout Game { get; }

    public GameBuild Build { get; }

    public ToolSet Tools { get; }

    public KnowledgeBase Knowledge { get; }

    public IFileHasher Hasher { get; }

    public string CacheDirectory { get; }

    public string OutputDirectory { get; }

    public Retoc Retoc { get; }

    public Repak Repak { get; }

    public AssetLoader Loader { get; }

    public VanillaPaks Vanilla { get; }

    public ModExtractor Extractor { get; }

    public ZenPackager Packager { get; }

    public ModDiffer Differ { get; }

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

        var knowledge = Task.Run(() => KnowledgeBase.Load(), cancellation);
        var tools = ToolSet.Load(toolsDirectory);
        var database = new CacheDatabase(Path.Combine(cache, "cache.db"));
        var hasher = new CachedFileHasher(database);
        var build = await BuildIdentifier.IdentifyAsync(game, hasher, cancellation);
        return new SbWorkspace(game, build, tools, await knowledge, database, hasher, cache, output, resolved.Downloads ?? GameLocator.FindDownloads());
    }

    /// <summary>Inventário da instalação; refeito a cada execução e guardado enquanto o workspace existir.</summary>
    public async Task<Inventory> ScanAsync(bool refresh = false, CancellationToken cancellation = default)
    {
        if (_inventory is not null && !refresh) return _inventory;
        var index = await Vanilla.GetIndexAsync(cancellation);
        return _inventory = await new GameScanner(Retoc, Repak, Hasher, index, _modIndex).ScanAsync(Game, Build, _downloads, cancellation);
    }

    /// <summary>O mod em pak que corresponde ao nome, ao caminho ou a um trecho sem ambiguidade.</summary>
    public async Task<ModPackage> FindModAsync(string query, CancellationToken cancellation = default)
    {
        var found = (await ScanAsync(cancellation: cancellation)).Find(query).Where(m => m.IsMergeable).ToList();
        return found.Count switch
        {
            1 => found[0],
            0 => throw new WorkspaceException($"Nenhum mod em ~mods corresponde a \"{query}\". Use sbmod scan --all para ver os nomes."),
            _ => throw new WorkspaceException($"\"{query}\" corresponde a mais de um mod:\n" + string.Join('\n', found.Select(m => "  " + m.Id))),
        };
    }

    /// <summary>
    /// Extrai todas as tabelas do jogo para o cache. O snapshot fica guardado por build; é ele que
    /// permite, depois de uma atualização, saber o que é "tabela velha" num mod.
    /// </summary>
    public async Task<VanillaSnapshot> BuildVanillaAsync(CancellationToken cancellation = default)
    {
        var index = await Vanilla.GetIndexAsync(cancellation);
        var tables = index.FindUnder(TablesFolder);
        await Vanilla.EnsureAsync(tables, cancellation);
        return new VanillaSnapshot(Build, Vanilla.StoreDirectory, index.Count, tables.Count);
    }

    /// <summary>Gera os paks do teste de prioridade (F0). Não instala nada.</summary>
    public Task<IReadOnlyList<string>> BuildPriorityProbeAsync(string outputDirectory, CancellationToken cancellation = default)
    {
        Game.EnsureOutside(outputDirectory);
        return new PriorityProbe(Vanilla, Loader, Packager, TempRoot).BuildAsync(outputDirectory, cancellation);
    }
}

/// <param name="Packages">Pacotes do jogo no índice.</param>
/// <param name="Tables">Tabelas extraídas.</param>
public sealed record VanillaSnapshot(GameBuild Build, string Directory, int Packages, int Tables);

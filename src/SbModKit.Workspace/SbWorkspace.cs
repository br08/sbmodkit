using SbModKit.Cache;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Diff;
using SbModKit.Edit;
using SbModKit.Knowledge;
using SbModKit.Knowledge.Grouping;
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
    private readonly ModIndex _modIndex;
    private readonly GameTextStore _texts;
    private readonly string? _downloads;
    private readonly Action<string> _notify;
    private readonly EditPlanner _editPlanner;
    private readonly PackageWriter _writer;
    private readonly AssetDiffer _assetDiffer;
    private Inventory? _inventory;

    private SbWorkspace(
        GameLayout game, GameBuild build, ToolSet tools, KnowledgeBase knowledge, CacheDatabase database, IFileHasher hasher,
        string cacheDirectory, string outputDirectory, string? downloads, Action<string> notify)
    {
        Game = game;
        Build = build;
        Tools = tools;
        Knowledge = knowledge;
        Hasher = hasher;
        CacheDirectory = cacheDirectory;
        OutputDirectory = outputDirectory;
        _downloads = downloads;
        _notify = notify;
        Retoc = new Retoc(tools);
        Repak = new Repak(tools);
        Loader = new AssetLoader(tools.Usmap);
        _modIndex = new ModIndex(database, build.Id);
        var packages = new PackageIndexStore(database, Retoc, notify);
        var snapshots = new SnapshotStore(Path.Combine(cacheDirectory, "builds"));
        snapshots.Register(build);
        Vanilla = new VanillaPaks(Retoc, game.Paks, snapshots.DirectoryOf(build), token => packages.GetAsync(build.Id, game.Paks, token));
        Extractor = new ModExtractor(Retoc, Vanilla, TempRoot);
        Packager = new ZenPackager(Retoc, Extractor, TempRoot);
        _assetDiffer = new AssetDiffer(knowledge.Arrays);
        var modAssets = new ModAssetStore(Extractor, Repak, Path.Combine(cacheDirectory, "mods"));
        Differ = new ModDiffer(build, Vanilla, modAssets, Loader, _assetDiffer, new DiffStore(database), _modIndex);
        _editPlanner = new EditPlanner(knowledge, Vanilla, Loader, _assetDiffer);
        _writer = new PackageWriter(new PackageBuilder(Loader, Vanilla, Packager, Retoc, Repak, _assetDiffer, TempRoot), modAssets, Loader, Retoc, hasher);
        References = new ReferenceGraph(build, Vanilla, Loader, new CallerFinder(knowledge.References), new CallerStore(database), notify);
        _texts = new GameTextStore(Repak, game.Paks, snapshots.DirectoryOf(build));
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

    public ReferenceGraph References { get; }

    private string TempRoot => Path.Combine(CacheDirectory, "tmp");

    /// <param name="notify">Recebe um aviso antes de cada etapa demorada.</param>
    public static async Task<SbWorkspace> OpenAsync(WorkspaceOptions options, Action<string>? notify = null, CancellationToken cancellation = default)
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
        return new SbWorkspace(game, build, tools, await knowledge, database, hasher, cache, output, resolved.Downloads ?? GameLocator.FindDownloads(), notify ?? (_ => { }));
    }

    /// <summary>Inventário da instalação; refeito a cada execução e guardado enquanto o workspace existir.</summary>
    public async Task<Inventory> ScanAsync(bool refresh = false, CancellationToken cancellation = default)
    {
        if (_inventory is not null && !refresh) return _inventory;
        return _inventory = await (await ScannerAsync(cancellation)).ScanAsync(Game, Build, _downloads, cancellation);
    }

    private async Task<GameScanner> ScannerAsync(CancellationToken cancellation) =>
        new(Retoc, Repak, Hasher, await Vanilla.GetIndexAsync(cancellation), _modIndex);

    /// <summary>
    /// O mod em pak que corresponde ao nome, ao ID ou a um trecho sem ambiguidade. Também aceita o
    /// caminho de um mod que não está instalado: um zip, um arquivo do trio ou a pasta dele.
    /// </summary>
    public async Task<ModPackage> FindModAsync(string query, CancellationToken cancellation = default)
    {
        var inventory = await ScanAsync(cancellation: cancellation);
        var path = Path.GetFullPath(HostPath.FromUser(query));
        if (File.Exists(path) || (Directory.Exists(path) && query.AsSpan().IndexOfAny('/', '\\') >= 0))
        {
            return inventory.Mods.FirstOrDefault(m => m.IsMergeable && m.Files.Contains(path, StringComparer.OrdinalIgnoreCase))
                ?? await new LooseMods(await ScannerAsync(cancellation), Hasher, Path.Combine(CacheDirectory, "avulsos")).OpenAsync(path, cancellation);
        }
        var found = inventory.Find(query).Where(m => m.IsMergeable).ToList();
        return found.Count switch
        {
            1 => found[0],
            0 => throw new WorkspaceException($"Nenhum mod em ~mods corresponde a \"{query}\". Use sbmod scan --all para ver os nomes, ou informe o caminho de um zip ou .utoc."),
            _ => throw new WorkspaceException($"\"{query}\" corresponde a mais de um mod:\n" + string.Join('\n', found.Select(m => "  " + m.Id))),
        };
    }

    /// <summary>O que o mod muda, em grupos explicados (§6).</summary>
    /// <param name="refresh">Recalcula mesmo que o diff já esteja no cache.</param>
    public async Task<GroupedDiff> GroupAsync(ModPackage mod, bool refresh = false, CancellationToken cancellation = default) =>
        await GroupAsync(await Differ.DiffAsync(mod, refresh, cancellation), cancellation);

    private async Task<GroupedDiff> GroupAsync(ModDiff diff, CancellationToken cancellation)
    {
        var texts = _texts.LoadAsync(cancellation);
        var rows = diff.Changes.Where(c => c.Path.Row is not null).Select(c => new RowId(GamePath.ShortName(c.Path.Asset), c.Path.Row!));
        var callers = await References.CallersOfAsync(rows, cancellation);
        return new GroupedDiff(diff, new ChangeGrouper(Knowledge).Group(diff, callers, new GameNames(Knowledge.Catalog, await texts)));
    }

    /// <summary>Resolve uma edição sem gerar nada: mostra o que fica, o que sai e o que precisa sair junto.</summary>
    /// <exception cref="EditException">O pedido não faz sentido para este mod.</exception>
    public async Task<EditPlan> PlanEditAsync(ModPackage mod, EditRequest request, CancellationToken cancellation = default)
    {
        var (diff, groups) = await GroupAsync(await Differ.ComputeAsync(mod, cancellation), cancellation);
        return await _editPlanner.PlanAsync(mod, diff, groups, request, cancellation);
    }

    /// <summary>Gera o pacote de uma edição, confere o resultado e o grava na pasta de saída. Não instala nada.</summary>
    /// <param name="name">Nome do pacote; nulo = <c>&lt;Mod&gt;_edited_P</c>.</param>
    /// <exception cref="PackageCheckException">O pacote não saiu como pedido; nada foi gravado.</exception>
    public Task<BuiltPackage> BuildEditAsync(EditPlan plan, string? name = null, CancellationToken cancellation = default)
    {
        if (plan.Accepted.Count == 0) throw new EditException("Não sobrou nenhuma mudança: sem este mod, o jogo já fica assim.");
        return WriteAsync(
            new PackagePlan
            {
                Name = name is null ? PackageName.ForEdit(plan.Mod.Name) : PackageName.Normalize(name),
                Kind = PackageKind.Edit,
                Inputs = [plan.Mod],
                Accepted = [.. plan.Accepted.Select(c => (c, (IReadOnlyList<ModPackage>)(plan.Diff.Changes.Any(m => ReferenceEquals(m, c)) ? [plan.Mod] : [])))],
                Decisions = plan.Decisions,
            },
            cancellation);
    }

    private Task<BuiltPackage> WriteAsync(PackagePlan plan, CancellationToken cancellation)
    {
        Game.EnsureOutside(OutputDirectory);
        var recipe = new BuildManifest
        {
            Package = plan.Name,
            Kind = plan.Kind,
            CreatedAt = DateTimeOffset.UtcNow,
            Game = Build,
            Rules = _assetDiffer.Version,
            Tools = Tools.Entries.ToDictionary(t => t.Key, t => t.Value.Version),
            Inputs = [],
            Decisions = [],
            Assets = [],
            Outputs = [],
        };
        return _writer.WriteAsync(plan, recipe, OutputDirectory, cancellation);
    }

    /// <summary>
    /// Extrai todas as tabelas do jogo para o cache e monta o grafo de citações. O snapshot fica guardado por build; é ele que
    /// permite, depois de uma atualização, saber o que é "tabela velha" num mod.
    /// </summary>
    public async Task<VanillaSnapshot> BuildVanillaAsync(CancellationToken cancellation = default)
    {
        var index = await Vanilla.GetIndexAsync(cancellation);
        var tables = index.FindUnder(GamePath.TablesFolder);
        _notify("Extraindo as tabelas do jogo…");
        await Vanilla.EnsureAsync(tables, cancellation);
        await References.EnsureAsync(cancellation);
        return new VanillaSnapshot(Build, Vanilla.StoreDirectory, index.Count, tables.Count);
    }

    /// <summary>Gera os paks do teste de prioridade (F0). Não instala nada.</summary>
    public Task<IReadOnlyList<string>> BuildPriorityProbeAsync(string outputDirectory, CancellationToken cancellation = default)
    {
        Game.EnsureOutside(outputDirectory);
        return new PriorityProbe(Vanilla, Loader, Packager, TempRoot).BuildAsync(outputDirectory, cancellation);
    }
}

/// <summary>As mudanças de um mod e os grupos em que elas foram reunidas.</summary>
public sealed record GroupedDiff(ModDiff Diff, IReadOnlyList<ChangeGroup> Groups);

/// <param name="Packages">Pacotes do jogo no índice.</param>
/// <param name="Tables">Tabelas extraídas.</param>
public sealed record VanillaSnapshot(GameBuild Build, string Directory, int Packages, int Tables);

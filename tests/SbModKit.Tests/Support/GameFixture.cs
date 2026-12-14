using SbModKit.Toolchain;
using SbModKit.Workspace;

[assembly: AssemblyFixture(typeof(SbModKit.Tests.Support.GameFixture))]

namespace SbModKit.Tests.Support;

/// <summary>
/// Acesso ao jogo e aos mods reais, só para leitura. Onde não houver jogo instalado, os testes de
/// integração são pulados. O caminho pode ser indicado em <c>SBMODKIT_GAME</c>.
/// </summary>
public sealed class GameFixture
{
    private static readonly string[] KnownLocations = ["/mnt/d/Games/Stellar Blade", @"D:\Games\Stellar Blade"];

    private readonly Lazy<Task<SbWorkspace>> _workspace;

    public GameFixture()
    {
        RepositoryRoot = FindRepositoryRoot();
        GameRoot = KnownLocations
            .Prepend(Environment.GetEnvironmentVariable("SBMODKIT_GAME"))
            .FirstOrDefault(p => !string.IsNullOrEmpty(p) && File.Exists(Path.Combine(p, "SB", "Content", "Paks", "global.utoc")));
        WorkDirectory = Path.Combine(RepositoryRoot, "cache", "testes");
        Directory.CreateDirectory(WorkDirectory);
        _workspace = new(() => SbWorkspace.OpenAsync(new WorkspaceOptions
        {
            Game = GameRoot,
            Tools = Path.Combine(RepositoryRoot, "tools"),
            Cache = Path.Combine(WorkDirectory, "workspace"),
            Output = Path.Combine(WorkDirectory, "saida"),
        }));

        var tools = Path.Combine(RepositoryRoot, "tools");
        if (!File.Exists(Path.Combine(tools, "retoc.exe"))) return;
        Tools = ToolSet.Load(tools);
        Retoc = new Retoc(Tools);
        Repak = new Repak(Tools);
        Loader = new AssetLoader(Tools.Usmap);
        if (GameRoot is null) return;
        Vanilla = new VanillaPaks(Retoc, PaksDirectory, Path.Combine(WorkDirectory, "vanilla"));
        Extractor = new ModExtractor(Retoc, Vanilla, Path.Combine(WorkDirectory, "tmp"));
        Packager = new ZenPackager(Retoc, Extractor, Path.Combine(WorkDirectory, "tmp"));
    }

    public string RepositoryRoot { get; }

    public string? GameRoot { get; }

    public string WorkDirectory { get; }

    public string PaksDirectory => Path.Combine(GameRoot!, "SB", "Content", "Paks");

    public string ModsDirectory => Path.Combine(PaksDirectory, "~mods");

    public ToolSet Tools { get; } = null!;

    public Retoc Retoc { get; } = null!;

    public Repak Repak { get; } = null!;

    public AssetLoader Loader { get; } = null!;

    public VanillaPaks Vanilla { get; } = null!;

    public ModExtractor Extractor { get; } = null!;

    public ZenPackager Packager { get; } = null!;

    public void RequireTools() => Assert.SkipWhen(Tools is null, "As ferramentas não estão em tools/.");

    public void RequireGame()
    {
        RequireTools();
        Assert.SkipWhen(GameRoot is null, "Stellar Blade não encontrado; defina SBMODKIT_GAME.");
    }

    /// <summary>Caminho do .utoc de um mod instalado; pula o teste se o mod não estiver lá.</summary>
    public string RequireMod(string relativeUtoc)
    {
        RequireGame();
        var path = Path.Combine(ModsDirectory, relativeUtoc.Replace('/', Path.DirectorySeparatorChar));
        Assert.SkipUnless(File.Exists(path), $"O mod {relativeUtoc} não está instalado.");
        return path;
    }

    /// <summary>Workspace do jogo real, com cache próprio dos testes; aberto uma vez por execução.</summary>
    public Task<SbWorkspace> OpenWorkspaceAsync()
    {
        RequireGame();
        return _workspace.Value;
    }

    public async Task<string> RequireVanillaAsync(string gamePath)
    {
        RequireGame();
        var path = await Vanilla.GetAsync(gamePath, TestContext.Current.CancellationToken);
        Assert.NotNull(path);
        return path;
    }

    private static string FindRepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "SbModKit.sln"))) return dir.FullName;
        }
        throw new InvalidOperationException("Não encontrei a raiz do repositório.");
    }
}

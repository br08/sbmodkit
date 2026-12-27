using System.IO.Compression;
using SbModKit.Core.Domain;
using SbModKit.Scanner;
using SbModKit.Toolchain;
using SbModKit.Workspace;

[assembly: AssemblyFixture(typeof(SbModKit.Tests.Support.GameFixture))]

namespace SbModKit.Tests.Support;

/// <summary>
/// Testes que carregam tabelas grandes do jogo. Rodam um de cada vez: várias tabelas de 500 MB ao mesmo
/// tempo esgotariam a memória.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class GameCollection
{
    public const string Name = "Jogo";
}

/// <summary>
/// Acesso ao jogo e aos mods reais, só para leitura. Onde não houver jogo instalado, os testes de
/// integração são pulados. O caminho pode ser indicado em <c>SBMODKIT_GAME</c>.
/// </summary>
public sealed class GameFixture
{
    private static readonly string[] KnownLocations = ["/mnt/d/Games/Stellar Blade", @"D:\Games\Stellar Blade"];

    private readonly Lazy<Task<SbWorkspace>> _workspace;
    private readonly Lock _downloads = new();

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
            // Os testes não dependem da internet.
            Nexus = false,
            // Nem dos nomes que o usuário deu aos mods dele.
            NamesFile = Path.Combine(WorkDirectory, "nomes.json"),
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

    /// <summary>
    /// Caminho do .utoc de um mod. Quem joga tira e põe mods da pasta; se este não estiver instalado,
    /// vale o zip baixado. Pula o teste se não houver nenhum dos dois.
    /// </summary>
    /// <param name="mod">ID do mod, sem extensão.</param>
    public string RequireMod(string mod)
    {
        RequireGame();
        if (InstalledPath(mod) is { } path) return path;
        string? downloaded;
        lock (_downloads) downloaded = FindInDownloads(NameOf(mod));
        Assert.SkipWhen(downloaded is null, $"O mod {mod} não está instalado nem entre os downloads.");
        return downloaded;
    }

    /// <summary>Pula o teste se o mod não estiver na pasta do jogo.</summary>
    /// <returns>Caminho do .utoc dele.</returns>
    public string RequireInstalled(string mod)
    {
        RequireGame();
        var path = InstalledPath(mod);
        Assert.SkipWhen(path is null, $"O mod {mod} não está instalado.");
        return path;
    }

    /// <summary>
    /// O .utoc do mod em <c>~mods</c>; nulo se ele não está lá. A pasta tem o nome com que o usuário vê o mod, e ele pode
    /// mudar: se não é a de <paramref name="mod"/>, vale o arquivo de mesmo nome em qualquer outra.
    /// </summary>
    private string? InstalledPath(string mod)
    {
        var usual = Path.Combine(ModsDirectory, mod.Replace('/', Path.DirectorySeparatorChar) + ".utoc");
        return File.Exists(usual) ? usual : Directory.EnumerateFiles(ModsDirectory, NameOf(mod), SearchOption.AllDirectories).Order(StringComparer.Ordinal).FirstOrDefault();
    }

    private static string NameOf(string mod) => mod[(mod.LastIndexOf('/') + 1)..] + ".utoc";

    public async Task<ModPackage> RequireModAsync(string mod)
    {
        var path = RequireMod(mod);
        return await (await OpenWorkspaceAsync()).FindModAsync(path, TestContext.Current.CancellationToken);
    }

    private string? FindInDownloads(string file)
    {
        foreach (var zip in Directory.EnumerateFiles(GameLocator.FindDownloads() ?? WorkDirectory, "*.zip"))
        {
            using var archive = ZipFile.OpenRead(zip);
            if (archive.Entries.FirstOrDefault(e => e.Name.Equals(file, StringComparison.OrdinalIgnoreCase)) is not { } utoc) continue;
            var folder = Path.Combine(WorkDirectory, "mods", Path.GetFileNameWithoutExtension(zip));
            Directory.CreateDirectory(folder);
            var stem = utoc.FullName[..^".utoc".Length];
            foreach (var entry in archive.Entries.Where(e => Path.ChangeExtension(e.FullName, null) == stem))
            {
                var target = Path.Combine(folder, entry.Name);
                if (!File.Exists(target)) entry.ExtractToFile(target);
            }
            return Path.Combine(folder, utoc.Name);
        }
        return null;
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

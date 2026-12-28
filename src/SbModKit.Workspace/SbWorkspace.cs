using SbModKit.Cache;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Diff;
using SbModKit.Edit;
using SbModKit.Install;
using SbModKit.Knowledge;
using SbModKit.Knowledge.Grouping;
using SbModKit.Merge;
using SbModKit.Scanner;
using SbModKit.Toolchain;
using SbModKit.Toolchain.Probes;

namespace SbModKit.Workspace;

/// <summary>
/// Ponto de entrada da CLI e da interface: junta jogo, ferramentas e cache e oferece as operações
/// de alto nível. Só <see cref="Installer"/> escreve na pasta do jogo, e só com confirmação.
/// </summary>
public sealed class SbWorkspace
{
    private readonly ModIndex _modIndex;
    private readonly ArchiveIndex _archiveIndex;
    private readonly NexusPages _pages;
    private readonly GameTextStore _texts;
    private readonly Action<string> _notify;
    private readonly EditPlanner _editPlanner;
    private readonly MergePlanner _mergePlanner;
    private readonly PackageWriter _writer;
    private readonly AssetDiffer _assetDiffer;
    private readonly ContentComparer _contents;
    private readonly DownloadInstaller _downloads;
    private readonly GivenNameStore _names;
    private Inventory? _inventory;

    private SbWorkspace(
        GameLayout game, GameBuild build, ToolSet tools, KnowledgeBase knowledge, CacheDatabase database, IFileHasher hasher,
        string cacheDirectory, string outputDirectory, string? downloads, INexusClient? nexus, GivenNameStore names, Action<string> notify)
    {
        Game = game;
        Build = build;
        Tools = tools;
        Knowledge = knowledge;
        Hasher = hasher;
        CacheDirectory = cacheDirectory;
        OutputDirectory = outputDirectory;
        DownloadsDirectory = downloads;
        _notify = notify;
        _names = names;
        Retoc = new Retoc(tools);
        Repak = new Repak(tools);
        Loader = new AssetLoader(tools.Usmap);
        _modIndex = new ModIndex(database, build.Id);
        _archiveIndex = new ArchiveIndex(database);
        _pages = new NexusPages(new NexusStore(database), nexus, notify);
        var packages = new PackageIndexStore(database, Retoc, notify);
        Snapshots = new SnapshotStore(Path.Combine(cacheDirectory, "builds"));
        if (Snapshots.Register(build) && Snapshots.Before(build) is [{ } previous, ..])
        {
            notify(Tr($"The game was updated: the version from {build.CompiledAt:yyyy-MM-dd} replaced the one from {previous.Build.CompiledAt:yyyy-MM-dd}. Use sbmod rebase to see and rebuild the packages made for the old one."));
        }
        Vanilla = new VanillaPaks(Retoc, game.Paks, Snapshots.DirectoryOf(build), token => packages.GetAsync(build.Id, game.Paks, token));
        Extractor = new ModExtractor(Retoc, Vanilla, TempRoot);
        Packager = new ZenPackager(Retoc, Extractor, TempRoot);
        _assetDiffer = new AssetDiffer(knowledge.Arrays);
        var imports = new ModImports(Retoc, new ImportStore(database), OpenAsync);
        var neighbors = new ModNeighbors(Vanilla.GetIndexAsync, imports.OfAsync, async token => (await ScanAsync(cancellation: token)).Mods, SiblingsAsync);
        var modAssets = new ModAssetStore(Extractor, Repak, Path.Combine(cacheDirectory, "mods"), neighbors.FindAsync, OpenAsync);
        _contents = new ContentComparer(modAssets.GetAsync, hasher);
        Differ = new ModDiffer(
            build, Vanilla, modAssets, Loader, _assetDiffer, new DiffStore(database), _modIndex, new StaleMarker(build, Snapshots, Vanilla, Loader, _assetDiffer, new DiffStore(database)),
            new MissingAssetMarker(knowledge.Assets, Vanilla, () => _inventory?.Mods ?? []));
        var customValues = new CustomValueApplier(Vanilla, Loader, _assetDiffer);
        _editPlanner = new EditPlanner(knowledge, Vanilla, customValues);
        _mergePlanner = new MergePlanner(knowledge, customValues, _assetDiffer);
        _writer = new PackageWriter(new PackageBuilder(Loader, Vanilla, Packager, Retoc, Repak, _assetDiffer, TempRoot), modAssets, Loader, Retoc, hasher);
        References = new ReferenceGraph(build, Vanilla, Loader, new CallerFinder(knowledge.References), new CallerStore(database), notify);
        Installer = new Installer(game, hasher, WorkspaceOptions.RecordsFolder);
        var advisor = new ToggleAdvisor(game, Vanilla.GetIndexAsync, OpenAsync, imports.OfAsync);
        var profiles = new ProfileStore(WorkspaceOptions.ProfilesFolder);
        Profiles = new ModProfiles(game, Installer, profiles, async (refresh, cancellation) => (await ScanAsync(refresh, cancellation)).Mods, advisor, (file, name) => Rename(file, name), FindElsewhere, ReadGivenNames,
            async (missing, cancellation) => await _downloads!.FindMissingAsync(missing, await ScanDownloadsAsync(cancellation: cancellation), cancellation), plan => _downloads!.DeleteExtracted(plan.Steps));
        Deleter = new ModDeleter(Installer, profiles, async cancellation => (await ScanAsync(refresh: true, cancellation)).Mods, advisor, FindCopyAsync);
        _downloads = new DownloadInstaller(
            game, Installer, hasher, advisor, Path.Combine(cacheDirectory, "instalando"),
            async (file, token) => await (await DownloadScannerAsync(token)).InspectAsync(file, token), token => ScanAsync(refresh: true, token), notify);
        _texts = new GameTextStore(Repak, game.Paks, Snapshots.DirectoryOf(build));
    }

    public GameLayout Game { get; }

    public GameBuild Build { get; }

    public ToolSet Tools { get; }

    public KnowledgeBase Knowledge { get; }

    public IFileHasher Hasher { get; }

    public string CacheDirectory { get; }

    /// <summary>Onde os pacotes gerados são gravados. Fica sempre fora da pasta do jogo.</summary>
    public string OutputDirectory { get; private set; }

    /// <summary>
    /// Passa a gravar os pacotes em outra pasta. Os que já estão na anterior ficam lá; os instalados continuam valendo,
    /// e desfazer a instalação deles continua achando os arquivos onde estavam.
    /// </summary>
    /// <exception cref="WorkspaceException">A pasta fica dentro da pasta do jogo.</exception>
    public void ChangeOutputDirectory(string folder)
    {
        var full = Path.GetFullPath(HostPath.FromUser(folder));
        if (Game.Contains(full)) throw new WorkspaceException(Tr($"\"{full}\" is inside the game folder. Choose a folder outside it for the packages."));
        OutputDirectory = full;
    }

    /// <summary>
    /// Um texto que muda quando algo é instalado, desfeito, ligado, renomeado, guardado num perfil ou gerado, neste processo
    /// ou em outro: a janela e a linha de comando usam os mesmos arquivos.
    /// </summary>
    public string Mark => string.Join('|', new[] { WorkspaceOptions.RecordsFolder, WorkspaceOptions.ProfilesFolder, OutputDirectory }
        .Where(Directory.Exists)
        .SelectMany(f => new DirectoryInfo(f).EnumerateFileSystemInfos().OrderBy(e => e.Name, StringComparer.Ordinal).Select(e => $"{e.Name}:{e.LastWriteTimeUtc.Ticks}"))
        .Append($"{_names.SavedAt.Ticks}"));

    /// <summary>A pasta dos arquivos baixados, configurada ou achada nos lugares de costume; nula se não há. O programa só a lê.</summary>
    public string? DownloadsDirectory { get; private set; }

    public void ChangeDownloadsDirectory(string folder)
    {
        DownloadsDirectory = Path.GetFullPath(HostPath.FromUser(folder));
        // A data de cada mod instalado vem do arquivo que o trouxe.
        _inventory = null;
    }

    public Retoc Retoc { get; }

    public Repak Repak { get; }

    public AssetLoader Loader { get; }

    public VanillaPaks Vanilla { get; }

    public ModExtractor Extractor { get; }

    public ZenPackager Packager { get; }

    public ModDiffer Differ { get; }

    public ReferenceGraph References { get; }

    /// <summary>Versões do jogo já vistas nesta máquina.</summary>
    public SnapshotStore Snapshots { get; }

    /// <summary>A única peça que escreve na pasta do jogo, e só com a confirmação do plano.</summary>
    public Installer Installer { get; }

    /// <summary>Os conjuntos de mods que o usuário guardou, a troca de um para outro, e ligar e desligar mods avulsos.</summary>
    public ModProfiles Profiles { get; }

    /// <summary>Apagar um mod do jogo.</summary>
    public ModDeleter Deleter { get; }

    private string TempRoot => Path.Combine(CacheDirectory, "tmp");

    /// <param name="notify">Recebe um aviso antes de cada etapa demorada.</param>
    public static async Task<SbWorkspace> OpenAsync(WorkspaceOptions options, Action<string>? notify = null, CancellationToken cancellation = default)
    {
        var resolved = options.Resolve();

        var game = GameLocator.Find(resolved.Game) ?? throw new WorkspaceException(resolved.Game is null
            ? Tr("Couldn't find Stellar Blade. Give its folder with --game or in the SBMODKIT_GAME variable.")
            : Tr($"\"{resolved.Game}\" doesn't look like the game folder: SB/Content/Paks/global.utoc is missing."));

        var toolsDirectory = resolved.Tools
            ?? ToolSet.FindDirectory(AppContext.BaseDirectory, Directory.GetCurrentDirectory())
            ?? throw new WorkspaceException(Tr("Couldn't find the tools/ folder with versions.json. Give it with --tools or SBMODKIT_TOOLS."));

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
        return new SbWorkspace(game, build, tools, await knowledge, database, hasher, cache, output, resolved.Downloads ?? GameLocator.FindDownloads(), resolved.Nexus == false ? null : new NexusClient(), new GivenNameStore(resolved.NamesFile!), notify ?? (_ => { }));
    }

    /// <summary>Inventário da instalação; refeito a cada execução e guardado enquanto o workspace existir.</summary>
    public async Task<Inventory> ScanAsync(bool refresh = false, CancellationToken cancellation = default)
    {
        if (_inventory is not null && !refresh) return _inventory;
        _inventory = await (await ScannerAsync(cancellation)).ScanAsync(Game, Build, DownloadsDirectory, cancellation);
        Names = new ModNames(_inventory.Mods.OrderByDescending(m => m.Enabled), ReadGivenNames());
        return _inventory;
    }

    /// <summary>Como chamar os mods de que só se tem o ID, pela última leitura da instalação.</summary>
    public ModNames Names { get; private set; } = ModNames.None;

    /// <summary>
    /// Dá a um mod, ou a um pacote gerado, o nome com que ele aparece no programa. Os arquivos não mudam: é pelo nome deles
    /// que o jogo decide qual mod vale, e é ele que os perfis e os manifestos guardam. A pasta de um que está em
    /// <c>~mods</c> muda junto, e isso é feito por <see cref="PlanRenameAsync"/>.
    /// </summary>
    /// <param name="file">O nome dos arquivos dele, sem extensão.</param>
    /// <param name="name">Nulo ou em branco para voltar ao da página do Nexus ou, se ela não é conhecida, ao do arquivo.</param>
    /// <returns>O nome com que ele aparece agora.</returns>
    /// <exception cref="WorkspaceException">O nome é longo demais, ou o arquivo em que os nomes ficam não pode ser lido.</exception>
    public string Rename(string file, string? name)
    {
        var names = _names.Save(file, WantedFor(file, name));
        if (_inventory is not null) _inventory = _inventory with { Mods = names.ApplyTo(_inventory.Mods) };
        Names = new ModNames((_inventory?.Mods ?? []).OrderByDescending(m => m.Enabled), names);
        return names.Of(file) ?? UsualNameOf(file);
    }

    /// <summary>O que mudar o nome de um mod faria com a pasta dele. Não toca em nada; quem executa o plano muda também o nome.</summary>
    /// <param name="file">O nome dos arquivos dele, sem extensão.</param>
    /// <param name="name">Nulo ou em branco para voltar ao da página do Nexus ou, se ela não é conhecida, ao do arquivo.</param>
    /// <returns>Nulo se nenhuma pasta muda, como a de um pacote que não está instalado: basta <see cref="Rename"/>.</returns>
    /// <exception cref="WorkspaceException">O nome é longo demais, ou o arquivo em que os nomes ficam não pode ser lido.</exception>
    public async Task<SwitchPreview?> PlanRenameAsync(string file, string? name, CancellationToken cancellation = default)
    {
        await ScanAsync(cancellation: cancellation);
        var wanted = WantedFor(file, name);
        var preview = await Profiles.PlanRenameAsync(new NameChange(file, _names.Load().Of(file), wanted), _names.With(file, wanted), cancellation);
        return preview.Plan.Steps.Count == 0 ? null : preview;
    }

    /// <summary>O nome a guardar. O que ele já teria não é guardado: se a página mudar o dela, ele acompanha.</summary>
    private string? WantedFor(string file, string? name) => GivenNameStore.Clean(name) is { } wanted && wanted != UsualNameOf(file) ? wanted : null;

    /// <summary>
    /// O nome que um pacote novo ganha: o que o usuário digitou ao gerá-lo. Nulo se ele já deu outro, que continua valendo
    /// quando o pacote é gerado de novo, ou se um mod com página no Nexus tem arquivos com este nome e passaria a
    /// aparecer com o do pacote.
    /// </summary>
    /// <param name="package">O nome dos arquivos dele.</param>
    /// <param name="title">O nome digitado; nulo se é o dos arquivos.</param>
    private string? NewNameFor(string package, string? title) => Names.GivenTo(package) is null && UsualNameOf(package) == package ? title : null;

    /// <summary>Guarda o nome de um pacote que já foi gravado. Se não der, ele aparece com o dos arquivos, e o usuário fica sabendo.</summary>
    /// <inheritdoc cref="NewNameFor"/>
    private void KeepName(string package, string? title)
    {
        if (NewNameFor(package, title) is not { } name) return;
        try
        {
            Rename(package, name);
        }
        catch (Exception e) when (e.IsForUser())
        {
            _notify(e.Message);
        }
    }

    /// <summary>O nome digitado, como ele seria guardado; nulo se é o dos arquivos, ou longo demais para aparecer nas listas.</summary>
    private static string? TitleOf(string name) => GivenNameStore.Clean(PackageName.TitleOf(name)) is { Length: <= GivenNameStore.MaxLength } title ? title : null;

    /// <summary>O nome de um mod a que o usuário não deu nenhum.</summary>
    private string UsualNameOf(string file) => _inventory?.Mods.FirstOrDefault(m => m.Name.Equals(file, StringComparison.OrdinalIgnoreCase))?.PageName ?? file;

    /// <summary>O nome do arquivo do mod instalado, ou do pacote gerado, que o usuário quer renomear.</summary>
    /// <param name="query">O nome do arquivo, o ID, o nome que ele tem no programa ou um trecho sem ambiguidade.</param>
    /// <exception cref="WorkspaceException">Nenhum corresponde, ou mais de um.</exception>
    public async Task<string> FindFileToRenameAsync(string query, CancellationToken cancellation = default)
    {
        var inventory = await ScanAsync(cancellation: cancellation);
        var found = inventory.Find(query).Select(m => m.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (found.Count == 0)
        {
            var packages = FindPackages().Select(p => p.Manifest.Package).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            found = packages.Where(p => p.Equals(query, StringComparison.OrdinalIgnoreCase) || query.Equals(Names.GivenTo(p), StringComparison.OrdinalIgnoreCase)).ToList();
        }
        return found.Count switch
        {
            1 => found[0],
            0 => throw new WorkspaceException(Tr($"No installed mod or package built here matches \"{query}\". Use sbmod scan --all to see the names.")),
            _ => throw new WorkspaceException(Tr($"\"{query}\" matches more than one mod:\n") + string.Join('\n', found.Select(f => "  " + f))),
        };
    }

    /// <summary>Um arquivo de nomes estragado não impede de usar o programa: até ele ser consertado, valem os outros nomes.</summary>
    private GivenNames ReadGivenNames()
    {
        try
        {
            return _names.Load();
        }
        catch (Exception e) when (e.IsForUser())
        {
            _notify(e.Message);
            return GivenNames.None;
        }
    }

    private async Task<GameScanner> ScannerAsync(CancellationToken cancellation) =>
        new(Retoc, Repak, Hasher, await Vanilla.GetIndexAsync(cancellation), _modIndex, _archiveIndex, _pages, ReadGivenNames());

    private async Task<DownloadScanner> DownloadScannerAsync(CancellationToken cancellation) =>
        new(Retoc, Repak, await Vanilla.GetIndexAsync(cancellation), _modIndex, _archiveIndex, TempRoot, _notify, _pages, ReadGivenNames());

    /// <summary>
    /// O que há em cada arquivo da pasta de downloads e como cada mod dele está na instalação. Não instala nada e só lê as
    /// duas pastas; os arquivos já olhados antes vêm do cache.
    /// </summary>
    /// <param name="refresh">Lê de novo a pasta do jogo.</param>
    /// <exception cref="WorkspaceException">Não há uma pasta de downloads para olhar.</exception>
    public async Task<DownloadReport> ScanDownloadsAsync(bool refresh = false, CancellationToken cancellation = default)
    {
        if (DownloadsDirectory is not { } folder) throw new WorkspaceException(Tr("The folder with the mods you download isn't set. Give it with --downloads or in the SBMODKIT_DOWNLOADS variable."));
        if (!Directory.Exists(folder)) throw new WorkspaceException(Tr($"The downloads folder {folder} doesn't exist."));
        var inventory = await ScanAsync(refresh, cancellation);
        var downloads = await (await DownloadScannerAsync(cancellation)).ScanAsync(folder, cancellation);
        // Os ocultos, como o desktop.ini do Windows, não entram.
        var ignored = new DirectoryInfo(folder).EnumerateFileSystemInfos("*", new EnumerationOptions())
            .Where(f => f is DirectoryInfo || !GameLayout.IsArchive(f.Name))
            .Select(f => f is DirectoryInfo ? f.Name + "/" : f.Name)
            .Order(StringComparer.OrdinalIgnoreCase);
        return new DownloadReport(folder, DownloadReport.Compare(downloads, inventory), [.. ignored]);
    }

    /// <summary>
    /// Separa o arquivo baixado do mod pedido, como em <c>Cabelos.zip/Azul_P</c>: um caminho, ou o nome de um arquivo da
    /// pasta de downloads. Nulo se não é nenhum dos dois.
    /// </summary>
    public (string Archive, string? Mod)? FindDownload(string query) =>
        LooseMods.SplitPath(Path.GetFullPath(HostPath.FromUser(query))) ?? (DownloadsDirectory is { } folder ? LooseMods.SplitPath(Path.GetFullPath(Path.Combine(folder, query.Replace('\\', '/')))) : null);

    /// <summary>O que há num arquivo baixado e como cada mod dele está na instalação, lida de novo.</summary>
    /// <exception cref="WorkspaceException">O arquivo não existe, ou não deu para lê-lo.</exception>
    public Task<InspectedDownload> InspectDownloadAsync(string archive, CancellationToken cancellation = default) => _downloads.InspectAsync(archive, cancellation);

    /// <summary>
    /// Planeja a instalação de mods de um arquivo baixado, como estão. Extrai os escolhidos para o cache, e não toca no jogo
    /// nem na pasta de downloads.
    /// </summary>
    /// <param name="mods">Os IDs dos mods, dentro do arquivo.</param>
    /// <param name="alsoDisable">Mods instalados que devem ser desligados.</param>
    /// <param name="method">Como eles deixam de valer.</param>
    /// <exception cref="WorkspaceException">Um dos mods não pode ser instalado.</exception>
    public Task<DownloadPreview> PlanDownloadAsync(
        string archive, IReadOnlyCollection<string> mods, IReadOnlyList<ModPackage> alsoDisable, DisableMethod method = DisableMethod.Move, CancellationToken cancellation = default) =>
        _downloads.PlanAsync(archive, mods, alsoDisable, method, cancellation);

    /// <summary>Executa a instalação de um pacote ou de um download, que o usuário viu e confirmou. Escreve na pasta do jogo.</summary>
    /// <param name="confirmation">O código do plano.</param>
    /// <returns>O caminho do registro da instalação.</returns>
    public string Install(InstallPlan plan, string confirmation) => plan.Archive is null ? Installer.Execute(plan, confirmation) : _downloads.Execute(plan, confirmation);

    /// <summary>Põe na pasta de saída um pacote que ainda não está lá e o instala. Se a instalação falha, a pasta volta ao que era.</summary>
    /// <inheritdoc cref="Install(InstallPlan, string)"/>
    public string Install(PendingPackage package, InstallPlan plan, string confirmation)
    {
        // A pasta de saída pode ter mudado com a confirmação aberta.
        if (!package.Replaces) EnsureNoClash(package.Manifest.Package, package.Manifest.Kind, package.Manifest.Inputs.Select(i => i.Mod));
        var record = package.Install(Installer, plan, confirmation);
        KeepName(package.Manifest.Package, package.Title);
        return record;
    }

    /// <summary>
    /// O mod em pak que corresponde ao nome, ao ID ou a um trecho sem ambiguidade. Também aceita o
    /// caminho de um mod que não está instalado: um arquivo baixado (zip, 7z ou rar), um arquivo do trio ou a pasta dele.
    /// Se o arquivo baixado traz mais de um mod, o nome do que se quer vem no fim do caminho: <c>Cabelos.zip/Azul_P</c>.
    /// </summary>
    public Task<ModPackage> FindModAsync(string query, CancellationToken cancellation = default) =>
        FindAsync(query, m => m.IsMergeable, "~mods", cancellation);

    /// <summary>
    /// Como <see cref="FindModAsync"/>, mas aceita também os mods de LogicMods. Eles não entram em pacotes: só
    /// servem para comparar o que trazem com os outros.
    /// </summary>
    public Task<ModPackage> FindPakModAsync(string query, CancellationToken cancellation = default) =>
        FindAsync(query, m => m.IsMergeable || m.Kind == ModKind.LogicMod, Tr("~mods or LogicMods"), cancellation);

    /// <summary>
    /// O mod instalado que o usuário quer ligar ou desligar, pelo nome, pelo ID, por um trecho sem ambiguidade ou pelo
    /// caminho de um dos arquivos. Entre cópias do mesmo mod, conta só as que podem mudar.
    /// </summary>
    /// <param name="isOn">Como ele deve ficar.</param>
    public async Task<ModPackage> FindToToggleAsync(string query, bool isOn, CancellationToken cancellation = default)
    {
        var inventory = await ScanAsync(cancellation: cancellation);
        var path = Path.GetFullPath(HostPath.FromUser(query));
        var found = inventory.Mods.Where(m => m.Files.Contains(path, StringComparer.OrdinalIgnoreCase)).ToList();
        if (found.Count == 0) found = [.. inventory.Find(query)];
        if (found.Count == 0) throw new WorkspaceException(Tr($"No installed mod matches \"{query}\". Use sbmod scan --all to see the names."));
        // Um que já está como pedido, ou que não é de ~mods, também serve se for o único: o plano diz o que há com ele.
        var changing = found.Where(m => m.IsMergeable && (isOn ? !m.Enabled : m.Enabled || m.IsStillLoaded)).ToList();
        if (changing.Count > 0) found = changing;
        return found.Count == 1 ? found[0] : throw new WorkspaceException(Tr($"\"{query}\" matches more than one mod. Give the path of the .pak of the one you want:\n") + string.Join('\n', found.Select(m => "  " + (m.Files.FirstOrDefault(f => GameLayout.ActiveName(f).EndsWith(".pak", StringComparison.OrdinalIgnoreCase)) ?? m.Folder))));
    }

    private async Task<ModPackage> FindAsync(string query, Func<ModPackage, bool> accepts, string folders, CancellationToken cancellation)
    {
        var inventory = await ScanAsync(cancellation: cancellation);
        var path = Path.GetFullPath(HostPath.FromUser(query));
        if (File.Exists(path) || (Directory.Exists(path) && query.AsSpan().IndexOfAny('/', '\\') >= 0) || LooseMods.SplitPath(path) is not null)
        {
            return inventory.Mods.FirstOrDefault(m => accepts(m) && m.Files.Contains(path, StringComparer.OrdinalIgnoreCase))
                ?? await (await LooseModsAsync(cancellation)).OpenAsync(path, cancellation);
        }
        var found = inventory.Find(query).Where(accepts).ToList();
        return found.Count switch
        {
            1 => await OpenAsync(found[0], cancellation),
            0 => throw new WorkspaceException(Tr($"No mod in {folders} matches \"{query}\". Use sbmod scan --all to see the names, or give the path of a zip, 7z, rar or .utoc.")),
            _ => throw new WorkspaceException(Tr($"\"{query}\" matches more than one mod:\n") + string.Join('\n', found.Select(m => "  " + m.Id))),
        };
    }

    private async Task<LooseMods> LooseModsAsync(CancellationToken cancellation) =>
        new(await ScannerAsync(cancellation), await DownloadScannerAsync(cancellation), Hasher, Path.Combine(CacheDirectory, "avulsos"));

    /// <summary>
    /// Prepara um mod do inventário ou de um download para ser comparado. Os ligados já estão prontos. Um desativado tem o
    /// nome dos arquivos alterado, e um baixado está compactado: as ferramentas só os leem por uma cópia no cache.
    /// </summary>
    public async Task<ModPackage> OpenAsync(ModPackage mod, CancellationToken cancellation = default)
    {
        if (GameLayout.IsArchive(mod.Folder) && !Directory.Exists(mod.Folder))
        {
            if (!File.Exists(mod.Folder)) throw new WorkspaceException(Tr($"{mod.Folder} is no longer in the folder. Read the downloads again."));
            return await (await LooseModsAsync(cancellation)).OpenArchivedAsync(mod.Folder, mod.Id, cancellation);
        }
        return mod.Files.Any(GameLayout.IsDisabledName) ? await (await LooseModsAsync(cancellation)).OpenDisabledAsync(mod, cancellation) : mod;
    }

    /// <summary>
    /// Os outros mods do arquivo baixado de onde veio um mod que não está instalado. Fora da pasta de downloads, não se sabe
    /// onde o arquivo está.
    /// </summary>
    private async Task<IReadOnlyList<ModPackage>> SiblingsAsync(ModPackage mod, CancellationToken cancellation)
    {
        if (mod.EnabledSource != ModPackage.NotInstalled || mod.Archive is not { } archive || DownloadsDirectory is not { } folder) return [];
        var file = new FileInfo(Path.Combine(folder, archive.FileName));
        if (!file.Exists) return [];
        return (await (await DownloadScannerAsync(cancellation)).InspectAsync(file, cancellation)).Mods;
    }

    /// <summary>
    /// Onde, fora do jogo, há uma cópia igual de um mod instalado: a pasta do pacote, na pasta de saída, ou o arquivo baixado
    /// de onde ele veio. Nulo se nenhuma das duas o tem com o mesmo conteúdo.
    /// </summary>
    private async Task<string?> FindCopyAsync(ModPackage mod, CancellationToken cancellation)
    {
        if (mod.GeneratedAs is not null)
        {
            foreach (var package in FindPackages().Where(p => !p.IsInstalled && p.Manifest.Package.Equals(mod.Name, StringComparison.OrdinalIgnoreCase)))
            {
                if (await IsCopyAsync(package.Directory)) return package.Directory;
            }
        }
        if (mod.Archive is not { } archive || DownloadsDirectory is not { } folder) return null;
        var file = new FileInfo(Path.Combine(folder, archive.FileName));
        if (!file.Exists) return null;
        var download = await (await DownloadScannerAsync(cancellation)).InspectAsync(file, cancellation);
        return download.Mods.Any(m => m.Fingerprint == mod.Fingerprint) ? file.FullName : null;

        async Task<bool> IsCopyAsync(string directory)
        {
            foreach (var installed in mod.Files)
            {
                var ready = Path.Combine(directory, GameLayout.ActiveName(Path.GetFileName(installed)));
                if (!File.Exists(ready) || await Hasher.Sha256Async(ready, cancellation) != await Hasher.Sha256Async(installed, cancellation)) return false;
            }
            return true;
        }
    }

    /// <summary>O mod de mesmo conteúdo dentro de um arquivo compactado; nulo se ele não está lá ou se o arquivo não pode ser lido.</summary>
    internal async Task<ModPackage?> FindInArchiveAsync(string archive, string fingerprint, CancellationToken cancellation)
    {
        var download = await (await DownloadScannerAsync(cancellation)).InspectAsync(new FileInfo(archive), cancellation);
        return download.Mods.FirstOrDefault(m => m.Fingerprint == fingerprint) is { } mod ? await OpenAsync(mod, cancellation) : null;
    }

    /// <summary>O que o mod muda, em grupos explicados (§6).</summary>
    /// <param name="refresh">Recalcula mesmo que o diff já esteja no cache.</param>
    public async Task<GroupedDiff> GroupAsync(ModPackage mod, bool refresh = false, CancellationToken cancellation = default) =>
        await GroupAsync(await Differ.DiffAsync(mod, refresh, cancellation), cancellation);

    private async Task<GroupedDiff> GroupAsync(ModDiff diff, CancellationToken cancellation)
    {
        var texts = _texts.LoadAsync(Language.Current, cancellation);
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
    /// <param name="name">
    /// Nome do pacote; nulo = <c>&lt;Mod&gt;_edited_P</c>. Os arquivos levam também o final <c>_P</c>, se faltar, e o pacote
    /// aparece com o nome dado.
    /// </param>
    /// <exception cref="PackageCheckException">O pacote não saiu como pedido; nada foi gravado.</exception>
    /// <param name="replace">Grava por cima de outro pacote com o mesmo nome, feito de outros mods ou de outro tipo.</param>
    public Task<BuiltPackage> BuildEditAsync(EditPlan plan, string? name = null, bool replace = false, CancellationToken cancellation = default) =>
        BuildAsync(PackageOf(plan, name), replace, cancellation);

    /// <summary>
    /// Gera o pacote de uma edição e confere o resultado, sem gravar nada na pasta de saída, como
    /// <see cref="PrepareMergeAsync"/>.
    /// </summary>
    /// <inheritdoc cref="PrepareMergeAsync"/>
    public Task<PendingPackage> PrepareEditAsync(EditPlan plan, string? name = null, bool replace = false, CancellationToken cancellation = default) =>
        PrepareAsync(PackageOf(plan, name), replace, cancellation);

    private static PackagePlan PackageOf(EditPlan plan, string? name)
    {
        if (plan.Accepted.Count == 0) throw new EditException(Tr("There are no changes left: without this mod, the game is already like that."));
        var fromMod = plan.Diff.Changes.ToHashSet<Change>(ReferenceEqualityComparer.Instance);
        return new PackagePlan
        {
            Name = name is null ? PackageName.ForEdit(plan.Mod.Name) : PackageName.Normalize(name),
            Title = name is null ? null : TitleOf(name),
            Kind = PackageKind.Edit,
            Inputs = [plan.Mod],
            Accepted = [.. plan.Accepted.Select(c => (c, (IReadOnlyList<ModPackage>)(fromMod.Contains(c) ? [plan.Mod] : [])))],
            Decisions = plan.Decisions,
            KeepBrokenJson = plan.KeepBrokenJson,
            FixedCells = [.. plan.FixedCells.Select(f => new ManifestFix(f.Path, plan.Mod.Id))],
        };
    }

    /// <summary>
    /// O que acontece nos assets que mais de um mod traz, entre os mods ligados ou entre os informados. Entram
    /// também os que não dá para mesclar, como os de LogicMods: nos arquivos em que eles aparecem, a comparação é
    /// só pelo conteúdo, e o resultado é "iguais" ou "diferentes".
    /// </summary>
    public async Task<ConflictReport> FindConflictsAsync(IReadOnlyList<ModPackage>? mods = null, CancellationToken cancellation = default)
    {
        var inventory = await ScanAsync(cancellation: cancellation);
        // A mesma regra da contagem de arquivos em comum na lista de mods.
        var candidates = mods ?? [.. inventory.Mods.Where(m => m.Enabled && m.Assets.Count > 0)];
        var shared = Inventory.OverlapsOf(candidates);
        var byContent = shared.Where(e => e.ProvidedBy.Any(m => !m.IsMergeable)).ToList();
        var byValue = shared.Except(byContent).Select(e => e.GamePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var changes = new List<ModChanges>();
        foreach (var mod in candidates.Where(m => m.IsMergeable && m.Assets.Any(a => byValue.Contains(a.GamePath))))
        {
            var diff = await Differ.DiffAsync(mod, cancellation: cancellation);
            changes.Add(new ModChanges(mod.Id, [.. diff.Assets.Where(a => byValue.Contains(a.GamePath)).SelectMany(a => a.Changes)]));
        }
        var outcome = new ChangeMerger(_assetDiffer).Merge(changes);
        var index = await Vanilla.GetIndexAsync(cancellation);
        var compared = await _contents.CompareAsync(byContent, path => index.FilePathOf(path) is not null, cancellation);
        return new ConflictReport(candidates, [.. shared.Select(e => new SharedAsset(
            e.GamePath,
            [.. e.ProvidedBy.Select(m => m.Id)],
            compared.GetValueOrDefault(e.GamePath) ?? new MergeOutcome(
                [.. outcome.Accepted.Where(a => a.Change.Path.Asset.Equals(e.GamePath, StringComparison.OrdinalIgnoreCase))],
                [.. outcome.Conflicts.Where(c => c.Path.Asset.Equals(e.GamePath, StringComparison.OrdinalIgnoreCase))])))]);
    }

    /// <summary>Compara os mods entre si e separa o que se junta sozinho do que precisa de decisão.</summary>
    public async Task<MergePlan> PlanMergeAsync(MergeRequest request, CancellationToken cancellation = default)
    {
        if (request.Mods.Count < 2) throw new EditException(Tr("A merge needs at least two mods. To change just one, use edit."));
        if (request.Mods.GroupBy(m => m.Id, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } repeated) throw new EditException(Tr($"{repeated.Key} appears more than once."));
        var diffs = new List<ModDiff>();
        // Um de cada vez: cada diff abre a tabela do jogo e a do mod, que podem ser enormes.
        foreach (var mod in request.Mods)
        {
            _notify(Tr($"Reading {mod.Id}…"));
            diffs.Add(await Differ.ComputeAsync(mod, cancellation));
        }
        return _mergePlanner.Plan(request, diffs);
    }

    /// <summary>
    /// Compara de novo os mesmos mods, sem lê-los outra vez, com outra escolha sobre as mudanças suspeitas ou sobre as
    /// células malformadas.
    /// </summary>
    public MergePlan ReplanMerge(MergePlan plan, IReadOnlyCollection<string> ignoreSuspect, bool keepBrokenJson) =>
        _mergePlanner.Plan(plan.Request with { IgnoreSuspect = ignoreSuspect, KeepBrokenJson = keepBrokenJson }, plan.Diffs);

    /// <summary>Aplica as decisões e mostra o que elas obrigam a desfazer. Ainda não gera nada.</summary>
    /// <param name="choices">Uma para cada conflito do plano, pelo código dele.</param>
    public Task<FinishedMerge> FinishMergeAsync(MergePlan plan, IReadOnlyDictionary<string, Choice> choices, CancellationToken cancellation = default) =>
        _mergePlanner.FinishAsync(plan, choices, cancellation);

    /// <summary>Gera o pacote de um merge, confere o resultado e o grava na pasta de saída. Não instala nada.</summary>
    /// <exception cref="PackageCheckException">O pacote não saiu como pedido; nada foi gravado.</exception>
    /// <param name="name">Nome do pacote. Os arquivos levam também o final <c>_P</c>, se faltar, e o pacote aparece com o nome dado.</param>
    /// <param name="replace">Grava por cima de outro pacote com o mesmo nome, feito de outros mods ou de outro tipo.</param>
    public Task<BuiltPackage> BuildMergeAsync(FinishedMerge merge, string name, bool replace = false, CancellationToken cancellation = default) =>
        BuildAsync(PackageOf(merge, name), replace, cancellation);

    /// <summary>
    /// Gera o pacote de um merge e confere o resultado, sem gravar nada na pasta de saída: ele só vai para lá em
    /// <see cref="Install(PendingPackage, InstallPlan, string)"/>, e descartá-lo não deixa nada.
    /// </summary>
    /// <exception cref="PackageCheckException">O pacote não saiu como pedido.</exception>
    /// <param name="replace">Na instalação, passa por cima de outro pacote com o mesmo nome, feito de outros mods ou de outro tipo.</param>
    public Task<PendingPackage> PrepareMergeAsync(FinishedMerge merge, string name, bool replace = false, CancellationToken cancellation = default) =>
        PrepareAsync(PackageOf(merge, name), replace, cancellation);

    private async Task<BuiltPackage> BuildAsync(PackagePlan plan, bool replace, CancellationToken cancellation)
    {
        // Sem ler a instalação, não se sabe que nomes o usuário já deu.
        await ScanAsync(cancellation: cancellation);
        var built = await WriteAsync(plan, replace, OutputDirectory, cancellation);
        KeepName(plan.Name, plan.Title);
        return built;
    }

    private async Task<PendingPackage> PrepareAsync(PackagePlan plan, bool replace, CancellationToken cancellation)
    {
        var work = new TempDirectory(TempRoot, "pronto");
        try
        {
            return new PendingPackage(await WriteAsync(plan, replace, work.Path, cancellation), Path.Combine(OutputDirectory, plan.Name), replace, work) { Title = plan.Title };
        }
        catch
        {
            work.Dispose();
            throw;
        }
    }

    private static PackagePlan PackageOf(FinishedMerge merge, string name)
    {
        if (merge.Accepted.Count == 0) throw new EditException(Tr("There are no changes left to put in the package."));
        var mods = merge.Plan.Request.Mods.ToDictionary(m => m.Id, StringComparer.OrdinalIgnoreCase);
        return new PackagePlan
        {
            Name = PackageName.Normalize(name),
            Title = TitleOf(name),
            Kind = PackageKind.Merge,
            Inputs = merge.Plan.Request.Mods,
            Accepted = [.. merge.Accepted.Select(a => (a.Change, (IReadOnlyList<ModPackage>)[.. a.Mods.Select(id => mods[id])]))],
            Decisions = merge.Decisions,
            IgnoreSuspect = [.. merge.Plan.Request.IgnoreSuspect],
            KeepBrokenJson = merge.Plan.Request.KeepBrokenJson,
            FixedCells = [.. merge.FixedCells.Select(f => new ManifestFix(f.Cell.Path, f.Mod))],
        };
    }

    /// <summary>
    /// O que já está na pasta de saída com o nome de um pacote novo e não é o mesmo pacote; nulo se nada. Veja
    /// <see cref="PackageClash"/>.
    /// </summary>
    /// <param name="inputs">Os IDs dos mods do pacote novo.</param>
    /// <exception cref="EditException">O nome não serve para um pacote.</exception>
    public PackageClash? FindPackageClash(string name, PackageKind kind, IEnumerable<string> inputs) =>
        PackageClash.Find(OutputDirectory, PackageName.Normalize(name), kind, inputs, Installer.FindBackup);

    /// <summary>Pacotes gerados que estão na pasta de saída ou instalados, e se servem para a versão atual do jogo.</summary>
    public IReadOnlyList<GeneratedPackage> FindPackages()
    {
        var found = new List<GeneratedPackage>();
        foreach (var (root, isInstalled) in new[] { (OutputDirectory, false), (Game.Mods, true) })
        {
            if (!Directory.Exists(root)) continue;
            foreach (var directory in Directory.EnumerateDirectories(root).Order(StringComparer.OrdinalIgnoreCase))
            {
                var file = Path.Combine(directory, BuildManifest.FileName);
                if (!File.Exists(file)) continue;
                try
                {
                    var manifest = BuildManifest.Load(file);
                    found.Add(new GeneratedPackage(directory, manifest, manifest.Game.Id == Build.Id, isInstalled));
                }
                catch (InvalidDataException)
                {
                    // Outro programa também pode ter um manifest.json; não é um pacote daqui.
                }
            }
        }
        return found;
    }

    /// <summary>Onde há uma cópia de um mod que fez parte de um pacote e não está mais na instalação, numa frase; nulo se não se sabe.</summary>
    private string? FindElsewhere(PackageInput input)
    {
        var name = ModReference.NameOf(input.Mod);
        if (FindPackages().FirstOrDefault(p => !p.IsInstalled && p.Manifest.Package.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } package) return Tr($"There's a package with this name in {package.Directory}: install it to get it back.");
        if (input.Archive is not { } archive) return null;
        return DownloadsDirectory is { } folder && File.Exists(Path.Combine(folder, archive))
            ? Tr($"It came from {archive}, which is in the downloads folder: install it again to get it back.")
            : Tr($"It came from {archive}, which isn't in the downloads folder.");
    }

    /// <summary>Refaz um pacote sobre a versão atual do jogo, com as decisões do manifesto. Ainda não gera nada.</summary>
    /// <param name="package">Nome do pacote, ou a pasta dele.</param>
    /// <param name="keepReversions">Mantém as mudanças que só trazem de volta a versão anterior do jogo.</param>
    public async Task<RebasePlan> PlanRebaseAsync(string package, bool keepReversions = false, CancellationToken cancellation = default)
    {
        var directory = Path.GetFullPath(HostPath.FromUser(package));
        var manifest = File.Exists(Path.Combine(directory, BuildManifest.FileName))
            ? BuildManifest.Load(Path.Combine(directory, BuildManifest.FileName))
            : FindPackages().FirstOrDefault(p => ModReference.Match(package, [p.Manifest.Package]) is not null)?.Manifest
                ?? throw new WorkspaceException(Tr($"Couldn't find a package made by SBModKit in \"{package}\", in {OutputDirectory} or in ~mods."));
        return await new Rebaser(this, DownloadsDirectory).PlanAsync(manifest, keepReversions, cancellation);
    }

    /// <summary>Planeja a instalação de um pacote gerado: ele entra e os mods que ele junta saem. Não toca em nada.</summary>
    /// <param name="package">Pasta do pacote, ou só o nome dele na pasta de saída.</param>
    /// <param name="alsoDisable">Outros mods instalados que devem sair.</param>
    /// <param name="method">Como os mods que saem deixam de valer.</param>
    /// <param name="backupFolder">Pasta para onde vai a versão do pacote que já está instalada; nula para não guardá-la.</param>
    public async Task<InstallPreview> PlanInstallAsync(
        string package, IReadOnlyList<ModPackage> alsoDisable, DisableMethod method = DisableMethod.Move, string? backupFolder = null, CancellationToken cancellation = default)
    {
        var given = HostPath.FromUser(package);
        var directory = new[] { Path.GetFullPath(given), Path.Combine(OutputDirectory, package), Path.Combine(OutputDirectory, package + PackageName.Suffix) }
            .FirstOrDefault(d => File.Exists(Path.Combine(d, BuildManifest.FileName)))
            ?? throw new WorkspaceException(Tr($"Couldn't find a package made by SBModKit in \"{package}\" or in {OutputDirectory}."));
        return await PlanInstallAsync(directory, null, null, alsoDisable, method, backupFolder, cancellation);
    }

    /// <summary>Planeja a instalação de um pacote que ainda não está na pasta de saída. Não toca em nada.</summary>
    /// <inheritdoc cref="PlanInstallAsync(string, IReadOnlyList{ModPackage}, DisableMethod, string?, CancellationToken)"/>
    public Task<InstallPreview> PlanInstallAsync(
        PendingPackage package, IReadOnlyList<ModPackage> alsoDisable, DisableMethod method = DisableMethod.Move, string? backupFolder = null, CancellationToken cancellation = default) =>
        PlanInstallAsync(package.Built.Directory, package.Destination, package.Title, alsoDisable, method, backupFolder, cancellation);

    /// <param name="directory">Onde o pacote está agora.</param>
    /// <param name="destination">Onde ele vai estar ao instalar; nulo se já está lá.</param>
    /// <param name="title">O nome que o usuário digitou ao gerá-lo, se ainda não foi guardado.</param>
    private async Task<InstallPreview> PlanInstallAsync(
        string directory, string? destination, string? title, IReadOnlyList<ModPackage> alsoDisable, DisableMethod method, string? backupFolder, CancellationToken cancellation)
    {
        var manifest = BuildManifest.Load(Path.Combine(directory, BuildManifest.FileName));
        if (manifest.Game.Id != Build.Id)
        {
            throw new WorkspaceException(Tr($"{manifest.Package} was made for another version of the game ({manifest.Game.ShortId}); the installed one is {Build.ShortId}. Build the package again."));
        }
        var enabled = (await ScanAsync(refresh: true, cancellation)).Mods.Where(m => m is { Enabled: true, IsMergeable: true }).ToList();
        var inputs = manifest.Inputs.ToLookup(i => enabled.FirstOrDefault(m => m.Fingerprint == i.Fingerprint));
        var disable = inputs.Where(g => g.Key is not null).Select(g => g.Key!).UnionBy(alsoDisable, m => m.Id).ToList();
        var newName = NewNameFor(manifest.Package, title);
        var plan = await Installer.PlanAsync(directory, manifest, disable, method, backupFolder, cancellation, newName ?? Names.GivenTo(manifest.Package), destination);
        return new InstallPreview
        {
            Plan = plan,
            Manifest = manifest,
            NewName = newName,
            Overlapping = InstallPreview.FindOverlapping(plan, manifest, enabled),
            NotInstalled = [.. inputs[null].Select(i => i.Mod)],
            MissingNeeds = PackageNeeds.FindMissing(manifest, [.. enabled.Where(m => !disable.Any(d => d.Id == m.Id))], disable, Names),
        };
    }

    /// <param name="replace">Grava por cima de outro pacote com o mesmo nome, feito de outros mods ou de outro tipo.</param>
    /// <param name="folder">Onde criar a pasta do pacote: a de saída, ou uma temporária.</param>
    private async Task<BuiltPackage> WriteAsync(PackagePlan plan, bool replace, string folder, CancellationToken cancellation)
    {
        Game.EnsureOutside(OutputDirectory);
        plan = await RelocateAsync(plan, cancellation);
        if (!replace) EnsureNoClash(plan.Name, plan.Kind, plan.Inputs.Select(m => m.Id));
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
            IgnoreSuspect = plan.IgnoreSuspect,
            KeepBrokenJson = plan.KeepBrokenJson,
            FixedCells = plan.FixedCells,
            Assets = [],
            Outputs = [],
        };
        return await _writer.WriteAsync(plan, recipe, folder, cancellation);
    }

    /// <summary>O mesmo pacote é gerado de novo por cima sem perguntar; outro, ou uma cópia guardada, só com o pedido do usuário.</summary>
    /// <exception cref="WorkspaceException">O nome já é de outra coisa na pasta de saída.</exception>
    private void EnsureNoClash(string name, PackageKind kind, IEnumerable<string> inputs)
    {
        if (FindPackageClash(name, kind, inputs) is not { } clash) return;
        throw new WorkspaceException(Tr($"{clash.Folder} already exists: {clash.Describe(Names)}. Building this package with the same name would overwrite it. Choose another name or another folder for the packages, or ask to replace it: in the window, check Replace; on the command line, use --replace."));
    }

    /// <summary>
    /// O plano com cada mod no lugar em que está agora. Entre comparar e gerar, uma instalação pode ter mandado os mods
    /// para <c>~mods_disabled</c>: é o que acontece ao instalar um merge e gerá-lo de novo, com outra escolha, sem
    /// comparar outra vez.
    /// </summary>
    /// <exception cref="WorkspaceException">Um dos mods não está mais instalado; nada foi gravado.</exception>
    private async Task<PackagePlan> RelocateAsync(PackagePlan plan, CancellationToken cancellation)
    {
        if (plan.Inputs.All(m => m.Files.All(File.Exists))) return plan;
        var inventory = await ScanAsync(refresh: true, cancellation);
        var now = new Dictionary<string, ModPackage>(StringComparer.Ordinal);
        foreach (var mod in plan.Inputs.Where(m => !m.Files.All(File.Exists)))
        {
            // A impressão digital vem do conteúdo: é o mesmo mod, ainda que os arquivos tenham outro nome e outra pasta.
            var found = inventory.Mods.FirstOrDefault(m => m.Fingerprint == mod.Fingerprint)
                ?? throw new WorkspaceException(Tr($"{mod.Label} is no longer where it was when the mods were compared. Choose the mods and compare again."));
            now[mod.Fingerprint] = await OpenAsync(found, cancellation) with { Id = mod.Id };
        }
        return plan with
        {
            Inputs = [.. plan.Inputs.Select(Now)],
            Accepted = [.. plan.Accepted.Select(a => (a.Change, (IReadOnlyList<ModPackage>)[.. a.Mods.Select(Now)]))],
        };

        ModPackage Now(ModPackage mod) => now.GetValueOrDefault(mod.Fingerprint, mod);
    }

    /// <summary>
    /// Extrai todas as tabelas do jogo para o cache e monta o grafo de citações. O snapshot fica guardado por build; é ele que
    /// permite, depois de uma atualização, saber o que é "tabela velha" num mod.
    /// </summary>
    public async Task<VanillaSnapshot> BuildVanillaAsync(CancellationToken cancellation = default)
    {
        var index = await Vanilla.GetIndexAsync(cancellation);
        var tables = index.FindUnder(GamePath.TablesFolder);
        _notify(Tr("Extracting the game's tables…"));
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

    /// <summary>Gera os paks e o script do teste dos casos de ordem que o primeiro não cobriu (F9). Não instala nada.</summary>
    public async Task<IReadOnlyList<string>> BuildOrderProbeAsync(string outputDirectory, CancellationToken cancellation = default)
    {
        Game.EnsureOutside(outputDirectory);
        return await new OrderProbe(Vanilla, Loader, Packager, Repak, TempRoot).BuildAsync(outputDirectory, await _texts.GetFileAsync(OrderProbe.TextsLanguage, cancellation), cancellation);
    }

    /// <summary>Gera o pak do teste de qual cópia o jogo lê, a do .ucas ou a do .pak. Não instala nada.</summary>
    public Task<IReadOnlyList<string>> BuildCopyProbeAsync(string outputDirectory, CancellationToken cancellation = default)
    {
        Game.EnsureOutside(outputDirectory);
        return new CopyProbe(Vanilla, Loader, Packager, Repak, TempRoot).BuildAsync(outputDirectory, cancellation);
    }

    /// <summary>Gera o mod que mostra, na tela Mods, o quadro "Isso também desfaz". Não instala nada.</summary>
    public Task<IReadOnlyList<string>> BuildDependencyProbeAsync(string outputDirectory, CancellationToken cancellation = default)
    {
        Game.EnsureOutside(outputDirectory);
        return new DependencyProbe(Vanilla, Loader, Packager, TempRoot).BuildAsync(outputDirectory, CheckDependencyProbeAsync, cancellation);
    }

    /// <summary>
    /// Abre o mod de teste como a interface abre um arquivo e confere o quadro: com tudo ligado, nada sai junto; com o
    /// grupo da mudança desligado, sai junto a linha tirada, e só ela.
    /// </summary>
    private async Task CheckDependencyProbeAsync(string utoc, CancellationToken cancellation)
    {
        var (diff, groups) = await GroupAsync(await FindModAsync(utoc, cancellation), refresh: true, cancellation);
        var changes = diff.Changes.ToList();
        var removed = changes.SingleOrDefault(c => c.Kind == ChangeKind.Removed && c.Path.Row == DependencyProbe.RemovedRow);
        var changed = changes.SingleOrDefault(c => c.Kind == ChangeKind.Modified && c.Path.Row == DependencyProbe.ChangedRow);
        if (changes.Count != 2 || removed is null || changed is null)
        {
            throw new WorkspaceException(Tr($"{DependencyProbe.PackageName} came out with {changes.Count} changes from the game, and not with the two that were planned, so nothing was saved."));
        }
        var off = groups.Single(g => g.Changes.Contains(changed)).Changes;
        var dependencies = new DependencyResolver(Knowledge.References);
        var dependents = dependencies.FindDependents([.. changes.Except(off)], off, keepListsWhole: true);
        if (dependencies.FindDependents(changes, [], keepListsWhole: true).Count > 0 || dependents.Count != 1 || !ReferenceEquals(dependents[0].Change, removed))
        {
            throw new WorkspaceException(Tr("Turning off the group Test_Middle wouldn't show the box This also undoes, so nothing was saved."));
        }
    }
}

/// <summary>As mudanças de um mod e os grupos em que elas foram reunidas.</summary>
public sealed record GroupedDiff(ModDiff Diff, IReadOnlyList<ChangeGroup> Groups);

/// <param name="Mods">Mods comparados.</param>
/// <param name="Assets">Os assets que mais de um deles traz.</param>
public sealed record ConflictReport(IReadOnlyList<ModPackage> Mods, IReadOnlyList<SharedAsset> Assets);

/// <summary>Um asset que mais de um mod traz, e o que aconteceria num merge.</summary>
public sealed record SharedAsset(string GamePath, IReadOnlyList<string> Mods, MergeOutcome Outcome)
{
    /// <summary>
    /// Se os mods trazem o mesmo arquivo, quando ele só pode ser comparado inteiro: malhas, texturas,
    /// Blueprints e tudo o que vem de LogicMods. Nulo quando ele é comparado valor a valor.
    /// </summary>
    public ContentMatch? Content => Outcome switch
    {
        { Conflicts: [], Accepted: [{ Change.Path.Export: null, Mods.Count: > 1 }] } => ContentMatch.Identical,
        // Um lado que mexe por dentro tem certamente outro conteúdo; um que troca o arquivo sem hash, não se sabe.
        { Conflicts: [{ Path.Export: null } whole] } => whole.Sides.Any(s => s is { IsPartial: false, Value: null }) ? ContentMatch.Unknown : ContentMatch.Different,
        _ => null,
    };
}

/// <summary>Como mods que trazem o mesmo arquivo inteiro se comparam.</summary>
public enum ContentMatch
{
    /// <summary>O mesmo conteúdo em todos: tanto faz qual deles vale.</summary>
    Identical,
    /// <summary>Cada um tem a sua versão, e só uma aparece no jogo.</summary>
    Different,
    /// <summary>Faltou o hash de algum deles, e a extração também não deu.</summary>
    Unknown,
}

/// <param name="Packages">Pacotes do jogo no índice.</param>
/// <param name="Tables">Tabelas extraídas.</param>
public sealed record VanillaSnapshot(GameBuild Build, string Directory, int Packages, int Tables);

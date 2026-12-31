using System.Security.Cryptography;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Scanner;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;
using SbModKit.Workspace;

namespace SbModKit.Tests.Interface;

/// <summary>
/// O kit das telas com o instalador de verdade, num jogo falso em pasta temporária: o que a janela mostra e confirma é o
/// que vai para o disco.
/// </summary>
internal sealed class DiskKit : FakeKit, IDisposable
{
    private readonly TempDirectory _root = new(Path.GetTempPath(), "sbmodkit-janela");
    private readonly Installer _installer;
    private readonly ModProfiles _profiles;
    private readonly DownloadInstaller _downloads;
    private readonly ModDeleter _deleter;

    public DiskKit()
    {
        Game = new GameLayout(_root.Combine("Stellar Blade"));
        Directory.CreateDirectory(Game.Mods);
        _installer = new Installer(Game, FileHasher.Instance, _root.Combine("registros"));
        var advisor = new ToggleAdvisor(Game, _ => Task.FromResult<IPackageIndex>(new PackageIndex([])), (m, _) => Task.FromResult(m), (m, _) => Task.FromResult<IReadOnlySet<ulong>>(Uses.GetValueOrDefault(m.Fingerprint) ?? []));
        var store = new ProfileStore(_root.Combine("perfis"));
        _deleter = new ModDeleter(_installer, store, async token => (await ScanAsync(true, token)).Mods, advisor, (m, _) => Task.FromResult(Copies.GetValueOrDefault(m.Fingerprint)));
        _profiles = new ModProfiles(Game, _installer, store, (_, _) => Task.FromResult<IReadOnlyList<ModPackage>>(Scan()), advisor, SetName, given: () => new GivenNames(Given),
            search: async (missing, token) => await _downloads!.FindMissingAsync(missing, await FindDownloadsAsync(false, token), token), forget: plan => _downloads!.DeleteExtracted(plan.Steps));
        _downloads = new DownloadInstaller(
            Game, _installer, FileHasher.Instance, advisor, _root.Combine("cache"), (file, _) => Task.FromResult(Downloads.Single(d => d.File == file.FullName)), token => ScanAsync(true, token));
    }

    public GameLayout Game { get; }

    public override string GameFolder => Game.Root;

    /// <summary>O que cada mod traz, pelo conteúdo dele: caminho de jogo e ID do pacote.</summary>
    public Dictionary<string, (string GamePath, ulong Id)[]> Brings { get; } = [];

    /// <summary>Os pacotes que cada mod usa e não traz, pelo conteúdo dele.</summary>
    public Dictionary<string, HashSet<ulong>> Uses { get; } = [];

    /// <summary>Onde há uma cópia de cada mod fora do jogo, pelo conteúdo dele.</summary>
    public Dictionary<string, string> Copies { get; } = [];

    /// <summary>Os mods que estão no disco; se o teste preparou uma lista, vale ela.</summary>
    public override Task<Inventory> ScanAsync(bool refresh, CancellationToken cancellation) =>
        Mods.Count > 0 ? base.ScanAsync(refresh, cancellation) : Task.FromResult(new Inventory(Game, Samples.Build, Scan(), []));

    /// <summary>Os mods da última leitura do disco.</summary>
    private List<ModPackage> _scanned = [];

    private List<ModPackage> Scan() => _scanned = [.. new GivenNames(Given).ApplyTo(DiskMods.Scan(Game).Select(m => m with
    {
        Assets = AssetsOf(m.Fingerprint),
        Archive = Pages.TryGetValue(m.Name, out var page) ? new SourceArchive("baixado.zip", null, null) { PageName = page } : null,
    }))];

    /// <summary>O nome da página do Nexus de cada mod, pelo nome do arquivo.</summary>
    public Dictionary<string, string> Pages { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Os da última leitura, como no workspace. As telas os pedem uma vez por mod, e reler o disco a cada uma levava minutos no Windows.</summary>
    public override ModNames Names => new(new GivenNames(Given).ApplyTo(_scanned).OrderByDescending(m => m.Enabled), new GivenNames(Given));

    private void SetName(string file, string? name)
    {
        if (name is null) Given.Remove(file);
        else Given[file] = name;
    }

    public override async Task<SwitchPreview?> PlanRenameAsync(string file, string? name, CancellationToken cancellation)
    {
        var (before, after) = (Given.GetValueOrDefault(file), GivenNameStore.Clean(name));
        var names = new Dictionary<string, string>(Given, StringComparer.OrdinalIgnoreCase);
        names.Remove(file);
        if (after is not null) names[file] = after;
        var preview = await _profiles.PlanRenameAsync(new NameChange(file, before, after), new GivenNames(names), cancellation);
        return preview.Plan.Steps.Count == 0 ? null : preview;
    }

    public override Task<SwitchPreview> PlanFoldersAsync(CancellationToken cancellation) => _profiles.PlanFoldersAsync(cancellation);

    private ProvidedAsset[] AssetsOf(string fingerprint) =>
        [.. Brings.GetValueOrDefault(fingerprint, []).Select(a => new ProvidedAsset(a.GamePath, a.GamePath, a.Id, "SkeletalMesh", false, 1000, false, $"{fingerprint}-{a.Id}"))];

    /// <summary>Põe um zip de verdade na pasta de downloads. O conteúdo de um mod em pak é um texto, como em <see cref="DiskMods"/>.</summary>
    /// <param name="mods">O caminho de cada mod em pak dentro do zip, sem extensão, e o conteúdo dele.</param>
    /// <param name="others">Os outros arquivos, inclusive os de um script do UE4SS.</param>
    public Download AddDownload(string fileName, int day, (string Id, string Content)[] mods, params string[] others)
    {
        var folder = Directory.CreateDirectory(_root.Combine("baixados")).FullName;
        DownloadsFolder = folder;
        var contents = mods.SelectMany(m => DiskMods.Extensions.Select(e => (Name: m.Id + e, Text: m.Content + e))).Concat(others.Select(o => (Name: o, Text: o))).ToArray();
        Archives.Write(Path.Combine(folder, fileName), "zip", [.. contents.Select(c => (c.Name, System.Text.Encoding.UTF8.GetBytes(c.Text)))]);
        var texts = mods.ToDictionary(m => m.Id, m => m.Content);
        var files = contents.Select(c => new ArchivedFile(c.Name, c.Text.Length, null)).ToList();
        var sample = Samples.Download(fileName, day);
        var found = ArchivedModFinder.Find(files, sample.Title).Select(m => new ModPackage
        {
            Id = m.Id, Name = m.Name, Kind = m.Kind, Folder = Path.Combine(folder, fileName), Files = [.. m.Files.Select(f => f.Path)], Fingerprint = texts.GetValueOrDefault(m.Id, m.Id),
            Enabled = false, EnabledSource = ModPackage.NotInstalled, Archive = sample.Archive, Assets = AssetsOf(texts.GetValueOrDefault(m.Id, "")),
        }).ToList();
        var own = found.SelectMany(m => m.Files).ToHashSet();
        var download = sample with { File = Path.Combine(folder, fileName), Mods = found, Others = [.. files.Where(f => !own.Contains(f.Path))] };
        Downloads.Add(download);
        return download;
    }

    public override async Task<DownloadReport> FindDownloadsAsync(bool refresh, CancellationToken cancellation) =>
        new(DownloadsFolder!, DownloadReport.Compare(Downloads, await ScanAsync(refresh, cancellation)), []);

    /// <summary>Uma pasta fora do jogo.</summary>
    public string Outside(params string[] parts) => _root.Combine(parts);

    /// <summary>Gera um pacote: o .pak sai igual em todos, e o manifesto muda a cada vez, como no SBModKit.</summary>
    /// <param name="content">O que vai no .ucas e no .utoc.</param>
    public string Generate(string output, string name, string content)
    {
        var directory = Directory.CreateDirectory(Path.Combine(output, name)).FullName;
        var outputs = new List<FileRecord>();
        foreach (var extension in (string[])["pak", "ucas", "utoc"])
        {
            var file = Path.Combine(directory, $"{name}.{extension}");
            File.WriteAllText(file, extension == "pak" ? "pak" : $"{content}.{extension}");
            outputs.Add(new FileRecord(Path.GetFileName(file), new FileInfo(file).Length, Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file)))));
        }
        (Samples.Manifest(name, PackageKind.Merge, Samples.Build) with { CreatedAt = DateTimeOffset.UtcNow, Outputs = outputs }).Save(Path.Combine(directory, BuildManifest.FileName));
        return directory;
    }

    /// <summary>Gera um pacote que ainda não está na pasta de saída, como o de um merge antes da confirmação.</summary>
    /// <inheritdoc cref="Generate"/>
    /// <param name="title">O nome digitado, se não é o dos arquivos.</param>
    public PendingPackage Prepare(string output, string name, string content, string? title = null)
    {
        var work = new TempDirectory(_root.Combine("cache"), "pronto");
        var directory = Generate(work.Path, name, content);
        var manifest = BuildManifest.Load(Path.Combine(directory, BuildManifest.FileName));
        return Hold(new BuiltPackage(directory, [.. manifest.Outputs.Select(o => Path.Combine(directory, o.Name))], manifest), Path.Combine(output, name), replaces: false, work, title);
    }

    public override Task<InstallPreview> PlanInstallAsync(string package, IReadOnlyList<ModPackage> alsoDisable, DisableMethod method, string? backupFolder, CancellationToken cancellation) =>
        PlanInstallAsync(package, null, null, alsoDisable, method, backupFolder, cancellation);

    public override Task<InstallPreview> PlanInstallAsync(PendingPackage package, IReadOnlyList<ModPackage> alsoDisable, DisableMethod method, string? backupFolder, CancellationToken cancellation) =>
        PlanInstallAsync(package.Built.Directory, package.Destination, package.Title, alsoDisable, method, backupFolder, cancellation);

    private async Task<InstallPreview> PlanInstallAsync(string package, string? destination, string? title, IReadOnlyList<ModPackage> alsoDisable, DisableMethod method, string? backupFolder, CancellationToken cancellation)
    {
        var manifest = BuildManifest.Load(Path.Combine(package, BuildManifest.FileName));
        var newName = Given.ContainsKey(manifest.Package) ? null : title;
        var plan = await _installer.PlanAsync(package, manifest, alsoDisable, method, backupFolder, cancellation, newName ?? Given.GetValueOrDefault(manifest.Package), destination);
        return new InstallPreview { Plan = plan, Manifest = manifest, NewName = newName, Overlapping = InstallPreview.FindOverlapping(plan, manifest, Overlapping), NotInstalled = [] };
    }

    public override Task<DownloadPreview> PlanDownloadAsync(string archive, IReadOnlyCollection<string> mods, IReadOnlyList<ModPackage> alsoDisable, DisableMethod method, CancellationToken cancellation) =>
        _downloads.PlanAsync(archive, mods, alsoDisable, method, cancellation);

    public override Task InstallAsync(InstallPlan confirmed)
    {
        if (confirmed.Archive is null) _installer.Execute(confirmed, confirmed.Code);
        else _downloads.Execute(confirmed, confirmed.Code);
        Installed.Add(confirmed);
        return Task.CompletedTask;
    }

    public override Task InstallAsync(PendingPackage package, InstallPlan confirmed)
    {
        package.Install(_installer, confirmed, confirmed.Code);
        if (package.Title is { } title) Given.TryAdd(package.Manifest.Package, title);
        Installed.Add(confirmed);
        Published.Add(package.Destination);
        return Task.CompletedTask;
    }

    public override Task<IReadOnlyList<(string Path, InstallRecord Record)>> FindInstallationsAsync(CancellationToken cancellation) => Task.FromResult<IReadOnlyList<(string Path, InstallRecord Record)>>([.. _installer.Records(), .. Installations]);

    public override Task<IReadOnlyList<UndoOutlook>> ForeseeUndoAsync(IReadOnlyList<InstallRecord> records, CancellationToken cancellation) => Task.FromResult(_installer.ForeseeUndo(records));

    public override Task<InstallPlan> PlanRollbackAsync(string record, bool deletePackage, string? backupFolder, CancellationToken cancellation) =>
        Task.FromResult(_installer.PlanRollback(record, deletePackage, backupFolder));

    public override Task<RollbackResult> RollbackAsync(string record, InstallPlan confirmed) =>
        Task.FromResult(_installer.Rollback(record, confirmed.Code, confirmed.PackageFiles.Count > 0, confirmed.BackupFolder));

    /// <summary>O que foi interrompido no meio, sem que nada disso esteja no disco; nulo se nada.</summary>
    public string? Interruption { get; set; }

    /// <summary>O que segura a leitura dos perfis; nulo para ler na hora.</summary>
    public Task? ProfilesGate { get; set; }

    public override async Task<ProfileOverview> FindProfilesAsync(bool refresh, CancellationToken cancellation)
    {
        if (ProfilesGate is { } gate) await gate.WaitAsync(cancellation);
        CountReread(refresh);
        ProfileReads++;
        var view = await _profiles.ViewAsync(refresh, cancellation);
        // Como o workspace: nada se compara com os perfis antes de desfazer o que parou.
        return Interruption is null ? view : view with { Interruption = Interruption, Profiles = [.. view.Profiles.Select(p => new ProfileState(p.Profile, Plan: null))] };
    }

    public override string? FindProfileName(string name) => _profiles.FindName(name);

    public override Task<ModProfile> SaveProfileAsync(string name, bool replace, CancellationToken cancellation) => _profiles.SaveAsync(name, replace, cancellation);

    public override Task RenameProfileAsync(string name, string newName, CancellationToken cancellation) => Task.FromResult(_profiles.Rename(name, newName));

    public override Task DeleteProfileAsync(string name, CancellationToken cancellation) => Task.FromResult(_profiles.Delete(name));

    public override Task<SwitchPreview> PlanSwitchAsync(string profile, bool searchDownloads, CancellationToken cancellation) => _profiles.PlanAsync(profile, cancellation, searchDownloads);

    public override Task<SwitchPreview> PlanToggleAsync(ModPackage mod, bool isOn, CancellationToken cancellation) => _profiles.PlanToggleAsync([new ModToggle(mod, isOn)], cancellation);

    public override Task<SwitchPreview> PlanUnmergeAsync(ModPackage package, CancellationToken cancellation) => _profiles.PlanUnmergeAsync(package, cancellation);

    public override Task<DeletePreview> PlanDeleteAsync(ModPackage mod, string? backupFolder, CancellationToken cancellation) => _deleter.PlanAsync(mod, backupFolder, cancellation);

    public override Task<IReadOnlyList<string>> DeleteAsync(DeletePlan confirmed) => Task.FromResult(_deleter.Execute(confirmed, confirmed.Code));

    public override Task<SwitchPreview> PlanSwitchBackAsync(CancellationToken cancellation) => Task.FromResult(_profiles.PlanUndo());

    public override Task SwitchAsync(SwitchPreview confirmed)
    {
        _profiles.Execute(confirmed, confirmed.Plan.Code);
        return Task.CompletedTask;
    }

    public void Dispose() => _root.Dispose();
}

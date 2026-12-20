using System.Security.Cryptography;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Install;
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

    public DiskKit()
    {
        Game = new GameLayout(_root.Combine("Stellar Blade"));
        Directory.CreateDirectory(Game.Mods);
        _installer = new Installer(Game, FileHasher.Instance, _root.Combine("registros"));
        _profiles = new ModProfiles(Game, _installer, new ProfileStore(_root.Combine("perfis")), (_, _) => Task.FromResult<IReadOnlyList<ModPackage>>(DiskMods.Scan(Game)));
    }

    public GameLayout Game { get; }

    public override string GameFolder => Game.Root;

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

    public override async Task<InstallPreview> PlanInstallAsync(string package, IReadOnlyList<ModPackage> alsoDisable, DisableMethod method, string? backupFolder, CancellationToken cancellation)
    {
        var manifest = BuildManifest.Load(Path.Combine(package, BuildManifest.FileName));
        var plan = await _installer.PlanAsync(package, manifest, alsoDisable, method, backupFolder, cancellation);
        return new InstallPreview { Plan = plan, Manifest = manifest, Overlapping = InstallPreview.FindOverlapping(plan, manifest, Overlapping), NotInstalled = [] };
    }

    public override Task InstallAsync(InstallPlan confirmed)
    {
        _installer.Execute(confirmed, confirmed.Code);
        Installed.Add(confirmed);
        return Task.CompletedTask;
    }

    public override Task<IReadOnlyList<(string Path, InstallRecord Record)>> FindInstallationsAsync(CancellationToken cancellation) => Task.FromResult(_installer.Records());

    public override Task<InstallPlan> PlanRollbackAsync(string record, bool deletePackage, string? backupFolder, CancellationToken cancellation) =>
        Task.FromResult(_installer.PlanRollback(record, deletePackage, backupFolder));

    public override Task<RollbackResult> RollbackAsync(string record, InstallPlan confirmed) =>
        Task.FromResult(_installer.Rollback(record, confirmed.Code, confirmed.PackageFiles.Count > 0, confirmed.BackupFolder));

    public override Task<ProfileOverview> FindProfilesAsync(bool refresh, CancellationToken cancellation) => _profiles.ViewAsync(refresh, cancellation);

    public override string? FindProfileName(string name) => _profiles.FindName(name);

    public override Task<ModProfile> SaveProfileAsync(string name, bool replace, CancellationToken cancellation) => _profiles.SaveAsync(name, replace, cancellation);

    public override Task RenameProfileAsync(string name, string newName, CancellationToken cancellation) => Task.FromResult(_profiles.Rename(name, newName));

    public override Task DeleteProfileAsync(string name, CancellationToken cancellation) => Task.FromResult(_profiles.Delete(name));

    public override Task<SwitchPreview> PlanSwitchAsync(string profile, CancellationToken cancellation) => _profiles.PlanAsync(profile, cancellation);

    public override Task<SwitchPreview> PlanSwitchBackAsync(CancellationToken cancellation) => Task.FromResult(_profiles.PlanUndo());

    public override Task SwitchAsync(SwitchPreview confirmed)
    {
        _profiles.Execute(confirmed, confirmed.Plan.Code);
        return Task.CompletedTask;
    }

    public void Dispose() => _root.Dispose();
}

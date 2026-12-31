using SbModKit.Core.Domain;
using SbModKit.Edit;
using SbModKit.Install;
using SbModKit.Knowledge;
using SbModKit.Merge;
using SbModKit.Workspace;

namespace SbModKit.App.Services;

/// <summary>As operações de verdade, sobre o jogo instalado.</summary>
public sealed class WorkspaceModKit(SbWorkspace workspace) : IModKit, IDisposable
{
    private readonly DependencyResolver _dependencies = new(workspace.Knowledge.References);

    /// <summary>Uma operação por vez: duas comparações juntas abririam o dobro de tabelas, e cada uma pode ter centenas de MB.</summary>
    private readonly SemaphoreSlim _turn = new(1);

    public string GameFolder => workspace.Game.Root;

    public DateTimeOffset GameDate => workspace.Build.CompiledAt;

    public string OutputFolder => workspace.OutputDirectory;

    public KnowledgeBase Knowledge => workspace.Knowledge;

    public Task ChangeOutputFolderAsync(string folder, CancellationToken cancellation) => RunAsync(
        () =>
        {
            workspace.ChangeOutputDirectory(folder);
            return Task.FromResult(true);
        },
        cancellation);

    public string? DownloadsFolder => workspace.DownloadsDirectory;

    public Task ChangeDownloadsFolderAsync(string folder, CancellationToken cancellation) => RunAsync(
        () =>
        {
            workspace.ChangeDownloadsDirectory(folder);
            return Task.FromResult(true);
        },
        cancellation);

    public Task<DownloadReport> FindDownloadsAsync(bool refresh, CancellationToken cancellation) => RunAsync(() => workspace.ScanDownloadsAsync(refresh, cancellation), cancellation);

    /// <summary>Fora da vez das outras operações: só olha nomes e datas, e uma comparação demorada não a atrasa.</summary>
    public Task<string> MarkAsync() => Task.Run(() => workspace.Mark);

    public ModNames Names => workspace.Names;

    public Task RenameAsync(string file, string? name, CancellationToken cancellation) => RunAsync(() => Task.FromResult(workspace.Rename(file, name)), cancellation);

    public Task<SwitchPreview?> PlanRenameAsync(string file, string? name, CancellationToken cancellation) => RunAsync(() => workspace.PlanRenameAsync(file, name, cancellation), cancellation);

    public Task<SwitchPreview> PlanFoldersAsync(CancellationToken cancellation) => RunAsync(() => workspace.Profiles.PlanFoldersAsync(cancellation), cancellation);

    public Task<Inventory> ScanAsync(bool refresh, CancellationToken cancellation) => RunAsync(() => workspace.ScanAsync(refresh, cancellation), cancellation);

    public Task<ModPackage> OpenAsync(string path, CancellationToken cancellation) => RunAsync(() => workspace.FindModAsync(path, cancellation), cancellation);

    public Task<GroupedDiff> DiffAsync(ModPackage mod, CancellationToken cancellation) =>
        RunAsync(async () => await workspace.GroupAsync(await workspace.OpenAsync(mod, cancellation), cancellation: cancellation), cancellation);

    public IReadOnlyList<Dependent> FindDependents(IReadOnlyCollection<Change> accepted, IReadOnlyCollection<Change> rejected) =>
        _dependencies.FindDependents(accepted, rejected, keepListsWhole: true);

    public Task<PendingPackage> EditAsync(ModPackage mod, EditRequest request, string name, bool replace, CancellationToken cancellation) => RunAsync(
        async () => await workspace.PrepareEditAsync(await workspace.PlanEditAsync(await workspace.OpenAsync(mod, cancellation), request, cancellation), name, replace, cancellation), cancellation);

    public PackageClash? FindPackageClash(string name, PackageKind kind, IReadOnlyCollection<string> inputs)
    {
        try
        {
            return workspace.FindPackageClash(name, kind, inputs);
        }
        catch (EditException)
        {
            // O nome não serve; a geração diz por quê.
            return null;
        }
    }

    public Task<ConflictReport> FindSharedAsync(CancellationToken cancellation) => RunAsync(() => workspace.FindConflictsAsync(cancellation: cancellation), cancellation);

    public Task<MergePlan> PlanMergeAsync(MergeRequest request, CancellationToken cancellation) => RunAsync(
        async () =>
        {
            var mods = new List<ModPackage>();
            foreach (var mod in request.Mods) mods.Add(await workspace.OpenAsync(mod, cancellation));
            return await workspace.PlanMergeAsync(request with { Mods = mods }, cancellation);
        },
        cancellation);

    public Task<MergePlan> ReplanMergeAsync(MergePlan plan, IReadOnlyCollection<string> ignoreSuspect, bool keepBrokenJson, CancellationToken cancellation) =>
        RunAsync(() => Task.FromResult(workspace.ReplanMerge(plan, ignoreSuspect, keepBrokenJson)), cancellation);

    public Task<(FinishedMerge Merge, PendingPackage Package)> MergeAsync(MergePlan plan, IReadOnlyDictionary<string, Choice> choices, string name, bool replace, CancellationToken cancellation) => RunAsync(
        async () =>
        {
            var merge = await workspace.FinishMergeAsync(plan, choices, cancellation);
            return (merge, await workspace.PrepareMergeAsync(merge, name, replace, cancellation));
        },
        cancellation);

    public Task<IReadOnlyList<GeneratedPackage>> FindPackagesAsync(CancellationToken cancellation) => RunAsync(() => Task.FromResult(workspace.FindPackages()), cancellation);

    public Task<RebasePlan> PlanRebaseAsync(string package, CancellationToken cancellation) => RunAsync(() => workspace.PlanRebaseAsync(package, cancellation: cancellation), cancellation);

    public Task<PendingPackage> BuildEditAsync(EditPlan plan, string name, bool replace, CancellationToken cancellation) => RunAsync(() => workspace.PrepareEditAsync(plan, name, replace, cancellation), cancellation);

    public Task<InstallPreview> PlanInstallAsync(string package, IReadOnlyList<ModPackage> alsoDisable, DisableMethod method, string? backupFolder, CancellationToken cancellation) =>
        RunAsync(() => workspace.PlanInstallAsync(package, alsoDisable, method, backupFolder, cancellation), cancellation);

    public Task<InstallPreview> PlanInstallAsync(PendingPackage package, IReadOnlyList<ModPackage> alsoDisable, DisableMethod method, string? backupFolder, CancellationToken cancellation) =>
        RunAsync(() => workspace.PlanInstallAsync(package, alsoDisable, method, backupFolder, cancellation), cancellation);

    public Task<DownloadPreview> PlanDownloadAsync(string archive, IReadOnlyCollection<string> mods, IReadOnlyList<ModPackage> alsoDisable, DisableMethod method, CancellationToken cancellation) =>
        RunAsync(() => workspace.PlanDownloadAsync(archive, mods, alsoDisable, method, cancellation), cancellation);

    public Task<IReadOnlyList<(string Path, InstallRecord Record)>> FindInstallationsAsync(CancellationToken cancellation) => RunAsync(() => Task.FromResult(workspace.Installer.Records()), cancellation);

    public Task<IReadOnlyList<UndoOutlook>> ForeseeUndoAsync(IReadOnlyList<InstallRecord> records, CancellationToken cancellation) => RunAsync(() => Task.FromResult(workspace.Installer.ForeseeUndo(records)), cancellation);

    public Task<InstallPlan> PlanRollbackAsync(string record, bool deletePackage, string? backupFolder, CancellationToken cancellation) =>
        RunAsync(() => Task.FromResult(workspace.Installer.PlanRollback(record, deletePackage, backupFolder)), cancellation);

    public Task InstallAsync(InstallPlan confirmed) => RunAsync(() => Task.FromResult(workspace.Install(confirmed, confirmed.Code)), CancellationToken.None);

    public Task InstallAsync(PendingPackage package, InstallPlan confirmed) => RunAsync(() => Task.FromResult(workspace.Install(package, confirmed, confirmed.Code)), CancellationToken.None);

    public Task<RollbackResult> RollbackAsync(string record, InstallPlan confirmed) =>
        RunAsync(() => Task.FromResult(workspace.Installer.Rollback(record, confirmed.Code, confirmed.PackageFiles.Count > 0, confirmed.BackupFolder)), CancellationToken.None);

    public Task<ProfileOverview> FindProfilesAsync(bool refresh, CancellationToken cancellation) => RunAsync(() => workspace.Profiles.ViewAsync(refresh, cancellation), cancellation);

    public string? FindProfileName(string name) => workspace.Profiles.FindName(name);

    public Task<ModProfile> SaveProfileAsync(string name, bool replace, CancellationToken cancellation) => RunAsync(() => workspace.Profiles.SaveAsync(name, replace, cancellation), cancellation);

    public Task RenameProfileAsync(string name, string newName, CancellationToken cancellation) => RunAsync(() => Task.FromResult(workspace.Profiles.Rename(name, newName)), cancellation);

    public Task DeleteProfileAsync(string name, CancellationToken cancellation) => RunAsync(() => Task.FromResult(workspace.Profiles.Delete(name)), cancellation);

    public Task<SwitchPreview> PlanSwitchAsync(string profile, bool searchDownloads, CancellationToken cancellation) =>
        RunAsync(() => workspace.Profiles.PlanAsync(profile, cancellation, searchDownloads), cancellation);

    public Task<SwitchPreview> PlanToggleAsync(ModPackage mod, bool isOn, CancellationToken cancellation) => RunAsync(() => workspace.Profiles.PlanToggleAsync([new ModToggle(mod, isOn)], cancellation), cancellation);

    public Task<SwitchPreview> PlanUnmergeAsync(ModPackage package, CancellationToken cancellation) => RunAsync(() => workspace.Profiles.PlanUnmergeAsync(package, cancellation), cancellation);

    public Task<DeletePreview> PlanDeleteAsync(ModPackage mod, string? backupFolder, CancellationToken cancellation) => RunAsync(() => workspace.Deleter.PlanAsync(mod, backupFolder, cancellation), cancellation);

    public Task<IReadOnlyList<string>> DeleteAsync(DeletePlan confirmed) => RunAsync(() => Task.FromResult(workspace.Deleter.Execute(confirmed, confirmed.Code)), CancellationToken.None);

    public Task<SwitchPreview> PlanSwitchBackAsync(CancellationToken cancellation) => RunAsync(() => Task.FromResult(workspace.Profiles.PlanUndo()), cancellation);

    public Task SwitchAsync(SwitchPreview confirmed) => RunAsync(
        () =>
        {
            workspace.Profiles.Execute(confirmed, confirmed.Plan.Code);
            return Task.FromResult(true);
        },
        CancellationToken.None);

    public void Dispose() => _turn.Dispose();

    private async Task<T> RunAsync<T>(Func<Task<T>> action, CancellationToken cancellation)
    {
        await _turn.WaitAsync(cancellation);
        try
        {
            return await Task.Run(action, cancellation);
        }
        finally
        {
            _turn.Release();
        }
    }
}

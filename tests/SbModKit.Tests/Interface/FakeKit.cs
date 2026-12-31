using SbModKit.App.Services;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Knowledge;
using SbModKit.Merge;
using SbModKit.Workspace;

namespace SbModKit.Tests.Interface;

/// <summary>O kit das telas sem o jogo: devolve o que o teste preparou e anota o que foi pedido.</summary>
internal class FakeKit : IModKit
{
    public virtual string GameFolder => "/jogo";

    public DateTimeOffset GameDate => Samples.Build.CompiledAt;

    public string OutputFolder { get; private set; } = "/saida";

    private static readonly Lazy<KnowledgeBase> Known = new(() => KnowledgeBase.Load());

    public KnowledgeBase Knowledge => Known.Value;

    public Task ChangeOutputFolderAsync(string folder, CancellationToken cancellation)
    {
        // Como o workspace: nunca dentro da pasta do jogo.
        if (folder.StartsWith("/jogo", StringComparison.Ordinal)) throw new WorkspaceException($"\"{folder}\" fica dentro da pasta do jogo. Escolha uma pasta fora dela para os pacotes.");
        OutputFolder = folder;
        return Task.CompletedTask;
    }

    public string? DownloadsFolder { get; set; } = "/baixados";

    public List<Download> Downloads { get; } = [];

    /// <summary>O que há na pasta de downloads e não é um arquivo compactado.</summary>
    public List<string> Ignored { get; } = [];

    /// <summary>Se cada leitura dos downloads pedida lê de novo também a pasta do jogo.</summary>
    public List<bool> DownloadScans { get; } = [];

    public Task ChangeDownloadsFolderAsync(string folder, CancellationToken cancellation)
    {
        DownloadsFolder = folder;
        return Task.CompletedTask;
    }

    public virtual Task<DownloadReport> FindDownloadsAsync(bool refresh, CancellationToken cancellation)
    {
        DownloadScans.Add(refresh);
        CountReread(refresh);
        return Task.FromResult(new DownloadReport(DownloadsFolder!, DownloadReport.Compare(Downloads, Samples.Inventory([.. Mods])), [.. Ignored]));
    }

    public List<ModPackage> Mods { get; } = [];

    /// <summary>Os nomes que o usuário deu, pelo nome do arquivo.</summary>
    public Dictionary<string, string> Given { get; } = new(StringComparer.OrdinalIgnoreCase);

    public virtual ModNames Names => new(Mods, new GivenNames(Given));

    public virtual Task RenameAsync(string file, string? name, CancellationToken cancellation)
    {
        // Como o workspace: um nome longo demais é recusado.
        if (name?.Length > GivenNameStore.MaxLength) throw new WorkspaceException("O nome é longo demais.");
        if (GivenNameStore.Clean(name) is { } given) Given[file] = given;
        else Given.Remove(file);
        var named = new GivenNames(Given).ApplyTo(Mods);
        Mods.Clear();
        Mods.AddRange(named);
        return Task.CompletedTask;
    }

    /// <summary>Sem um disco, nenhuma pasta muda junto; no <see cref="DiskKit"/>, sim.</summary>
    /// <summary>Muda quando algo é feito fora da janela.</summary>
    public string Mark { get; set; } = "";

    public Task<string> MarkAsync() => Task.FromResult(Mark);

    public virtual Task<SwitchPreview?> PlanRenameAsync(string file, string? name, CancellationToken cancellation) => Task.FromResult<SwitchPreview?>(null);

    public virtual Task<SwitchPreview> PlanFoldersAsync(CancellationToken cancellation) => throw new NotSupportedException();

    public Dictionary<string, GroupedDiff> Diffs { get; } = [];

    public List<ScanWarning> Warnings { get; } = [];

    public ConflictReport? Shared { get; set; }

    /// <summary>O que cada pedido de merge devolve.</summary>
    public Func<MergeRequest, MergePlan>? Plan { get; set; }

    public List<GeneratedPackage> Packages { get; } = [];

    public List<(string Path, InstallRecord Record)> Installations { get; } = [];

    /// <summary>Decide o que sai junto; por padrão, nada.</summary>
    public Func<IReadOnlyCollection<Change>, IReadOnlyCollection<Change>, IReadOnlyList<Dependent>> Dependents { get; set; } = (_, _) => [];

    public List<(ModPackage Mod, EditRequest Request, string Name)> Edits { get; } = [];

    public List<(MergePlan Plan, IReadOnlyDictionary<string, Choice> Choices, string Name)> Merges { get; } = [];

    public List<IReadOnlyList<ModPackage>> InstallPlans { get; } = [];

    /// <summary>O método de cada plano de instalação pedido.</summary>
    public List<DisableMethod> InstallMethods { get; } = [];

    public List<InstallPlan> Installed { get; } = [];

    public List<string> RolledBack { get; } = [];

    /// <summary>A pasta do pacote que o plano de desfazer diz que a pasta de saída guarda; nula se não guarda.</summary>
    public string? PackageFolder { get; set; }

    /// <summary>Se cada plano de desfazer pedido apaga o pacote da pasta de saída.</summary>
    public List<bool> RollbackDeletes { get; } = [];

    /// <summary>A pasta da cópia em cada plano de desfazer pedido.</summary>
    public List<string?> RollbackBackups { get; } = [];

    /// <summary>Os arquivos da cópia instalada que, segundo o plano de desfazer, não existem em outro lugar.</summary>
    public List<string> Unique { get; } = [];

    /// <summary>Os arquivos da versão anterior que, segundo o plano de desfazer, não voltam.</summary>
    public List<string> Missing { get; } = [];

    /// <summary>
    /// Uma versão anterior do pacote está instalada, e a instalação a tira. O valor diz onde fica um arquivo igual a
    /// ela, ou é vazio se não fica nenhum; nulo se não há versão anterior.
    /// </summary>
    public string? Previous { get; set; }

    /// <summary>A pasta para a versão anterior em cada plano de instalação pedido.</summary>
    public List<string?> InstallBackups { get; } = [];

    /// <summary>O que desfazer devolve.</summary>
    public RollbackResult RollbackResult { get; set; } = new([], []);

    public int Scans { get; private set; }

    /// <summary>Quantas leituras foram pedidas com a pasta do jogo lida de novo.</summary>
    public int Rereads { get; private set; }

    /// <summary>Quantas vezes os perfis foram lidos. Cada leitura planeja uma troca para cada um.</summary>
    public int ProfileReads { get; protected set; }

    protected void CountReread(bool refresh) => Rereads += refresh ? 1 : 0;

    public RebasePlan? Rebase { get; set; }

    public ModPackage? Loose { get; set; }

    /// <summary>Faz uma operação demorar até o teste deixar.</summary>
    public TaskCompletionSource? Gate { get; set; }

    public virtual async Task<Inventory> ScanAsync(bool refresh, CancellationToken cancellation)
    {
        Scans++;
        CountReread(refresh);
        if (Gate is not null) await Gate.Task.WaitAsync(cancellation);
        return new Inventory(new GameLayout("/jogo"), Samples.Build, [.. Mods], [.. Warnings]);
    }

    public Task<ModPackage> OpenAsync(string path, CancellationToken cancellation) =>
        Loose is null ? throw new WorkspaceException($"Não achei nenhum mod em \"{path}\".") : Task.FromResult(Loose);

    public Task<GroupedDiff> DiffAsync(ModPackage mod, CancellationToken cancellation) => Task.FromResult(Compare?.Invoke(mod) ?? (Diffs.TryGetValue(mod.Id, out var diff) ? diff : Samples.Diff(mod)));

    /// <summary>Faz o diff na hora, como o programa, com os textos no idioma em uso; nulo, ou nulo para um mod, para valer <see cref="Diffs"/>.</summary>
    public Func<ModPackage, GroupedDiff?>? Compare { get; set; }

    public IReadOnlyList<Dependent> FindDependents(IReadOnlyCollection<Change> accepted, IReadOnlyCollection<Change> rejected) => Dependents(accepted, rejected);

    /// <summary>Pacotes que já estão na pasta de saída e não são o que se vai gerar, pelo nome.</summary>
    public Dictionary<string, PackageClash> Clashes { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Se cada pacote gerado foi gravado por cima de outro.</summary>
    public List<bool> Replaced { get; } = [];

    public PackageClash? FindPackageClash(string name, PackageKind kind, IReadOnlyCollection<string> inputs) => Clashes.GetValueOrDefault(name);

    public Task<PendingPackage> EditAsync(ModPackage mod, EditRequest request, string name, bool replace, CancellationToken cancellation)
    {
        Edits.Add((mod, request, name));
        Replaced.Add(replace);
        return Task.FromResult(Hold(Built(name, PackageKind.Edit, mod.Id), $"{OutputFolder}/{name}", replace));
    }

    public Task<ConflictReport> FindSharedAsync(CancellationToken cancellation) => Task.FromResult(Shared ?? new ConflictReport([], []));

    /// <summary>Segura a comparação até ser liberada ou cancelada; nulo se ela termina na hora.</summary>
    public TaskCompletionSource? PlanGate { get; set; }

    public async Task<MergePlan> PlanMergeAsync(MergeRequest request, CancellationToken cancellation)
    {
        if (PlanGate is not null) await PlanGate.Task.WaitAsync(cancellation);
        return Plan!(request);
    }

    public Task<MergePlan> ReplanMergeAsync(MergePlan plan, IReadOnlyCollection<string> ignoreSuspect, bool keepBrokenJson, CancellationToken cancellation) =>
        Task.FromResult(Plan!(plan.Request with { IgnoreSuspect = ignoreSuspect, KeepBrokenJson = keepBrokenJson }));

    /// <summary>Os pacotes gerados que ainda esperam a confirmação da instalação.</summary>
    public List<PendingPackage> Pending { get; } = [];

    /// <summary>Por que não dá para planejar uma instalação; nulo se dá.</summary>
    public string? InstallProblem { get; set; }

    /// <summary>Os pacotes gerados que foram para a pasta de saída, pelo caminho.</summary>
    public List<string> Published { get; } = [];

    public virtual Task<(FinishedMerge Merge, PendingPackage Package)> MergeAsync(MergePlan plan, IReadOnlyDictionary<string, Choice> choices, string name, bool replace, CancellationToken cancellation)
    {
        Merges.Add((plan, choices, name));
        Replaced.Add(replace);
        var finished = new FinishedMerge { Plan = plan, Accepted = plan.Outcome.Accepted, Dependents = [], Decisions = [] };
        return Task.FromResult((finished, Hold(Built(name, PackageKind.Merge, [.. plan.Request.Mods.Select(m => m.Id)]), $"{OutputFolder}/{name}", replace)));
    }

    public Task<IReadOnlyList<GeneratedPackage>> FindPackagesAsync(CancellationToken cancellation) => Task.FromResult<IReadOnlyList<GeneratedPackage>>([.. Packages]);

    public Task<RebasePlan> PlanRebaseAsync(string package, CancellationToken cancellation) => Task.FromResult(Rebase!);

    public Task<PendingPackage> BuildEditAsync(EditPlan plan, string name, bool replace, CancellationToken cancellation)
    {
        Replaced.Add(replace);
        return Task.FromResult(Hold(Built(name, PackageKind.Edit, plan.Mod.Id), $"{OutputFolder}/{name}", replace));
    }

    public virtual Task<InstallPreview> PlanInstallAsync(string package, IReadOnlyList<ModPackage> alsoDisable, DisableMethod method, string? backupFolder, CancellationToken cancellation)
    {
        // Como o workspace: nunca dentro da pasta do jogo.
        if (backupFolder?.StartsWith("/jogo", StringComparison.Ordinal) == true) throw new InstallException($"\"{backupFolder}\" fica dentro da pasta do jogo. Escolha uma pasta fora dela para a cópia.");
        if (InstallProblem is not null) throw new InstallException(InstallProblem);
        InstallPlans.Add(alsoDisable);
        InstallMethods.Add(method);
        InstallBackups.Add(backupFolder);
        var name = Path.GetFileName(package);
        var manifest = Samples.Manifest(name, PackageKind.Merge, Samples.Build);
        var plan = Samples.InstallPlan(name, method, [.. Leaving, .. alsoDisable]);
        if (Previous is not null)
        {
            // Como no Installer: a versão anterior vai para a pasta escolhida, se houver, e é apagada de ~mods.
            var old = $"/jogo/SB/Content/Paks/~mods/{name}/{name}.utoc";
            var backup = backupFolder is null ? null : $"{backupFolder}/{name}";
            var kept = backup is null ? Previous : $"{backup}/{name}.utoc";
            List<InstallStep> previous = backup is null ? [] : [new InstallStep(StepKind.Copy, name, old, kept, "antiga")];
            previous.Add(new InstallStep(StepKind.Delete, name, old, kept, "antiga"));
            plan = plan with
            {
                Steps = [.. plan.Steps.Where(s => s.Kind != StepKind.Copy), .. previous, .. plan.Steps.Where(s => s.Kind == StepKind.Copy)],
                UniqueFiles = backup is null && Previous.Length == 0 ? [old] : [],
                BackupFolder = backupFolder,
                BackupDirectory = backup,
            };
        }
        return Task.FromResult(new InstallPreview
        {
            Plan = plan,
            Manifest = manifest,
            Overlapping = [.. Overlapping.Where(m => !alsoDisable.Contains(m))],
            NotInstalled = [],
        });
    }

    public virtual Task<InstallPreview> PlanInstallAsync(PendingPackage package, IReadOnlyList<ModPackage> alsoDisable, DisableMethod method, string? backupFolder, CancellationToken cancellation) =>
        PlanInstallAsync(package.Destination, alsoDisable, method, backupFolder, cancellation);

    public virtual Task<DownloadPreview> PlanDownloadAsync(string archive, IReadOnlyCollection<string> mods, IReadOnlyList<ModPackage> alsoDisable, DisableMethod method, CancellationToken cancellation) => throw new NotSupportedException();

    /// <summary>Mods que a instalação tira por serem as entradas do pacote.</summary>
    public List<ModPackage> Leaving { get; } = [];

    /// <summary>Mods que disputariam arquivos com o pacote.</summary>
    public List<ModPackage> Overlapping { get; } = [];

    public virtual Task<IReadOnlyList<(string Path, InstallRecord Record)>> FindInstallationsAsync(CancellationToken cancellation) =>
        Task.FromResult<IReadOnlyList<(string Path, InstallRecord Record)>>([.. Installations]);

    /// <summary>Como o instalador, mas pela lista de mods, porque aqui não há disco. O de verdade está no <see cref="DiskKit"/>.</summary>
    public virtual Task<IReadOnlyList<UndoOutlook>> ForeseeUndoAsync(IReadOnlyList<InstallRecord> records, CancellationToken cancellation) =>
        Task.FromResult<IReadOnlyList<UndoOutlook>>([.. records.Select(Foresee)]);

    private UndoOutlook Foresee(InstallRecord record)
    {
        var parts = record.Steps.Where(s => s.Kind == StepKind.Copy).ToLookup(s => s.Mod, s => s.Target);
        var off = parts.Where(p => record.FinishedAt is not null && Mods.Any(m => !m.Enabled && m.Name == Path.GetFileName(p.Key)) && !Mods.Any(m => m.Enabled && m.Files.Intersect(p).Any())).Select(p => p.Key).ToHashSet();
        if (off.Count > 0) return new UndoOutlook { Off = off };
        var previous = record.Steps.Where(s => s.Kind == StepKind.Delete).ToList();
        return new UndoOutlook
        {
            Leaving = parts.Where(p => Mods.Any(m => m.Enabled && m.Files.Intersect(p).Any())).Select(p => p.Key).ToHashSet(),
            Returning = record.Disabled.Where(id => Mods.Any(m => !m.Enabled && m.Name == Path.GetFileName(id))).ToHashSet(),
            Previous = previous.Count == 0 ? PreviousVersion.None : previous.All(s => s.Target.Length > 0) ? PreviousVersion.Returns : PreviousVersion.Missing,
        };
    }

    public virtual Task<InstallPlan> PlanRollbackAsync(string record, bool deletePackage, string? backupFolder, CancellationToken cancellation)
    {
        // Como o workspace: nunca dentro da pasta do jogo.
        if (backupFolder?.StartsWith("/jogo", StringComparison.Ordinal) == true) throw new InstallException($"\"{backupFolder}\" fica dentro da pasta do jogo. Escolha uma pasta fora dela para a cópia.");
        RollbackDeletes.Add(deletePackage);
        RollbackBackups.Add(backupFolder);
        var installation = Installations.Single(i => i.Path == record).Record;
        return Task.FromResult(new InstallPlan
        {
            Package = installation.Package,
            // Como no Installer: o pacote é apagado de ~mods, porque a pasta de saída guarda os mesmos arquivos.
            Steps =
            [
                .. installation.Steps.Select(s => s with
                {
                    Kind = s.Kind switch
                    {
                        StepKind.Compress => StepKind.Extract,
                        StepKind.Copy => StepKind.Delete,
                        var kind => kind,
                    },
                    Source = s.Target,
                    Target = s.Source,
                }),
            ],
            Disabled = [installation.Package],
            // Como no Installer: ao desfazer, o pacote vai para ~mods_disabled, qualquer que seja o método.
            Method = DisableMethod.Move,
            EmptyFolders = installation.CreatedFolders ?? [],
            IsUndo = true,
            PackageFolder = PackageFolder,
            PackageFiles = deletePackage ? [$"{PackageFolder}/{installation.Package}.utoc", $"{PackageFolder}/manifest.json"] : [],
            UniqueFiles = backupFolder is null ? [.. Unique] : [],
            MissingFiles = [.. Missing],
            BackupFolder = backupFolder,
            BackupDirectory = backupFolder is null ? null : $"{backupFolder}/{installation.Package}",
        });
    }

    public virtual async Task InstallAsync(InstallPlan confirmed)
    {
        if (Gate is not null) await Gate.Task;
        Installed.Add(confirmed);
    }

    public virtual async Task InstallAsync(PendingPackage package, InstallPlan confirmed)
    {
        await InstallAsync(confirmed);
        Published.Add(package.Destination);
    }

    public virtual Task<RollbackResult> RollbackAsync(string record, InstallPlan confirmed)
    {
        RolledBack.Add(record);
        return Task.FromResult(RollbackResult);
    }

    /// <summary>O que a tela de perfis mostra; as operações sobre eles ficam no <see cref="DiskKit"/>.</summary>
    public ProfileOverview Profiles => new([], Mods.Count(m => m.IsMergeable && m.Enabled), null, [], null) { ModsTotal = Mods.Count(m => m.IsMergeable) };

    public virtual Task<ProfileOverview> FindProfilesAsync(bool refresh, CancellationToken cancellation)
    {
        CountReread(refresh);
        ProfileReads++;
        return Task.FromResult(Profiles);
    }

    public virtual string? FindProfileName(string name) => Profiles.Profiles.FirstOrDefault(p => p.Profile.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase))?.Profile.Name;

    public virtual Task<ModProfile> SaveProfileAsync(string name, bool replace, CancellationToken cancellation) => throw new NotSupportedException();

    public virtual Task RenameProfileAsync(string name, string newName, CancellationToken cancellation) => throw new NotSupportedException();

    public virtual Task DeleteProfileAsync(string name, CancellationToken cancellation) => throw new NotSupportedException();

    public virtual Task<SwitchPreview> PlanSwitchAsync(string profile, bool searchDownloads, CancellationToken cancellation) => throw new NotSupportedException();

    public virtual Task<SwitchPreview> PlanToggleAsync(ModPackage mod, bool isOn, CancellationToken cancellation) => throw new NotSupportedException();

    public virtual Task<SwitchPreview> PlanUnmergeAsync(ModPackage package, CancellationToken cancellation) => throw new NotSupportedException();

    public virtual Task<DeletePreview> PlanDeleteAsync(ModPackage mod, string? backupFolder, CancellationToken cancellation) => throw new NotSupportedException();

    public virtual Task<IReadOnlyList<string>> DeleteAsync(DeletePlan confirmed) => throw new NotSupportedException();

    public virtual Task<SwitchPreview> PlanSwitchBackAsync(CancellationToken cancellation) => throw new NotSupportedException();

    public virtual Task SwitchAsync(SwitchPreview confirmed) => throw new NotSupportedException();

    /// <param name="work">A pasta temporária do pacote; nula se ele não está num disco.</param>
    protected PendingPackage Hold(BuiltPackage built, string destination, bool replaces, IDisposable? work = null, string? title = null)
    {
        PendingPackage? package = null;
        package = new PendingPackage(built, destination, replaces, new Discard(() =>
        {
            Pending.Remove(package!);
            work?.Dispose();
        })) { Title = title };
        Pending.Add(package);
        return package;
    }

    private sealed class Discard(Action action) : IDisposable
    {
        public void Dispose() => action();
    }

    private static BuiltPackage Built(string name, PackageKind kind, params string[] mods) =>
        new($"/saida/{name}", [$"/saida/{name}/{name}.utoc"], Samples.Manifest(name, kind, Samples.Build, mods));
}

/// <summary>O sistema sem janelas: as escolhas de arquivo vêm do teste.</summary>
internal sealed class FakePlatform(Func<string?, IModKit> open) : IPlatform
{
    public List<string?> Opened { get; } = [];

    /// <summary>Os idiomas de verdade, sem nenhum escolhido. A escolha só pode ser guardada se o teste disser onde.</summary>
    public LanguageSetting Languages { get; init; } = LanguageSetting.Load(Localization.LanguageCollection.All, null, () => throw new WorkspaceException("Este teste não diz onde guardar o idioma."));

    public List<string> Saved { get; } = [];

    public List<Exception> Logged { get; } = [];

    public List<string> Shown { get; } = [];

    public string? PickedFolder { get; set; }

    public string? PickedMod { get; set; }

    public Task<IModKit> OpenGameAsync(string? folder, IProgress<string> progress, CancellationToken cancellation)
    {
        Opened.Add(folder);
        progress.Report("Lendo o jogo…");
        return Task.FromResult(open(folder));
    }

    public bool IsGameRunning { get; set; }

    /// <summary>A resposta que ainda não chegou; nula para responder na hora.</summary>
    public Task<bool>? Running { get; set; }

    /// <summary>O que acontece na pasta do jogo depois do plano e antes da mudança.</summary>
    public Action? WhenAsked { get; set; }

    public Task<bool> IsGameRunningAsync()
    {
        WhenAsked?.Invoke();
        return Running ?? Task.FromResult(IsGameRunning);
    }

    /// <summary>Os arquivos abertos para iniciar o jogo.</summary>
    public List<string> Started { get; } = [];

    /// <summary>Por que o jogo não abre; nulo se abre.</summary>
    public Exception? StartError { get; set; }

    public Task StartGameAsync(string file)
    {
        if (StartError is not null) throw StartError;
        Started.Add(file);
        return Task.CompletedTask;
    }

    public string? Launcher { get; set; }

    public string? PickedLauncher { get; set; }

    public Task<string?> PickLauncherAsync(string folder) => Task.FromResult(PickedLauncher);

    public void SaveGameFolder(string folder) => Saved.Add(folder);

    public List<string> SavedDownloads { get; } = [];

    public void SaveDownloadsFolder(string folder) => SavedDownloads.Add(folder);

    public List<string> SavedOutput { get; } = [];

    public void SaveOutputFolder(string folder) => SavedOutput.Add(folder);

    public DisableMethod DisableMethod { get; set; }

    public Task<string?> PickFolderAsync(string title) => Task.FromResult(PickedFolder);

    public Task<string?> PickModAsync() => Task.FromResult(PickedMod);

    public Task ShowFolderAsync(string folder)
    {
        Shown.Add(folder);
        return Task.CompletedTask;
    }

    public string Log(Exception error)
    {
        Logged.Add(error);
        return "/registro/erros.log";
    }
}

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SbModKit.App.Services;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Merge;
using SbModKit.Workspace;

namespace SbModKit.App.ViewModels;

/// <summary>Um pacote gerado pelo programa, com a instalação dele, se há uma, ou um arquivo baixado que o programa instalou.</summary>
public sealed partial class PackageItem : ObservableObject
{
    private readonly IShell _shell;
    private readonly IModKit _kit;
    private readonly GeneratedPackage? _ready;
    private readonly GeneratedPackage? _installed;
    private readonly InstallationItem? _installation;

    /// <summary>O que há dele na instalação do jogo, ligado ou não.</summary>
    private readonly IReadOnlyList<ModPackage> _found;

    /// <param name="ready">A cópia na pasta de saída; nula se não há.</param>
    /// <param name="installed">A cópia em <c>~mods</c>; nula se não há.</param>
    /// <param name="installations">As instalações dele que ainda podem ser desfeitas, da mais nova para a mais antiga.</param>
    /// <param name="mods">Os mods da instalação.</param>
    public PackageItem(IShell shell, IModKit kit, GeneratedPackage? ready, GeneratedPackage? installed, IReadOnlyList<InstallationItem> installations, IReadOnlyList<ModPackage> mods)
    {
        _shell = shell;
        _kit = kit;
        _ready = ready;
        _installed = installed;
        _installation = installations.FirstOrDefault();
        Older = [.. installations.Skip(1)];
        _found = [.. FindIn(mods)];
    }

    /// <summary>A cópia mais nova; nula num download, e num pacote de que só sobrou o registro da instalação.</summary>
    private GeneratedPackage? Latest => LatestOf(_ready, _installed);

    internal static GeneratedPackage? LatestOf(GeneratedPackage? ready, GeneratedPackage? installed) => ready is null || installed?.Manifest.CreatedAt > ready.Manifest.CreatedAt ? installed : ready;

    private BuildManifest? Manifest => Latest?.Manifest;

    /// <summary>Há uma pasta com o pacote e o manifesto dele, e não só um registro.</summary>
    public bool HasFolder => Latest is not null;

    private bool IsDownload => _installation?.IsDownload == true;

    /// <summary>O nome dos arquivos dele, que identifica o pacote ao gerar de novo e ao instalar, ou o do arquivo baixado.</summary>
    private string File => Manifest?.Package ?? _installation!.File;

    /// <summary>O nome que o usuário deu ou, sem ele, o do arquivo.</summary>
    public string Name => IsDownload ? File : _kit.Names.OfPackage(File);

    /// <summary>O nome do arquivo, embaixo do outro; nulo se o de cima já é ele.</summary>
    public string? FileName => Name == File ? null : File;

    /// <summary>De que mods ele é feito, ou quais vieram no download; nulo se só há o registro de um pacote.</summary>
    public string? Contents
    {
        get
        {
            if (Manifest is { } manifest)
            {
                var inputs = string.Join(", ", _kit.Names.ListOf(manifest.Inputs.Select(i => i.Mod)));
                return manifest.Kind == PackageKind.Edit ? Tr($"Edited version of {inputs}") : Tr($"Merge of {inputs}");
            }
            if (!IsDownload) return null;
            var mods = _kit.Names.ListOf(_installation!.Mods).ToList();
            return mods.Count == 0 || mods is [var only] && only == Name ? Tr("Downloaded mod") : Plural(mods.Count, "Downloaded mod: {1}", "Downloaded mods: {1}", string.Join(", ", mods));
        }
    }

    /// <summary>Quando foi feito e instalado, e o que a instalação tirou.</summary>
    public string Dates => string.Join(" · ", new[]
    {
        Manifest is { } manifest ? Tr($"made on {manifest.CreatedAt.ToLocalTime():g}") : null,
        _installation is not null ? IsInPlaceOfInputs ? Plural(Manifest!.Inputs.Count, "{1}, in its place", "{1}, in their place", _installation.Done) : _installation.WithLeft(_installation.Done)
            : _installed is not null ? Tr("no record of the installation") : null,
    }.OfType<string>());

    /// <summary>A instalação tirou justamente os mods de que ele é feito, que o cartão já lista.</summary>
    private bool IsInPlaceOfInputs => Manifest is not null && !_installation!.IsInterrupted && Manifest.Inputs.Select(i => i.Mod).ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(_installation.Disabled);

    /// <summary>A última vez em que ele foi feito ou instalado.</summary>
    public DateTimeOffset ChangedAt => new[] { _ready?.Manifest.CreatedAt, _installed?.Manifest.CreatedAt, _installation?.StartedAt }.Max()!.Value;

    public string State => this switch
    {
        { _installation.IsInterrupted: true } => Tr("Installation interrupted"),
        { _installed: not null } => HasNews ? Tr("Installed, and there's a newer version to install") : Tr("Installed##package"),
        _ when _found.Any(m => m.Enabled) => Tr("Installed##package"),
        _ when _found.Count > 0 => Tr("Off##package"),
        { _installation: not null } => Tr("No longer in the game"),
        _ => Tr("Not installed##package"),
    };

    private bool HasNews => _ready is not null && !Outputs(_ready).SetEquals(_installed is null ? [] : Outputs(_installed)) && _ready == Latest;

    /// <summary>Foi feito para outra versão do jogo e precisa ser refeito.</summary>
    public bool IsOutdated => Latest is { IsCurrent: false };

    public string? OutdatedText => IsOutdated ? Tr($"Made for the game version from {Manifest!.Game.CompiledAt:d}. Rebuild it for the current one.") : null;

    public bool CanInstall => HasNews && !IsOutdated;

    public bool CanUndo => _installation is not null;

    /// <summary>As instalações anteriores à última, que também podem ser desfeitas.</summary>
    public IReadOnlyList<InstallationItem> Older { get; }

    private static HashSet<string> Outputs(GeneratedPackage package) => [.. package.Manifest.Outputs.Select(o => o.Sha256)];

    [RelayCommand]
    private Task InstallAsync() => _shell.InstallAsync(_ready!.Directory);

    [RelayCommand]
    private Task ShowFolderAsync() => _shell.ShowFolderAsync(Latest!.Directory);

    [RelayCommand]
    private Task UndoAsync() => _installation!.UndoCommand.ExecuteAsync(null);

    /// <summary>
    /// Abre-o na tela Mods; de um download com vários mods, o primeiro da lista. Um pacote que não está no jogo entra na
    /// lista de lá como um mod aberto de um arquivo.
    /// </summary>
    [RelayCommand]
    private async Task ShowModAsync()
    {
        ModPackage? mod = null;
        if (!await _shell.RunAsync(Tr("Looking for the mod…"), async cancellation => mod = await FindModAsync(cancellation))) return;
        if (mod is null) _shell.Tell(Tr($"Couldn't find any mod from this installation of {Name} in the game."));
        else await _shell.ShowModAsync(mod);
    }

    private async Task<ModPackage?> FindModAsync(CancellationToken cancellation)
    {
        if (FindIn((await _kit.ScanAsync(false, cancellation)).Mods).FirstOrDefault() is { } known) return known;
        if (_installed is not null || _installation is not null)
        {
            // A pasta pode ter mudado fora do programa depois da última leitura. A tela Mods também precisa ler de novo.
            if (FindIn((await _kit.ScanAsync(true, cancellation)).Mods).FirstOrDefault() is { } moved)
            {
                _shell.Refresh();
                return moved;
            }
        }
        return Latest is null ? null : await _kit.OpenAsync(Latest.Directory, cancellation);
    }

    private IEnumerable<ModPackage> FindIn(IReadOnlyList<ModPackage> mods) => IsDownload
        ? _installation!.FindIn(mods)
        : mods.Where(m => m.IsMergeable && m.Name.Equals(File, StringComparison.OrdinalIgnoreCase)).OrderByDescending(m => m.Folder == _installed?.Directory).ThenByDescending(m => m.Enabled);

    /// <summary>Uma edição é refeita direto; um merge passa pela revisão, porque pode ter conflitos novos.</summary>
    [RelayCommand]
    private Task RebaseAsync() => _shell.RunAsync(Tr("Rebuilding the package for the current version of the game…"), async cancellation =>
    {
        var plan = await _kit.PlanRebaseAsync(Latest!.Directory, cancellation);
        var notes = plan.Notes.ToList();
        if (plan.Reverted.Count > 0) notes.Insert(0, Plural(plan.Reverted.Count, "{0} change was left out because it would only undo the game's update.", "{0} changes were left out because they would only undo the game's update."));
        if (plan.Merge is { } merge)
        {
            _shell.ReviewMerge(merge, plan.Choices, File);
            _shell.Tell(string.Join(' ', [Tr("Review the new merge, then build the package."), .. notes]));
            return;
        }
        // Refazer é gerar de novo este mesmo pacote, ainda que o mod dele tenha mudado de nome. Uma cópia que o usuário
        // guardou com o mesmo nome fica: sem o pedido dele, a geração recusa e diz por quê.
        var isBackup = _kit.FindPackageClash(File, PackageKind.Edit, [plan.Edit!.Mod.Id])?.SavedAt is not null;
        if (plan.Edit.FixedCells.Count > 0) notes.Add(Plural(plan.Edit.FixedCells.Count, "{0} malformed cell in the mod came out repaired.", "{0} malformed cells in the mod came out repaired."));
        await _shell.InstallAsync(await _kit.BuildEditAsync(plan.Edit!, File, replace: !isBackup, cancellation), notes);
    });
}

/// <summary>Uma instalação feita pelo programa que ainda pode ser desfeita.</summary>
public sealed partial class InstallationItem(IShell shell, IModKit kit, string path, InstallRecord record) : ObservableObject
{
    /// <summary>O nome dos arquivos do pacote, ou o do arquivo baixado.</summary>
    internal string File => record.Package;

    internal bool IsDownload => record.Archive is not null;

    internal bool IsInterrupted => record.FinishedAt is null;

    internal DateTimeOffset StartedAt => record.StartedAt;

    internal IReadOnlyList<string> Disabled => record.Disabled;

    private IEnumerable<InstallStep> Copies => record.Steps.Where(s => s.Kind == StepKind.Copy);

    /// <summary>Os mods que ela pôs no jogo.</summary>
    internal IEnumerable<string> Mods => Copies.Select(s => s.Mod).Distinct();

    internal string Done => IsInterrupted ? Tr($"the installation started on {record.StartedAt.ToLocalTime():g}") : Tr($"installed on {record.StartedAt.ToLocalTime():g}");

    /// <summary>
    /// Junta ao texto o que ela tirou. Um mod com o mesmo arquivo de um dos que entraram é outra versão dele, e teria o mesmo
    /// nome.
    /// </summary>
    internal string WithLeft(string text)
    {
        var files = Mods.Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var others = record.Disabled.Where(id => !files.Contains(Path.GetFileName(id))).ToList();
        if (others.Count < record.Disabled.Count) text = Tr($"{text}, in place of another version");
        return others.Count == 0 ? text : Tr($"{text} · took out {string.Join(", ", kit.Names.ListOf(others))}");
    }

    /// <summary>Quando ela não é a última do pacote.</summary>
    public string Text => WithLeft(IsInterrupted
        ? Tr($"Before that, the installation started on {record.StartedAt.ToLocalTime():g} and was interrupted")
        : Tr($"Before that, installed on {record.StartedAt.ToLocalTime():g}"));

    [RelayCommand]
    private Task UndoAsync() => shell.RollbackAsync(path);

    /// <summary>O que ela pôs no jogo, onde quer que esteja agora.</summary>
    internal IEnumerable<ModPackage> FindIn(IReadOnlyList<ModPackage> mods)
    {
        var files = Copies.Select(s => s.Target).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var inPlace = mods.Where(m => m.Files.Any(files.Contains)).ToList();
        if (inPlace.Count > 0) return inPlace;
        // Desligado ou renomeado depois, o mod está em outra pasta, e os arquivos dele continuam com o mesmo nome.
        var names = files.Where(f => Path.GetExtension(f).ToLowerInvariant() is ".pak" or ".ucas" or ".utoc").Select(Path.GetFileNameWithoutExtension).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return mods.Where(m => names.Contains(m.Name)).OrderByDescending(m => m.Enabled);
    }
}

/// <summary>Os pacotes gerados e o que o programa instalou, numa lista só.</summary>
public sealed partial class PackagesViewModel(IShell shell, IModKit kit) : PageViewModel(shell, kit)
{
    public override string Title => Tr("Packages");

    public ObservableCollection<PackageItem> Packages { get; } = [];

    public string FolderText => Tr($"The packages you build are in {Kit.OutputFolder}. None of them goes into the game until you see what changes and confirm.");

    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    /// <summary>A lista deve voltar ao alto, onde está o que mudou por último.</summary>
    public event Action? NewestWanted;

    /// <summary>Mostra o pacote que acabou de ser instalado, ainda que a lista estivesse rolada.</summary>
    public void ShowNewest() => NewestWanted?.Invoke();

    [RelayCommand]
    private Task ShowFolderAsync()
    {
        Directory.CreateDirectory(Kit.OutputFolder);
        return Shell.ShowFolderAsync(Kit.OutputFolder);
    }

    [RelayCommand]
    private Task ChangeFolderAsync() => Shell.ChangeOutputFolderAsync();

    /// <summary>Quantos pacotes a tela diz que é preciso refazer: os que, na cópia mais nova, são de outra versão do jogo.</summary>
    public static int CountOutdated(IReadOnlyList<GeneratedPackage> packages) => packages.GroupBy(p => p.Manifest.Package, StringComparer.OrdinalIgnoreCase)
        .Count(g => PackageItem.LatestOf(g.FirstOrDefault(p => !p.IsInstalled), g.FirstOrDefault(p => p.IsInstalled)) is { IsCurrent: false });

    /// <summary>O que põe um ponto na aba da tela; nulo se nada nela pede atenção.</summary>
    public static string? AttentionOf(int outdated, IEnumerable<InstallRecord> installations)
    {
        var text = new[]
        {
            outdated == 0 ? null : Plural(outdated, "{0} package was made for an earlier version of the game.", "{0} packages were made for an earlier version of the game."),
            installations.Any(r => r is { FinishedAt: null, UndoneAt: null }) ? Tr("An installation stopped halfway.") : null,
        }.OfType<string>().ToList();
        return text.Count == 0 ? null : string.Join(' ', text);
    }

    protected override Task<bool> LoadAsync(bool refresh) => Shell.RunAsync(Tr("Reading the packages…"), async cancellation =>
    {
        var packages = (await Kit.FindPackagesAsync(cancellation)).ToLookup(p => p.Manifest.Package, StringComparer.OrdinalIgnoreCase);
        // Numa instalação já desfeita não há mais nada a fazer. O registro dela continua guardado: é ele que diz onde há cópias.
        var installations = (await Kit.FindInstallationsAsync(cancellation)).Where(i => i.Record.UndoneAt is null).OrderByDescending(i => i.Record.StartedAt).Select(i => new InstallationItem(Shell, Kit, i.Path, i.Record)).ToList();
        var ofPackages = installations.Where(i => !i.IsDownload).ToLookup(i => i.File, StringComparer.OrdinalIgnoreCase);
        var mods = (await Kit.ScanAsync(refresh, cancellation)).Mods;
        var items = packages.Select(g => g.Key).Union(ofPackages.Select(g => g.Key), StringComparer.OrdinalIgnoreCase)
            .Select(file => new PackageItem(Shell, Kit, packages[file].FirstOrDefault(p => !p.IsInstalled), packages[file].FirstOrDefault(p => p.IsInstalled), [.. ofPackages[file]], mods))
            .Concat(installations.Where(i => i.IsDownload).Select(i => new PackageItem(Shell, Kit, null, null, [i], mods)))
            .OrderByDescending(i => i.ChangedAt).ToList();
        Packages.Clear();
        foreach (var item in items) Packages.Add(item);
        IsEmpty = Packages.Count == 0;
        // A pasta pode ter mudado desde a última leitura.
        OnPropertyChanged(nameof(FolderText));
    });
}

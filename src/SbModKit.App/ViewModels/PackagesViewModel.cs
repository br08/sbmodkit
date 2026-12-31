using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SbModKit.App.Services;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Merge;
using SbModKit.Workspace;

namespace SbModKit.App.ViewModels;

/// <summary>Um número do pacote, em destaque, com o que ele conta.</summary>
/// <param name="IsMain">É o que o pacote traz, e sai na cor dos títulos.</param>
public sealed record PackageFigure(string Number, string Text, bool IsMain = false);

public enum UndoneKind
{
    Leaves,
    Returns,
    /// <summary>Desfazer não mexe nele: já voltou, não está mais lá para voltar ou foi levado para outro lugar.</summary>
    Stays,
}

/// <summary>Um mod que sai do jogo ou volta a ele ao desfazer uma instalação.</summary>
/// <param name="Text">O que acontece com ele.</param>
public sealed record UndoneMod(string Name, string Text, UndoneKind Kind)
{
    public bool Changes => Kind != UndoneKind.Stays;

    public bool IsBack => Kind == UndoneKind.Returns;
}

/// <summary>Um pacote gerado pelo programa, com a instalação dele, se há uma, ou um arquivo baixado que o programa instalou.</summary>
public sealed partial class PackageItem : ObservableObject
{
    private readonly IShell _shell;
    private readonly IModKit _kit;
    private readonly GeneratedPackage? _ready;
    private readonly GeneratedPackage? _installed;
    private readonly InstallationItem? _installation;

    /// <summary>O que desfazer a última instalação faria; nulo se não há uma.</summary>
    private readonly UndoOutlook? _outlook;

    /// <summary>O que há dele na instalação do jogo, ligado ou não.</summary>
    private readonly IReadOnlyList<ModPackage> _found;

    /// <summary>O que há de cada mod de um download; vazio num pacote, que é um mod só.</summary>
    private readonly IReadOnlyList<InstalledMod> _parts;

    /// <summary>Os mods da última instalação que estão desligados. Com um deles assim, o plano recusa desfazê-la, e nada dela sai do jogo.</summary>
    private readonly IReadOnlyList<string> _off;

    /// <param name="ready">A cópia na pasta de saída; nula se não há.</param>
    /// <param name="installed">A cópia em <c>~mods</c>; nula se não há.</param>
    /// <param name="installations">As instalações dele que ainda podem ser desfeitas, da mais nova para a mais antiga.</param>
    /// <param name="outlook">O que desfazer a mais nova delas faria, segundo o instalador; nulo se não há uma.</param>
    /// <param name="mods">Os mods da instalação.</param>
    public PackageItem(IShell shell, IModKit kit, GeneratedPackage? ready, GeneratedPackage? installed, IReadOnlyList<InstallationItem> installations, UndoOutlook? outlook, IReadOnlyList<ModPackage> mods)
    {
        _shell = shell;
        _kit = kit;
        _ready = ready;
        _installed = installed;
        _installation = installations.FirstOrDefault();
        _outlook = outlook;
        Older = [.. installations.Skip(1)];
        _parts = IsDownload ? _installation!.Find(mods) : [];
        _found = [.. FindIn(mods)];
        _off = _outlook is null ? [] : IsDownload ? [.. _outlook.Off.Select(_kit.Names.Of)] : _outlook.Off.Count > 0 ? [Name] : [];
        if (!IsDownload) Rename = new RenameViewModel(shell, File, Name, kit.Names.GivenTo(File));
        Sources = FindSources(mods);
        Figures = [.. CountFigures()];
        Undone = [.. FindUndone(mods)];
    }

    /// <summary>O que o identifica ao ler a tela de novo.</summary>
    public string Key => IsDownload ? _installation!.RecordPath : File;

    /// <summary>A troca do nome; nula num download, que tem o do arquivo baixado.</summary>
    public RenameViewModel? Rename { get; }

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

    /// <summary>O tipo dele, no desenho da lista.</summary>
    public string Icon => Manifest is { } manifest ? manifest.Kind == PackageKind.Edit ? "EditIcon" : "JoinIcon" : IsDownload ? "DownIcon" : "BoxIcon";

    /// <summary>O que ele é e a última vez em que mudou, numa linha só.</summary>
    public string Line
    {
        get
        {
            var kind = Manifest is { } manifest ? manifest.Kind == PackageKind.Edit ? Tr("Edited version") : Plural(manifest.Inputs.Count, "Merge of {0} mod", "Merge of {0} mods")
                : IsDownload ? Plural(Sources.Count, "Downloaded mod", "Downloaded mods") : Tr("Only the record");
            return $"{kind} · {ChangedAt.ToLocalTime().ToString("g", Language.Current.Culture)}";
        }
    }

    /// <summary>O título da lista de <see cref="Sources"/>.</summary>
    public string SourcesTitle => IsDownload ? Tr("What came in it") : Manifest?.Kind == PackageKind.Edit ? Tr("Edited version of") : Tr("Merge of");

    /// <summary>Os mods de que ele é feito, ou os que vieram no download, como estão agora. Vazia se só há o registro de um pacote.</summary>
    public IReadOnlyList<MergedMod> Sources { get; }

    /// <summary>Quanto ele muda no jogo, pelo manifesto. Vazia num download, que não tem um.</summary>
    public IReadOnlyList<PackageFigure> Figures { get; }

    /// <summary>
    /// O que desfazer a última instalação faria, pelas regras do instalador (<see cref="UndoOutlook"/>). Vazio se ele recusaria. O plano
    /// exato, arquivo por arquivo, continua sendo o da confirmação.
    /// </summary>
    public IReadOnlyList<UndoneMod> Undone { get; }

    public string? UndoNote => !CanUndo ? null
        : _off.Count > 0 ? _parts.Count > 1 ? Plural(_off.Count, "{1} is off. To undo the installation, turn it on first.", "{1} are off. To undo the installation, turn them on first.", ListOf(_off)) : Tr("It's off. To undo the installation, turn it on first.")
        : _outlook!.Refusal ?? _outlook.Previous switch
        {
            PreviousVersion.Returns => Tr("The previous version only comes back if there's still a copy of it."),
            PreviousVersion.Missing => Tr("There's no copy of the previous version to bring back."),
            PreviousVersion.Same => null,
            _ => IsKept ? Tr("The package stays in the packages folder and can be installed again.") : null,
        };

    /// <summary>A pasta dos pacotes guarda a versão que está no jogo, ou a única que há, e ela serve para o jogo de agora.</summary>
    private bool IsKept => _ready is { IsCurrent: true } && (_installed is null || Outputs(_ready).SetEquals(Outputs(_installed)));

    public bool HasUndo => Undone.Count > 0 || UndoNote is not null;

    /// <summary>Há um botão que muda o jogo ou refaz o pacote.</summary>
    public bool HasActions => CanUndo || CanInstall || IsOutdated;

    private IReadOnlyList<MergedMod> FindSources(IReadOnlyList<ModPackage> mods)
    {
        if (Manifest is { } manifest)
        {
            var sources = PackageSource.Find([.. manifest.Inputs.Select(i => new PackageInput(i.Mod, i.Fingerprint, i.Archive))], _found.SelectMany(m => m.Files), mods);
            return MergeDescription.Describe(sources, mods, _kit.Names);
        }
        return [.. _parts.Select(Describe)];

        MergedMod Describe(InstalledMod part)
        {
            if (part.Found is not [var mod, ..]) return new MergedMod(null, _kit.Names.Of(part.Id), null, Tr("no longer in the game"), IsOff: false, null);
            var item = new ModItem(mod);
            return new MergedMod(mod, item.Name, item.FileName, item.State, item.IsOff, null);
        }
    }

    private IEnumerable<PackageFigure> CountFigures()
    {
        if (Latest is not { Manifest: var manifest } latest) yield break;
        // O manifesto não diz o que cada arquivo mudado é: as tabelas do jogo ficam todas numa pasta, e o resto são shows de skill.
        var patched = manifest.Assets.Where(a => a is { Origin: AssetOrigin.Patched, Changes: > 0 }).ToList();
        if (patched.Count > 0)
        {
            var tables = patched.Count(a => a.GamePath.StartsWith(GamePath.TablesFolder, StringComparison.OrdinalIgnoreCase));
            var changes = patched.Sum(a => a.Changes);
            yield return new PackageFigure($"{changes}", (tables, Shows: patched.Count - tables) switch
            {
                (1, 0) => Plural(changes, "change in a table", "changes in a table"),
                (0, 1) => Plural(changes, "change in a skill show", "changes in a skill show"),
                (_, 0) => Tr($"changes in {tables} tables"),
                (0, var shows) => Tr($"changes in {shows} skill shows"),
                (_, var shows) => Tr($"changes in {Plural(tables, "{0} table", "{0} tables")} and {Plural(shows, "{0} skill show", "{0} skill shows")}"),
            }, IsMain: true);
        }
        var copied = manifest.Assets.Where(a => a.Origin != AssetOrigin.Patched).ToList();
        if (copied.Count > 0)
        {
            var isFromOne = copied.SelectMany(a => a.Mods).Distinct(StringComparer.OrdinalIgnoreCase).Count() <= 1;
            yield return new PackageFigure($"{copied.Count}", isFromOne ? Plural(copied.Count, "whole file copied from a mod", "whole files copied from a mod") : Tr("whole files copied from mods"), IsMain: patched.Count == 0);
        }
        if (manifest.Decisions.Count(d => d.Kind == DecisionKind.Stale) is > 0 and var ignored)
        {
            yield return new PackageFigure($"{ignored}", Plural(ignored, "suspicious change ignored", "suspicious changes ignored"));
        }
        yield return new PackageFigure(manifest.Game.CompiledAt.ToString("d", Language.Current.Culture), latest.IsCurrent ? Tr("game version, the current one") : Tr("game version, an earlier one"));
    }

    private IEnumerable<UndoneMod> FindUndone(IReadOnlyList<ModPackage> mods)
    {
        // Com um deles desligado, a instalação não pode ser desfeita, e a confirmação diz por quê.
        if (_installation is null || _outlook is null || _off.Count > 0 || _outlook.Refusal is not null) yield break;
        // O que já não está no jogo não tem de onde sair.
        var installed = IsDownload ? _parts.Select(p => Leave(_kit.Names.Of(p.Id), _outlook.Leaving.Contains(p.Id), p.Found)) : _outlook.Previous switch
        {
            PreviousVersion.Returns => [new UndoneMod(Name, Tr("goes back to the previous version"), UndoneKind.Returns)],
            PreviousVersion.Same => [new UndoneMod(Name, Tr("stays in the game, because the previous version has the same files"), UndoneKind.Stays)],
            _ => [Leave(Name, _outlook.Leaving.Count > 0, _found)],
        };
        foreach (var mod in installed.OfType<UndoneMod>().Concat(_installation.Disabled.Select(Return))) yield return mod;

        static UndoneMod? Leave(string name, bool leaves, IReadOnlyList<ModPackage> found) =>
            leaves ? new UndoneMod(name, Tr("leaves the game"), UndoneKind.Leaves)
            : found.Any(m => m.Enabled) ? new UndoneMod(name, Tr("stays in the game, because it's in another folder"), UndoneKind.Stays)
            : found.Count > 0 ? new UndoneMod(name, Tr("stays off"), UndoneKind.Stays) : null;

        UndoneMod Return(string id)
        {
            var name = _kit.Names.Of(id);
            var isOtherVersion = _installation.IsOtherVersion(id);
            if (_outlook.Returning.Contains(id)) return new UndoneMod(name, isOtherVersion ? Tr("the other version comes back to the game") : Tr("comes back to the game"), UndoneKind.Returns);
            // O plano não mexe nele. Pelo nome do arquivo, só se houver um: vários mods podem ter o mesmo. O que entrou não conta.
            var others = mods.Except(_found).ToList();
            var copies = others.Where(m => m.Id.Equals(id, StringComparison.OrdinalIgnoreCase)).ToList();
            if (copies.Count == 0 && others.Where(m => m.Name.Equals(Path.GetFileName(id), StringComparison.OrdinalIgnoreCase)).ToList() is [var only]) copies = [only];
            return new UndoneMod(name, copies.Any(m => m.Enabled) ? Tr("is already in the game") : copies.Count > 0 ? Tr("stays off") : Tr("is no longer there to come back"), UndoneKind.Stays);
        }
    }

    /// <summary>Quando foi feito e instalado, e o que a instalação tirou.</summary>
    public string Dates => string.Join(" · ", new[]
    {
        Manifest is { } manifest ? Tr($"made on {manifest.CreatedAt.ToLocalTime():g}") : null,
        _installation is not null ? IsInPlaceOfInputs ? Plural(Manifest!.Inputs.Count, "{1}, in place of the original mod", "{1}, in place of the original mods", _installation.Done) : _installation.WithLeft(_installation.Done)
            : _installed is not null ? Tr("no record of the installation") : null,
    }.OfType<string>());

    /// <summary>A instalação tirou justamente os mods de que ele é feito, que o cartão já lista.</summary>
    private bool IsInPlaceOfInputs => Manifest is not null && !_installation!.IsInterrupted && Manifest.Inputs.Select(i => i.Mod).ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(_installation.Disabled);

    /// <summary>A última vez em que ele foi feito ou instalado.</summary>
    public DateTimeOffset ChangedAt => new[] { _ready?.Manifest.CreatedAt, _installed?.Manifest.CreatedAt, _installation?.StartedAt }.Max()!.Value;

    public string State => HasUpdate ? Tr("Installed, and there's a newer version to install") : ShortState;

    /// <summary>A pasta dos pacotes tem uma versão dele mais nova do que a instalada.</summary>
    public bool HasUpdate => _installation is not { IsInterrupted: true } && _installed is not null && HasNews;

    public string ShortState => this switch
    {
        { IsInterrupted: true } => Tr("Installation interrupted"),
        _ when IsInGame => Tr("Installed##package"),
        _ when _found.Count > 0 => Tr("Off##package"),
        { _installation: not null } => Tr("No longer in the game"),
        _ => Tr("Not installed##package"),
    };

    public bool IsInterrupted => _installation is { IsInterrupted: true };

    /// <summary>O jogo o carrega.</summary>
    public bool IsInGame => _installed is not null || _found.Any(m => m.Enabled);

    /// <summary>Não está no jogo, e aparece apagado na lista.</summary>
    public bool IsIdle => !IsInGame && !IsInterrupted;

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

    /// <summary>Abre na tela Mods um dos mods de que ele é feito.</summary>
    [RelayCommand]
    private Task ShowSourceAsync(ModPackage mod) => _shell.ShowModAsync(mod);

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
        ? _installation!.Find(mods).SelectMany(p => p.Found)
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

/// <summary>Um dos mods que uma instalação pôs no jogo, e o que há dele agora.</summary>
/// <param name="Found">Ele, ligado ou não, onde quer que esteja; vazio se não está mais no jogo.</param>
internal sealed record InstalledMod(string Id, IReadOnlyList<ModPackage> Found);

/// <summary>Uma instalação feita pelo programa que ainda pode ser desfeita.</summary>
public sealed partial class InstallationItem(IShell shell, IModKit kit, string path, InstallRecord record) : ObservableObject
{
    /// <summary>O nome dos arquivos do pacote, ou o do arquivo baixado.</summary>
    internal string File => record.Package;

    /// <summary>Onde está o registro dela.</summary>
    internal string RecordPath => path;

    internal bool IsDownload => record.Archive is not null;

    internal bool IsInterrupted => record.FinishedAt is null;

    internal DateTimeOffset StartedAt => record.StartedAt;

    internal InstallRecord Record => record;

    internal IReadOnlyList<string> Disabled => record.Disabled;

    private IEnumerable<InstallStep> Copies => record.Steps.Where(s => s.Kind == StepKind.Copy);

    /// <summary>Os mods que ela pôs no jogo.</summary>
    internal IEnumerable<string> Mods => Copies.Select(s => s.Mod).Distinct();

    /// <summary>Um mod que ela tirou e que tem o mesmo arquivo de um dos que entraram é outra versão dele.</summary>
    internal bool IsOtherVersion(string id) => Mods.Select(Path.GetFileName).Contains(Path.GetFileName(id), StringComparer.OrdinalIgnoreCase);

    internal string Done => IsInterrupted ? Tr($"the installation started on {record.StartedAt.ToLocalTime():g}") : Tr($"installed on {record.StartedAt.ToLocalTime():g}");

    /// <summary>
    /// Junta ao texto o que ela tirou. Outra versão de um dos que entraram teria o mesmo nome dele.
    /// </summary>
    internal string WithLeft(string text)
    {
        var others = record.Disabled.Where(id => !IsOtherVersion(id)).ToList();
        if (others.Count < record.Disabled.Count) text = Tr($"{text}, in place of another version");
        return others.Count == 0 ? text : Tr($"{text} · took out {string.Join(", ", kit.Names.ListOf(others))}");
    }

    /// <summary>Quando ela não é a última do pacote.</summary>
    public string Text => WithLeft(IsInterrupted
        ? Tr($"Before that, the installation started on {record.StartedAt.ToLocalTime():g} and was interrupted")
        : Tr($"Before that, installed on {record.StartedAt.ToLocalTime():g}"));

    [RelayCommand]
    private Task UndoAsync() => shell.RollbackAsync(path);

    /// <summary>Cada mod que ela pôs no jogo, onde quer que esteja agora. Um pode ter ficado, outro ter sido desligado e outro apagado.</summary>
    internal IReadOnlyList<InstalledMod> Find(IReadOnlyList<ModPackage> mods)
    {
        var all = FilesOf(Copies);
        var moved = mods.Where(m => !m.Files.Any(all.Contains)).ToList();
        return [.. Copies.GroupBy(s => s.Mod, StringComparer.OrdinalIgnoreCase).Select(g => Find(g.Key, FilesOf(g)))];

        InstalledMod Find(string id, HashSet<string> files)
        {
            var inPlace = mods.Where(m => m.Files.Any(files.Contains)).ToList();
            if (inPlace.Count > 0) return new InstalledMod(id, inPlace);
            // Desligado ou renomeado depois, o mod está em outra pasta, e os arquivos dele continuam com o mesmo nome.
            var names = files.Where(f => Path.GetExtension(f).ToLowerInvariant() is ".pak" or ".ucas" or ".utoc").Select(Path.GetFileNameWithoutExtension).ToHashSet(StringComparer.OrdinalIgnoreCase);
            return new InstalledMod(id, [.. moved.Where(m => names.Contains(m.Name)).OrderByDescending(m => m.Enabled)]);
        }

        static HashSet<string> FilesOf(IEnumerable<InstallStep> copies) => copies.Select(s => s.Target).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }
}

/// <summary>Os pacotes gerados e o que o programa instalou, numa lista só.</summary>
public sealed partial class PackagesViewModel(IShell shell, IModKit kit) : PageViewModel(shell, kit)
{
    public override string Title => Tr("Packages");

    public ObservableCollection<PackageItem> Packages { get; } = [];

    /// <summary>O pacote que aparece ao lado da lista.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Shortcuts))]
    public partial PackageItem? Selected { get; set; }

    public override IReadOnlyList<Shortcut> Shortcuts => Selected?.Rename is null ? base.Shortcuts : [new("F2", Tr("Rename"), RenameCommand), .. base.Shortcuts];

    /// <summary>Abre o campo do nome do pacote escolhido. Com ele já aberto, o que foi digitado continua.</summary>
    [RelayCommand]
    private void Rename()
    {
        if (Selected?.Rename is { IsOpen: false } rename) rename.StartCommand.Execute(null);
    }

    public string FolderText => Tr($"The packages you build are in {Kit.OutputFolder}.");

    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    /// <summary>A lista deve voltar ao alto, onde está o que mudou por último.</summary>
    public event Action? NewestWanted;

    /// <summary>Mostra o pacote que acabou de ser instalado, ainda que a lista estivesse rolada.</summary>
    public void ShowNewest()
    {
        Selected = Packages.FirstOrDefault();
        NewestWanted?.Invoke();
    }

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
        // Só da última de cada um a tela diz o que desfazer faria.
        List<InstallationItem> latest = [.. ofPackages.Select(g => g.First()), .. installations.Where(i => i.IsDownload)];
        var outlooks = latest.Zip(await Kit.ForeseeUndoAsync([.. latest.Select(i => i.Record)], cancellation)).ToDictionary(p => p.First, p => p.Second);
        var items = packages.Select(g => g.Key).Union(ofPackages.Select(g => g.Key), StringComparer.OrdinalIgnoreCase)
            .Select(file => new PackageItem(Shell, Kit, packages[file].FirstOrDefault(p => !p.IsInstalled), packages[file].FirstOrDefault(p => p.IsInstalled), [.. ofPackages[file]], ofPackages[file].FirstOrDefault() is { } last ? outlooks[last] : null, mods))
            .Concat(installations.Where(i => i.IsDownload).Select(i => new PackageItem(Shell, Kit, null, null, [i], outlooks[i], mods)))
            .OrderByDescending(i => i.ChangedAt).ToList();
        // A lista larga o escolhido ao ser esvaziada.
        var before = Selected?.Key;
        Packages.Clear();
        foreach (var item in items) Packages.Add(item);
        Selected = Packages.FirstOrDefault(p => p.Key == before) ?? Packages.FirstOrDefault();
        IsEmpty = Packages.Count == 0;
        // A pasta pode ter mudado desde a última leitura.
        OnPropertyChanged(nameof(FolderText));
    });
}

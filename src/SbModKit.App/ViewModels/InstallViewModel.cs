using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Merge;
using SbModKit.Workspace;

namespace SbModKit.App.ViewModels;

/// <summary>O que acontece com os arquivos de um mod.</summary>
/// <param name="IsEntering">Verdadeiro se o mod passa a valer no jogo; falso se deixa de valer.</param>
public sealed record InstallLine(string Mod, bool IsEntering, string Text)
{
    /// <summary>O mod já vale no jogo, e nada muda para ele.</summary>
    public bool IsStaying { get; init; }

    /// <summary>O sinal que a tela desenha; nulo se nada muda, e não há sinal.</summary>
    public bool? Enters => IsStaying ? null : IsEntering;
}

/// <summary>Um mod que continuaria ligado e disputaria arquivos com o que entra.</summary>
/// <param name="effect">O que acontece se ele ficar.</param>
public sealed partial class RivalViewModel(ModPackage mod, string effect, Func<Task> changed) : ObservableObject
{
    /// <param name="precedence">Quem valeria nos arquivos em comum se ele ficar.</param>
    public static RivalViewModel OfPackage(ModPackage mod, Precedence precedence, Func<Task> changed) => new(
        mod,
        precedence.Winner is null
            ? Tr($"There's no way to know which of the two would win: {precedence.Doubt}.")
            : precedence.Winner.Id == mod.Id
                ? Tr("If it stays on, the game uses it for these files, and not the package.")
                : Tr("If it stays on, the game uses the package for these files."),
        changed);

    public static RivalViewModel OfDownload(DownloadRival rival, Func<Task> changed) => new(
        rival.Mod,
        (rival.IsOtherVersion ? Tr("It's another version of one of the mods coming in.") + " " : "") + rival.Precedence switch
        {
            null => Tr("If it stays on, both apply: they have no files in common."),
            { Winner: null } doubt => Tr($"There's no way to know which of the two would win for the files in common: {doubt.Doubt}."),
            { Winner: { } winner } when winner.Id == rival.Mod.Id => Tr("If it stays on, the game uses it for the files in common, and not the downloaded mod."),
            _ => Tr("If it stays on, the game uses the downloaded mod for the files in common."),
        },
        changed);

    public ModPackage Mod { get; } = mod;

    public string Name => Mod.Title;

    /// <summary>O arquivo dele em <c>~mods</c>, com a pasta, que distingue dois mods de mesmo nome; nulo se não diz mais que o nome.</summary>
    public string? Location => Mod.Id.Contains('/') || Mod.KnownName is not null ? Mod.Id : null;

    public string Effect { get; } = effect;

    [ObservableProperty]
    public partial bool IsLeaving { get; set; }

    partial void OnIsLeavingChanged(bool value) => _ = changed();
}

/// <summary>
/// O plano de uma instalação, ou de desfazer uma. Nada é escrito na pasta do jogo até o usuário ver o plano,
/// dizer que fechou o jogo e confirmar (§4.2, regra 1).
/// </summary>
/// <param name="action">O que se confirma, numa palavra.</param>
/// <param name="holdText">O que o botão de confirmar diz.</param>
/// <param name="root">Pasta do jogo, para encurtar os caminhos.</param>
public sealed partial class InstallViewModel : ObservableObject, IConfirmation
{
    private readonly string _root;
    private readonly string _disabledMods;
    private readonly Func<InstallPlan, Task> _confirm;
    private readonly Action _close;

    public InstallViewModel(string title, string action, string holdText, string root, Func<InstallPlan, Task> confirm, Action close)
    {
        Title = title;
        Action = action;
        HoldText = holdText;
        _root = root;
        _disabledMods = new GameLayout(root).DisabledMods;
        _confirm = confirm;
        _close = close;
        Rivals.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasRivals));
    }

    public string Title { get; }

    public string Action { get; }

    public string HoldText { get; }

    string? IConfirmation.Remark => PendingText;

    public string? MissingChoice => NeedsBackupChoice ? BackupChoiceText : null;

    /// <summary>Como chamar os mods do plano.</summary>
    public ModNames Names { get; set; } = ModNames.None;

    public InstallPlan? Plan { get; private set; }

    /// <summary>O pacote que entra, se ele ainda não está na pasta de saída; nulo se já está, ou se o que entra não é um pacote.</summary>
    public PendingPackage? Pending { get; init; }

    /// <summary>O que acontece com o pacote que ainda não foi salvo; nulo se não há um.</summary>
    public string? PendingText => Pending is null
        ? null
        : Tr($"The package hasn't been saved yet. Installing it also saves it in {Pending.Destination}. With \"Not now\", nothing is saved or installed.");

    /// <summary>Com a constante no lugar desta propriedade, uma frase em que ela é o único valor viraria também uma constante, sem tradução.</summary>
    private static string DisabledSuffix => GameLayout.DisabledSuffix;

    /// <summary>O pacote do plano, com o nome que o usuário deu a ele.</summary>
    private string PackageName => Names.OfPackage(Plan!.Package);

    public ObservableCollection<InstallLine> Lines { get; } = [];

    [ObservableProperty]
    public partial string FilesHeader { get; set; } = "";

    /// <summary>De onde para onde vai cada arquivo, na ordem em que serão movidos.</summary>
    [ObservableProperty]
    public partial string FilesText { get; set; } = "";

    /// <summary>O que o usuário deve saber antes de confirmar.</summary>
    public ObservableCollection<string> Notes { get; } = [];

    public ObservableCollection<RivalViewModel> Rivals { get; } = [];

    public bool HasRivals => Rivals.Count > 0;

    public string RivalsTitle => IsDownload ? Tr("On now, with the same files or as another version") : Tr("These would stay on, with the same files");

    public string RivalsText => IsDownload
        ? Tr("For each file in common, only one wins. Check the ones to turn off.")
        : Tr("For each file in common, only one of the two wins. Check the ones to take out too.");

    /// <summary>O que entra, ou sai, são mods de um arquivo baixado, e não um pacote gerado pelo programa.</summary>
    private bool IsDownload => Plan?.Archive is not null;

    /// <summary>
    /// Refaz o plano com o método escolhido. Só a instalação deixa escolher; ao desfazer, os mods voltam de onde
    /// estão, e o pacote é apagado de <c>~mods</c>.
    /// </summary>
    public Func<Task>? MethodChanged { get; set; }

    public bool CanChooseMethod => MethodChanged is not null;

    /// <summary>Refaz o plano de desfazer com ou sem apagar o pacote da pasta de saída. Só ao desfazer.</summary>
    public Func<Task>? DeletePackageChanged { get; set; }

    /// <summary>Ao desfazer, o pacote sai também da pasta de saída.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    public partial bool DeletesPackage { get; set; }

    partial void OnDeletesPackageChanged(bool value) => _ = DeletePackageChanged?.Invoke();

    /// <summary>Ao desfazer, a pasta de saída guarda exatamente o que foi instalado, e o pacote pode sair de lá também.</summary>
    public bool CanDeletePackage => DeletePackageChanged is not null && Plan?.PackageFolder is not null;

    public string DeletePackageText => Tr($"Also delete the package from {Plan?.PackageFolder}");

    /// <summary>
    /// Pede uma pasta ao usuário e refaz o plano guardando lá o que sai do pacote: ao desfazer, a versão instalada; numa
    /// reinstalação, a anterior.
    /// </summary>
    public Func<Task>? ChooseBackup { get; set; }

    /// <summary>Refaz o plano sem guardar a cópia.</summary>
    public Func<Task>? ClearBackup { get; set; }

    /// <summary>A pasta que o usuário escolheu para a cópia; nula se ele não pediu. Entra no próximo plano.</summary>
    public string? BackupFolder { get; set; }

    /// <summary>
    /// O recado que chegou com a janela aberta, como o de uma pasta recusada ou de uma instalação que falhou. A faixa do
    /// alto da tela fica apagada atrás dela, e ali ele passaria despercebido.
    /// </summary>
    [ObservableProperty]
    public partial Notice? Notice { get; set; }

    [ObservableProperty]
    public partial Notice? GameNotice { get; set; }

    /// <summary>
    /// A janela oferece guardar uma cópia: numa reinstalação, sempre que uma versão anterior sai; ao desfazer, quando a
    /// versão instalada não existe em nenhum outro lugar.
    /// </summary>
    public bool OffersBackup => ChooseBackup is not null && Plan is { BackupDirectory: null } plan && plan.Steps.Any(s => s.Kind == StepKind.Delete) && (!plan.IsUndo || plan.UniqueFiles.Count > 0);

    /// <summary>A versão que sai não existe em nenhum outro lugar: a oferta aparece como aviso, em amarelo.</summary>
    public bool WarnsLoss => OffersBackup && Plan!.UniqueFiles.Count > 0;

    /// <summary>
    /// O usuário aceitou que a versão que sai se perca. Sem isto, ou sem uma cópia, o plano não pode ser confirmado: uma
    /// escolha que não valeu, como uma pasta recusada, não pode acabar apagando a única versão.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NeedsBackupChoice), nameof(MissingChoice))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    public partial bool AcceptsLoss { get; set; }

    public string LossText => Tr($"{Action} without saving a copy");

    /// <summary>Falta dizer o que fazer com a versão que sai e se perderia.</summary>
    public bool NeedsBackupChoice => WarnsLoss && !AcceptsLoss;

    public string BackupChoiceText => Tr($"Choose where to save a copy, or check \"{LossText}\".");

    /// <summary>A versão que sai existe igual em outro lugar: a oferta aparece sem alarde.</summary>
    public bool OffersQuietly => OffersBackup && !WarnsLoss;

    public string BackupOffer => Plan switch
    {
        null => "",
        { DownloadLoss: { } loss } => loss,
        { IsUndo: true } => Tr($"The installed version of {PackageName} doesn't exist anywhere else, not even in the output folder. Once the installation is undone, it's lost."),
        { IsSameVersion: true } => Tr($"The version of {PackageName} installed now has the same game files as this one. Installing it again changes nothing in the game."),
        { UniqueFiles.Count: > 0 } => Tr($"The version of {PackageName} installed now doesn't exist anywhere else. With the new one, it's deleted from ~mods and lost."),
        _ => Tr($"The version of {PackageName} installed now is deleted from ~mods. An identical copy stays in {KeptIn(Plan)}."),
    };

    public bool HasBackup => Plan?.BackupDirectory is not null;

    public string BackupText => IsDownload
        ? Tr($"Before undoing, a copy of what was installed is saved in {Plan!.BackupDirectory}.")
        : Plan?.IsUndo == true
        ? Tr($"Before undoing, a copy of the installed version is saved in {Plan.BackupDirectory}.")
        : Tr($"Before installing, a copy of the previous version is saved in {Plan?.BackupDirectory}.");

    /// <summary>Ao desfazer uma reinstalação, a versão anterior não volta, porque não ficou uma cópia dela.</summary>
    public bool WarnsMissing => Plan?.MissingFiles.Count > 0;

    public string MissingText => Plan is null ? "" : Tr($"The previous version of {PackageName} won't go back to ~mods, because no copy of it was kept, or the one that was kept has changed. Once this installation is undone, the package is no longer in the game.");

    [RelayCommand]
    private Task ChooseBackupAsync() => ChooseBackup?.Invoke() ?? Task.CompletedTask;

    [RelayCommand]
    private Task ClearBackupAsync() => ClearBackup?.Invoke() ?? Task.CompletedTask;

    /// <summary>Como os mods que saem deixam de valer.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMove), nameof(IsRename), nameof(IsZip))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    public partial DisableMethod Method { get; set; }

    public bool IsMove
    {
        get => Method == DisableMethod.Move;
        set
        {
            if (value) Method = DisableMethod.Move;
        }
    }

    public bool IsRename
    {
        get => Method == DisableMethod.Rename;
        set
        {
            if (value) Method = DisableMethod.Rename;
        }
    }

    public bool IsZip
    {
        get => Method == DisableMethod.Zip;
        set
        {
            if (value) Method = DisableMethod.Zip;
        }
    }

    /// <summary>A escolha do método aparece: dá para escolher, e algum mod sai.</summary>
    [ObservableProperty]
    public partial bool ShowsMethods { get; set; }

    /// <summary>O que acontece com o que sai, conforme o plano.</summary>
    [ObservableProperty]
    public partial string Promise { get; set; } = "";

    partial void OnMethodChanged(DisableMethod value) => _ = MethodChanged?.Invoke();

    public void Show(InstallPlan plan)
    {
        Plan = plan;
        Notice = null;
        if (!WarnsLoss) AcceptsLoss = false;
        Lines.Clear();
        var entering = plan.Steps.Where(IsEntering).Select(s => s.Mod).ToHashSet();
        foreach (var group in plan.Steps.GroupBy(s => (s.Mod, IsEntering: IsEntering(s))))
        {
            // Trocado por outro com os mesmos arquivos de jogo, o pacote não sai nem entra: a linha dele vem depois.
            if (plan.IsSameVersion && group.Key.Mod == plan.Package) continue;
            // Ao desfazer com cópia guardada, o que diz o que acontece com o pacote é o passo que o apaga.
            var first = group.FirstOrDefault(s => s.Kind == StepKind.Delete) ?? group.First();
            var ofDownload = IsDownload && first.Kind is (StepKind.Copy or StepKind.Delete) ? OfDownload(first.Kind, [.. group.Where(s => s.Kind == first.Kind)]) : null;
            var text = ofDownload ?? (group.Key.IsEntering ? Entering(first) : Leaving(first, current: entering.Contains(group.Key.Mod), plan.PackageFiles.Count > 0));
            Lines.Add(new InstallLine(Names.Of(group.Key.Mod), group.Key.IsEntering, text));
        }
        if (plan.IsSameVersion)
        {
            Lines.Add(new InstallLine(Names.Of(plan.Package), true, plan.IsUndo
                ? Tr("stays in ~mods: the previous version has the same game files")
                : Tr("is already in ~mods with the same game files: nothing changes for the game")) { IsStaying = true });
        }
        var files = plan.Steps.Count + plan.PackageFiles.Count;
        FilesHeader = plan.EmptyFolders.Count == 0 ? Tr($"See each file ({files})") : Tr($"See each file ({files}) and each folder ({plan.EmptyFolders.Count})");
        FilesText = string.Join('\n', plan.Steps.Select(Describe).Concat(plan.EmptyFolders.Select(f => Tr($"removes the empty folder {Shorten(f)}"))).Concat(plan.PackageFiles.Select(f => Tr($"deletes {f}"))));
        // O método vale para os mods que saem; a versão anterior do pacote sai apagada, qualquer que seja ele.
        ShowsMethods = CanChooseMethod && plan.Steps.Any(s => s.Kind is StepKind.Move or StepKind.Compress);
        Promise = PromiseOf(plan);
        OnPropertyChanged(nameof(RivalsTitle));
        OnPropertyChanged(nameof(RivalsText));
        OnPropertyChanged(nameof(CanDeletePackage));
        OnPropertyChanged(nameof(DeletePackageText));
        OnPropertyChanged(nameof(OffersBackup));
        OnPropertyChanged(nameof(WarnsLoss));
        OnPropertyChanged(nameof(NeedsBackupChoice));
        OnPropertyChanged(nameof(MissingChoice));
        OnPropertyChanged(nameof(OffersQuietly));
        OnPropertyChanged(nameof(BackupOffer));
        OnPropertyChanged(nameof(HasBackup));
        OnPropertyChanged(nameof(BackupText));
        OnPropertyChanged(nameof(WarnsMissing));
        OnPropertyChanged(nameof(MissingText));
        ConfirmCommand.NotifyCanExecuteChanged();
    }

    /// <summary>O arquivo passa a valer no jogo. A cópia guardada ao desfazer vai para fora dele.</summary>
    private bool IsEntering(InstallStep step) => step.Kind switch
    {
        StepKind.Copy => GameLayout.IsIn(_root, step.Target),
        StepKind.Extract => true,
        StepKind.Compress or StepKind.Delete => false,
        _ => !GameLayout.IsDisabledName(step.Target),
    };

    /// <summary>O que acontece com um mod baixado: entra na pasta do tipo dele ou, ao desfazer, sai dela.</summary>
    private string OfDownload(StepKind kind, IReadOnlyList<InstallStep> steps)
    {
        if (kind == StepKind.Copy) return Tr($"goes into {Place(steps.Select(s => s.Target))}");
        var from = Place(steps.Select(s => s.Source));
        return (Plan!.BackupDirectory, steps.Count(s => Plan.UniqueFiles.Contains(s.Source))) switch
        {
            ({ } backup, _) => Tr($"is deleted from {from}; before that, a copy goes to {backup}"),
            (_, 0) => Tr($"is deleted from {from}; the downloaded file stays in the downloads folder"),
            var (_, lost) when lost == steps.Count => Tr($"is deleted from {from}, and no other copy is left"),
            var (_, lost) => Plural(lost, "is deleted from {1}; one of its files has no other copy", "is deleted from {1}; {0} of its files have no other copy", from),
        };

        // Dentro de Paks, o caminho a partir dela, que é como o usuário conhece ~mods.
        string Place(IEnumerable<string> files)
        {
            var folder = InstallPlan.FolderOf(files);
            var paks = new GameLayout(_root).Paks;
            return GameLayout.IsBelow(paks, folder) ? GameLayout.RelativeTo(paks, folder) : Shorten(folder);
        }
    }

    /// <param name="current">Outra cópia do mesmo pacote entra no lugar desta.</param>
    /// <param name="deletesPackage">O pacote sai também da pasta de saída.</param>
    private string Leaving(InstallStep step, bool current, bool deletesPackage)
    {
        if (step.Kind == StepKind.Delete)
        {
            var what = current ? Tr("the current copy is deleted") : Tr("is deleted");
            return deletesPackage ? Tr($"{what} from ~mods and from the output folder")
                : Plan!.BackupDirectory is { } backup ? Tr($"{what} from ~mods; before that, a copy goes to {backup}")
                : Plan.UniqueFiles.Count > 0 ? Tr($"{what} from ~mods, and no other copy is left")
                : Plan.IsUndo ? Tr($"{what} from ~mods; the output folder has the same files")
                : Tr($"{what} from ~mods; an identical copy stays in {KeptIn(Plan)}");
        }
        var text = step.Kind switch
        {
            StepKind.Compress => Tr($"becomes {Path.GetFileName(step.Target)}, in the same folder"),
            _ when GameLayout.IsIn(_disabledMods, step.Target) => Tr("goes from ~mods to ~mods_disabled"),
            _ => Tr($"stays in ~mods, with {DisabledSuffix} in the name"),
        };
        return current ? Tr($"the current copy {text}") : text;
    }

    private string Describe(InstallStep step) => step.Kind switch
    {
        // A origem é uma cópia no cache, com um número no lugar do nome.
        StepKind.Copy when IsDownload && !Plan!.IsUndo => Tr($"copies {Shorten(step.Target)}"),
        StepKind.Delete when IsDownload && step.Target.Length == 0 && !Plan!.UniqueFiles.Contains(step.Source) => Tr($"deletes {Shorten(step.Source)}  (the downloaded file has an identical copy)"),
        StepKind.Delete when step.Target.Length == 0 => Tr($"deletes {Shorten(step.Source)}  (no other copy is left)"),
        StepKind.Delete => Tr($"deletes {Shorten(step.Source)}  (an identical copy stays in {Shorten(step.Target)})"),
        StepKind.Copy => Tr($"copies {Move(step)}"),
        StepKind.Compress => Tr($"compresses {Move(step)}"),
        StepKind.Extract => Tr($"extracts {Move(step)}"),
        _ when string.Equals(Path.GetDirectoryName(step.Source), Path.GetDirectoryName(step.Target), StringComparison.OrdinalIgnoreCase) => Tr($"renames {Move(step)}"),
        _ => Tr($"moves {Move(step)}"),
    };

    private string Move(InstallStep step) => $"{Shorten(step.Source)}  →  {Shorten(step.Target)}";

    /// <summary>Numa reinstalação, onde fica uma cópia igual à versão que é apagada: a pasta de onde ela foi instalada.</summary>
    private static string? KeptIn(InstallPlan plan) => Path.GetDirectoryName(plan.Steps.FirstOrDefault(s => s.Kind == StepKind.Delete)?.Target);

    private string Entering(InstallStep step) => step.Kind switch
    {
        StepKind.Copy when Plan!.IsUndo => Tr($"goes back to ~mods, from the copy in {Path.GetDirectoryName(step.Source)}"),
        StepKind.Copy => Tr("goes into ~mods"),
        StepKind.Move when step.Source.EndsWith(Installer.TempSuffix, StringComparison.OrdinalIgnoreCase) => Tr("is used again"),
        StepKind.Extract => Tr($"is extracted from {Path.GetFileName(step.Source)} and used again"),
        _ when GameLayout.IsIn(_disabledMods, step.Source) => Tr("goes back from ~mods_disabled to ~mods"),
        _ => Tr($"loses the {DisabledSuffix} in its name and is used again"),
    };

    private static string PromiseOf(InstallPlan plan)
    {
        if (plan is { Archive: not null, IsUndo: false, Disabled.Count: 0 }) return Tr("No installed mod changes: the downloaded files are only copied, and the installation can be undone on the Packages screen.");
        var promise = plan.UndoPromise ?? (plan.Steps.Any(s => s.Kind is StepKind.Compress or StepKind.Extract)
            ? Tr($"{plan.NothingIsLost}: a file is only removed once it's in a zip that was read back and checked, and a zip only once everything in it is back in place and checked. The installation can be undone on the Packages screen.")
            : plan.Method == DisableMethod.Rename
                ? Tr($"{plan.NothingIsDeleted}: the mods taken out stay in ~mods, with {DisabledSuffix} in the name, and the installation can be undone on the Packages screen.")
                : Tr($"{plan.NothingIsDeleted}: the mods taken out go to ~mods_disabled, and the installation can be undone on the Packages screen."));
        // Numa reinstalação, a promessa vale para tudo fora a versão anterior do pacote, que é dita antes.
        return string.Join(' ', new[] { plan.PreviousPromise, promise, plan.FoldersPromise }.OfType<string>());
    }

    private string Shorten(string path) => path.StartsWith(_root, StringComparison.OrdinalIgnoreCase) ? path[_root.Length..].TrimStart('/', '\\') : path;

    /// <summary>
    /// Só confirma o plano que está na tela, feito com o método e a escolha de apagar o pacote que estão marcados, e com
    /// um destino para a versão que se perderia.
    /// </summary>
    private bool CanConfirm => Plan is not null && !NeedsBackupChoice && (!CanChooseMethod || Plan.Method == Method) && (Plan.PackageFiles.Count > 0) == DeletesPackage;

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private Task ConfirmAsync() => _confirm(Plan!);

    [RelayCommand]
    private void Cancel() => _close();
}

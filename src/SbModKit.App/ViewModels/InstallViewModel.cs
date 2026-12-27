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

    public string Sign => IsStaying ? "=" : IsEntering ? "+" : "−";
}

/// <summary>Um mod que continuaria ligado e disputaria arquivos com o que entra.</summary>
/// <param name="effect">O que acontece se ele ficar.</param>
public sealed partial class RivalViewModel(ModPackage mod, string effect, Func<Task> changed) : ObservableObject
{
    /// <param name="precedence">Quem valeria nos arquivos em comum se ele ficar.</param>
    public static RivalViewModel OfPackage(ModPackage mod, Precedence precedence, Func<Task> changed) => new(
        mod,
        precedence.Winner is null
            ? $"Não dá para saber qual dos dois valeria: {precedence.Doubt}."
            : precedence.Winner.Id == mod.Id
                ? "Se ficar ligado, vale ele nesses arquivos, e não o pacote."
                : "Se ficar ligado, vale o pacote nesses arquivos.",
        changed);

    public static RivalViewModel OfDownload(DownloadRival rival, Func<Task> changed) => new(
        rival.Mod,
        (rival.IsOtherVersion ? "É outra versão de um dos mods que entram. " : "") + rival.Precedence switch
        {
            null => "Se ficar ligado, valem os dois: eles não têm nenhum arquivo em comum.",
            { Winner: null } doubt => $"Não dá para saber qual dos dois valeria nos arquivos em comum: {doubt.Doubt}.",
            { Winner: { } winner } when winner.Id == rival.Mod.Id => "Se ficar ligado, vale ele nos arquivos em comum, e não o mod baixado.",
            _ => "Se ficar ligado, vale o mod baixado nos arquivos em comum.",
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
/// <param name="action">O que o botão de confirmar diz.</param>
/// <param name="root">Pasta do jogo, para encurtar os caminhos.</param>
public sealed partial class InstallViewModel : ObservableObject
{
    private readonly string _root;
    private readonly string _disabledMods;
    private readonly Func<InstallPlan, Task> _confirm;
    private readonly Action _close;

    public InstallViewModel(string title, string action, string root, Func<InstallPlan, Task> confirm, Action close)
    {
        Title = title;
        Action = action;
        _root = root;
        _disabledMods = new GameLayout(root).DisabledMods;
        _confirm = confirm;
        _close = close;
        Rivals.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasRivals));
    }

    public string Title { get; }

    public string Action { get; }

    /// <summary>Como chamar os mods do plano.</summary>
    public ModNames Names { get; set; } = ModNames.None;

    public InstallPlan? Plan { get; private set; }

    /// <summary>O pacote que entra, se ele ainda não está na pasta de saída; nulo se já está, ou se o que entra não é um pacote.</summary>
    public PendingPackage? Pending { get; init; }

    /// <summary>O que acontece com o pacote que ainda não foi salvo; nulo se não há um.</summary>
    public string? PendingText => Pending is null
        ? null
        : $"O pacote ainda não foi salvo. Ao instalar, ele vai também para {Pending.Destination}. Com \"Agora não\", nada é salvo nem instalado.";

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

    public string RivalsText => IsDownload
        ? "Estes mods estão ligados e trazem arquivos do que você vai instalar, ou são outra versão dele. Em cada arquivo em comum, só um vale. Marque os que devem ser desligados:"
        : "Estes mods continuariam ligados e trazem arquivos do pacote. Em cada arquivo desses, só um dos dois vale. Marque os que devem sair também:";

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

    public string DeletePackageText => $"Apagar também o pacote de {Plan?.PackageFolder}";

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
    [NotifyPropertyChangedFor(nameof(NeedsBackupChoice))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    public partial bool AcceptsLoss { get; set; }

    public string LossText => $"{Action} sem guardar";

    /// <summary>Falta dizer o que fazer com a versão que sai e se perderia.</summary>
    public bool NeedsBackupChoice => WarnsLoss && !AcceptsLoss;

    public string BackupChoiceText => $"Escolha onde guardar uma cópia, ou marque \"{LossText}\".";

    /// <summary>A versão que sai existe igual em outro lugar: a oferta aparece sem alarde.</summary>
    public bool OffersQuietly => OffersBackup && !WarnsLoss;

    public string BackupOffer => Plan switch
    {
        null => "",
        { DownloadLoss: { } loss } => loss,
        { IsUndo: true } => $"A versão instalada de {PackageName} não existe em nenhum outro lugar, nem na pasta de saída. Desfeita a instalação, ela se perde.",
        { IsSameVersion: true } => $"A versão de {PackageName} instalada hoje tem os mesmos arquivos de jogo que esta. Instalar de novo não muda nada no jogo.",
        { UniqueFiles.Count: > 0 } => $"A versão de {PackageName} instalada hoje não existe em nenhum outro lugar. Com a nova, ela é apagada de ~mods e se perde.",
        _ => $"A versão de {PackageName} instalada hoje é apagada de ~mods. {KeptCopy(Plan)}",
    };

    public bool HasBackup => Plan?.BackupDirectory is not null;

    public string BackupText => IsDownload
        ? $"Ao desfazer, uma cópia do que foi instalado vai para {Plan!.BackupDirectory}, antes de sair do jogo."
        : Plan?.IsUndo == true
        ? $"Ao desfazer, uma cópia da versão instalada vai para {Plan.BackupDirectory}, antes de ela sair de ~mods."
        : $"Ao instalar, a versão anterior vai para {Plan?.BackupDirectory}, antes de a nova entrar.";

    /// <summary>Ao desfazer uma reinstalação, a versão anterior não volta, porque não ficou uma cópia dela.</summary>
    public bool WarnsMissing => Plan?.MissingFiles.Count > 0;

    public string MissingText => Plan is null ? "" : $"A versão anterior de {PackageName} não volta para ~mods, porque não ficou uma cópia dela, ou a que ficou mudou. Desfeita esta instalação, o pacote sai do jogo.";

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
                ? "continua em ~mods: a versão anterior tem os mesmos arquivos de jogo"
                : "já está em ~mods com os mesmos arquivos de jogo: para o jogo, nada muda") { IsStaying = true });
        }
        var files = plan.Steps.Count + plan.PackageFiles.Count;
        FilesHeader = plan.EmptyFolders.Count == 0 ? $"Ver cada arquivo ({files})" : $"Ver cada arquivo ({files}) e cada pasta ({plan.EmptyFolders.Count})";
        FilesText = string.Join('\n', plan.Steps.Select(Describe).Concat(plan.EmptyFolders.Select(f => $"tira a pasta vazia {Shorten(f)}")).Concat(plan.PackageFiles.Select(f => $"apaga {f}")));
        // O método vale para os mods que saem; a versão anterior do pacote sai apagada, qualquer que seja ele.
        ShowsMethods = CanChooseMethod && plan.Steps.Any(s => s.Kind is StepKind.Move or StepKind.Compress);
        Promise = PromiseOf(plan);
        OnPropertyChanged(nameof(RivalsText));
        OnPropertyChanged(nameof(CanDeletePackage));
        OnPropertyChanged(nameof(DeletePackageText));
        OnPropertyChanged(nameof(OffersBackup));
        OnPropertyChanged(nameof(WarnsLoss));
        OnPropertyChanged(nameof(NeedsBackupChoice));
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
        if (kind == StepKind.Copy) return $"entra em {Place(steps.Select(s => s.Target))}";
        var lost = steps.Count(s => Plan!.UniqueFiles.Contains(s.Source));
        return $"é apagado de {Place(steps.Select(s => s.Source))}" + (Plan!.BackupDirectory, lost) switch
        {
            ({ } backup, _) => $"; antes, uma cópia vai para {backup}",
            (_, 0) => "; o arquivo baixado continua na pasta de downloads",
            _ when lost == steps.Count => ", e não fica outra cópia",
            (_, 1) => "; de um dos arquivos, não fica outra cópia",
            _ => $"; de {lost} dos arquivos, não fica outra cópia",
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
            var where = deletesPackage ? " de ~mods e da pasta de saída"
                : Plan!.BackupDirectory is { } backup ? $" de ~mods; antes, uma cópia vai para {backup}"
                : Plan.UniqueFiles.Count > 0 ? " de ~mods, e não fica outra cópia"
                : " de ~mods; " + char.ToLowerInvariant(KeptCopy(Plan)[0]) + KeptCopy(Plan)[1..^1];
            return (current ? "a cópia atual é apagada" : "é apagado") + where;
        }
        return (current ? "a cópia atual " : "") + step.Kind switch
        {
            StepKind.Compress => $"vira {Path.GetFileName(step.Target)}, na mesma pasta",
            _ when GameLayout.IsIn(_disabledMods, step.Target) => "sai de ~mods e vai para ~mods_disabled",
            _ => $"fica em ~mods, com {GameLayout.DisabledSuffix} no nome",
        };
    }

    private string Describe(InstallStep step) => step.Kind switch
    {
        // A origem é uma cópia no cache, com um número no lugar do nome.
        StepKind.Copy when IsDownload && !Plan!.IsUndo => $"copia {Shorten(step.Target)}",
        StepKind.Delete when IsDownload && step.Target.Length == 0 && !Plan!.UniqueFiles.Contains(step.Source) => $"apaga {Shorten(step.Source)}  (o arquivo baixado guarda uma cópia igual)",
        StepKind.Delete when step.Target.Length == 0 => $"apaga {Shorten(step.Source)}  (não fica outra cópia)",
        StepKind.Delete => $"apaga {Shorten(step.Source)}  (fica uma cópia igual em {Shorten(step.Target)})",
        _ => $"{Verb(step)} {Shorten(step.Source)}  →  {Shorten(step.Target)}",
    };

    /// <summary>
    /// Onde fica uma cópia igual do que é apagado: ao desfazer, a pasta de saída, de onde a instalação copiou; numa
    /// reinstalação, a pasta de onde a versão anterior foi instalada.
    /// </summary>
    private static string KeptCopy(InstallPlan plan) => plan.IsUndo
        ? "A pasta de saída guarda os mesmos arquivos."
        : $"Fica uma cópia igual em {Path.GetDirectoryName(plan.Steps.FirstOrDefault(s => s.Kind == StepKind.Delete)?.Target)}.";

    private string Entering(InstallStep step) => step.Kind switch
    {
        StepKind.Copy when Plan!.IsUndo => $"volta para ~mods, da cópia em {Path.GetDirectoryName(step.Source)}",
        StepKind.Copy => "entra em ~mods",
        StepKind.Move when step.Source.EndsWith(Installer.TempSuffix, StringComparison.OrdinalIgnoreCase) => "volta a valer",
        StepKind.Extract => $"sai de {Path.GetFileName(step.Source)} e volta a valer",
        _ when GameLayout.IsIn(_disabledMods, step.Source) => "volta de ~mods_disabled para ~mods",
        _ => $"perde o {GameLayout.DisabledSuffix} do nome e volta a valer",
    };

    private static string Verb(InstallStep step) => step.Kind switch
    {
        StepKind.Copy => "copia",
        StepKind.Compress => "compacta",
        StepKind.Extract => "extrai",
        _ when string.Equals(Path.GetDirectoryName(step.Source), Path.GetDirectoryName(step.Target), StringComparison.OrdinalIgnoreCase) => "renomeia",
        _ => "move",
    };

    private static string PromiseOf(InstallPlan plan)
    {
        // Com pastas saindo, "nada é apagado" deixaria de ser verdade; nenhum arquivo é, e as pastas estão vazias.
        if (plan is { Archive: not null, IsUndo: false, Disabled.Count: 0 }) return "Nenhum mod instalado muda: os arquivos do download só são copiados, e a tela Pacotes desfaz a instalação.";
        var nothing = plan.EmptyFolders.Count == 0 ? "Nada é apagado" : "Nenhum arquivo é apagado";
        var promise = plan.UndoPromise ?? Previous(plan, plan.Steps.Any(s => s.Kind is StepKind.Compress or StepKind.Extract)
            ? "Nada se perde: um arquivo só sai depois que está num zip relido e conferido, e um zip só sai depois que tudo o que está nele volta para o lugar, conferido. A tela Pacotes desfaz a instalação."
            : plan.Method == DisableMethod.Rename
                ? $"{nothing}: o que sai fica em ~mods, com {GameLayout.DisabledSuffix} no nome, e a tela Pacotes desfaz a instalação."
                : $"{nothing}: o que sai de ~mods vai para ~mods_disabled, e a tela Pacotes desfaz a instalação.");
        return plan.FoldersPromise is { } folders ? $"{promise} {folders}" : promise;
    }

    /// <summary>Numa reinstalação, a promessa vale para tudo fora a versão anterior do pacote, que é dita antes.</summary>
    private static string Previous(InstallPlan plan, string promise) =>
        plan.PreviousPromise is { } previous ? $"{previous} Fora ela, {char.ToLowerInvariant(promise[0])}{promise[1..]}" : promise;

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

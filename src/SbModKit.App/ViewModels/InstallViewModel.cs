using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Merge;

namespace SbModKit.App.ViewModels;

/// <summary>O que acontece com os arquivos de um mod.</summary>
/// <param name="IsEntering">Verdadeiro se o mod passa a valer no jogo; falso se deixa de valer.</param>
public sealed record InstallLine(string Mod, bool IsEntering, string Text)
{
    public string Sign => IsEntering ? "+" : "−";
}

/// <summary>Um mod que continuaria ligado e disputaria arquivos com o pacote.</summary>
/// <param name="precedence">Quem valeria nos arquivos em comum se ele ficar.</param>
public sealed partial class RivalViewModel(ModPackage mod, Precedence precedence, Func<Task> changed) : ObservableObject
{
    public ModPackage Mod { get; } = mod;

    public string Name => Mod.Name;

    public string Effect { get; } = precedence.Winner is null
        ? $"Não dá para saber qual dos dois valeria: {precedence.Doubt}."
        : precedence.Winner.Id == mod.Id
            ? "Se ficar ligado, vale ele nesses arquivos, e não o pacote."
            : "Se ficar ligado, vale o pacote nesses arquivos.";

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

    public InstallPlan? Plan { get; private set; }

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

    /// <summary>
    /// Refaz o plano com o método escolhido. Só a instalação deixa escolher; ao desfazer, os mods voltam de onde
    /// estão, e o pacote vai para <c>~mods_disabled</c>.
    /// </summary>
    public Func<Task>? MethodChanged { get; set; }

    public bool CanChooseMethod => MethodChanged is not null;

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

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    public partial bool IsGameClosed { get; set; }

    partial void OnMethodChanged(DisableMethod value) => _ = MethodChanged?.Invoke();

    public void Show(InstallPlan plan)
    {
        Plan = plan;
        Lines.Clear();
        var entering = plan.Steps.Where(IsEntering).Select(s => s.Mod).ToHashSet();
        foreach (var group in plan.Steps.GroupBy(s => (s.Mod, IsEntering: IsEntering(s))))
        {
            var first = group.First();
            var text = group.Key.IsEntering ? Entering(first) : (entering.Contains(group.Key.Mod) ? "a cópia atual " : "") + Leaving(first);
            Lines.Add(new InstallLine(ModReference.NameOf(group.Key.Mod), group.Key.IsEntering, text));
        }
        FilesHeader = plan.EmptyFolders.Count == 0 ? $"Ver cada arquivo ({plan.Steps.Count})" : $"Ver cada arquivo ({plan.Steps.Count}) e cada pasta ({plan.EmptyFolders.Count})";
        FilesText = string.Join('\n', plan.Steps.Select(s => $"{Verb(s)} {Shorten(s.Source)}  →  {Shorten(s.Target)}").Concat(plan.EmptyFolders.Select(f => $"tira a pasta vazia {Shorten(f)}")));
        ShowsMethods = CanChooseMethod && plan.Steps.Any(s => !IsEntering(s));
        Promise = PromiseOf(plan);
        ConfirmCommand.NotifyCanExecuteChanged();
    }

    private static bool IsEntering(InstallStep step) => step.Kind switch
    {
        StepKind.Copy or StepKind.Extract => true,
        StepKind.Compress => false,
        _ => !GameLayout.IsDisabledName(step.Target),
    };

    private string Leaving(InstallStep step) => step.Kind switch
    {
        StepKind.Compress => $"vira {Path.GetFileName(step.Target)}, na mesma pasta",
        _ when GameLayout.IsIn(_disabledMods, step.Target) => "sai de ~mods e vai para ~mods_disabled",
        _ => $"fica em ~mods, com {GameLayout.DisabledSuffix} no nome",
    };

    private string Entering(InstallStep step) => step.Kind switch
    {
        StepKind.Copy => "entra em ~mods",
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
        var nothing = plan.EmptyFolders.Count == 0 ? "Nada é apagado" : "Nenhum arquivo é apagado";
        var promise = plan.Steps.Any(s => s.Kind is StepKind.Compress or StepKind.Extract)
            ? "Nada se perde: um arquivo só sai depois que está num zip relido e conferido, e um zip só sai depois que tudo o que está nele volta para o lugar, conferido. A tela Pacotes desfaz a instalação."
            : plan.Method == DisableMethod.Rename
                ? $"{nothing}: o que sai fica em ~mods, com {GameLayout.DisabledSuffix} no nome, e a tela Pacotes desfaz a instalação."
                : $"{nothing}: o que sai de ~mods vai para ~mods_disabled, e a tela Pacotes desfaz a instalação.";
        return plan.EmptyFolders.Count == 0 ? promise : $"{promise} Saem também as pastas vazias que a instalação criou.";
    }

    private string Shorten(string path) => path.StartsWith(_root, StringComparison.OrdinalIgnoreCase) ? path[_root.Length..].TrimStart('/', '\\') : path;

    /// <summary>Só confirma o plano que está na tela, feito com o método que está marcado.</summary>
    private bool CanConfirm => IsGameClosed && Plan is not null && (!CanChooseMethod || Plan.Method == Method);

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private Task ConfirmAsync() => _confirm(Plan!);

    [RelayCommand]
    private void Cancel() => _close();
}

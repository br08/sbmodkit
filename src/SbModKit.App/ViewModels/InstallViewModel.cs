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
public sealed partial class RivalViewModel(ModPackage mod, Func<Task> changed) : ObservableObject
{
    public ModPackage Mod { get; } = mod;

    public string Name => Mod.Name;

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
    private readonly Func<InstallPlan, Task> _confirm;
    private readonly Action _close;

    public InstallViewModel(string title, string action, string root, Func<InstallPlan, Task> confirm, Action close)
    {
        Title = title;
        Action = action;
        _root = root;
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

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    public partial bool IsGameClosed { get; set; }

    public void Show(InstallPlan plan)
    {
        Plan = plan;
        Lines.Clear();
        var entering = plan.Steps.Where(IsEntering).Select(s => s.Mod).ToHashSet();
        foreach (var group in plan.Steps.GroupBy(s => (s.Mod, IsEntering: IsEntering(s))))
        {
            var text = (group.Key.IsEntering, entering.Contains(group.Key.Mod)) switch
            {
                (true, _) => "entra em ~mods",
                (_, true) => "a cópia atual sai de ~mods e vai para ~mods_disabled",
                _ => "sai de ~mods e vai para ~mods_disabled",
            };
            Lines.Add(new InstallLine(ModReference.NameOf(group.Key.Mod), group.Key.IsEntering, text));
        }
        FilesHeader = $"Ver cada arquivo ({plan.Steps.Count})";
        FilesText = string.Join('\n', plan.Steps.Select(s => $"{(s.Kind == StepKind.Copy ? "copia" : "move")} {Shorten(s.Source)}  →  {Shorten(s.Target)}"));
        ConfirmCommand.NotifyCanExecuteChanged();
    }

    private static bool IsEntering(InstallStep step) => !GameLayout.IsDisabledName(step.Target);

    private string Shorten(string path) => path.StartsWith(_root, StringComparison.OrdinalIgnoreCase) ? path[_root.Length..].TrimStart('/', '\\') : path;

    private bool CanConfirm => IsGameClosed && Plan is not null;

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private Task ConfirmAsync() => _confirm(Plan!);

    [RelayCommand]
    private void Cancel() => _close();
}

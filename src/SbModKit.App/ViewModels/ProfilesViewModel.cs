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

/// <summary>Os mods com que a troca faz a mesma coisa, numa coluna.</summary>
/// <param name="Title">Quantos são e o que acontece com eles.</param>
/// <param name="More">Quantos não aparecem; nulo se todos aparecem.</param>
/// <param name="Kind">O que acontece com eles; nulo para os que só foram atualizados, em que a troca não mexe.</param>
public sealed record ProfileChanges(string Title, IReadOnlyList<string> Names, string? More, SwitchChange? Kind, string? Note = null)
{
    private const int NamesShown = 7;

    public bool Enters => Kind == SwitchChange.Enters;

    public bool HasSign => Kind is SwitchChange.Enters or SwitchChange.Leaves;

    internal static ProfileChanges Of(string title, IReadOnlyList<string> mods, ModNames names, SwitchChange? kind, string? note = null) =>
        new(title, [.. mods.Take(NamesShown).Select(names.Of)], mods.Count > NamesShown ? Tr($"and {mods.Count - NamesShown} more") : null, kind, note);
}

/// <summary>Um perfil guardado.</summary>
/// <param name="view">Os perfis e os mods ligados agora, da mesma leitura.</param>
/// <param name="changed">Lê a lista de novo, depois de um perfil mudar de nome ou ser apagado, e deixa escolhido o do nome dado.</param>
public sealed partial class ProfileItem(IShell shell, IModKit kit, ProfileState state, ProfileOverview view, Func<string?, Task> changed) : ObservableObject
{
    private const int NamesShown = 5;

    public string Name => state.Profile.Name;

    private int ModsOn => state.Profile.Mods.Count(m => m.IsOn);

    /// <summary>Quantos mods o perfil tem ligados.</summary>
    public string Count => $"{ModsOn}";

    public string CountText => Plural(ModsOn, "mod", "mods");

    public string SavedText => Tr($"saved on {state.Profile.SavedAt.ToLocalTime():g}");

    /// <summary>Os mods ligados são os dele, ainda que um falte ou tenha sido atualizado.</summary>
    public bool IsInUse => state.IsCurrent || state.IsCurrentWithChanges;

    public bool CanUse => state.Plan is { Steps.Count: > 0 };

    /// <summary>Os mods ligados já são os dele, menos os que faltam: não há o que trocar, mas dá para procurá-los nos downloads.</summary>
    public bool CanSearch => state.Plan is { Steps.Count: 0, Missing.Count: > 0 };

    /// <summary>O que dois cliques nele fazem; nulo se nada, como no que já está em uso.</summary>
    public string? Tip => CanUse ? Tr("Double-click to switch to this profile") : CanSearch ? Tr("Double-click to find what's missing") : null;

    /// <summary>O que a troca faz, contado: "2 entram, 1 sai"; nulo se não há o que trocar.</summary>
    public string? ShortEffect => CanUse ? string.Join(", ", new[] { SwitchChange.Enters, SwitchChange.Leaves, SwitchChange.Moves }.Where(c => state.Plan!.Count(c) > 0).Select(c => TitleOf(c, state.Plan!.Count(c)))) : null;

    /// <summary>O que trocar para ele faria, ou por que não há o que trocar.</summary>
    public string Effect => ShortEffect is { } effect ? Tr($"Switching to it: {effect}.") : IsInUse ? Tr("This is the set that's on now.") : Tr("You can't switch to it now.");

    /// <summary>Se dá para voltar ao conjunto de agora depois da troca; nulo se não há o que trocar.</summary>
    public string? SavedNote => !CanUse ? null : view.Profiles.FirstOrDefault(p => p.IsCurrent) is { } current
        ? Tr($"The current set is saved in {current.Profile.Name}, and you can return to it whenever you want.")
        : Tr("The current set isn't saved in any profile. You can save it before switching.");

    /// <summary>Quantos mods estão ligados agora, se a troca os muda; senão, nulo.</summary>
    public string? Before => CanUse ? $"{view.ModsOn}" : null;

    /// <summary>Quantos ficam ligados com a troca. Sem uma, quantos são os do perfil.</summary>
    public string After => $"{AfterCount}";

    private int AfterCount => CanUse ? view.ModsOn + state.Plan!.Count(SwitchChange.Enters) - state.Plan.Count(SwitchChange.Leaves) : IsInUse ? view.ModsOn : ModsOn;

    public string AfterText => CanUse ? Plural(AfterCount, "mod on after the switch", "mods on after the switch")
        : IsInUse ? Plural(AfterCount, "mod on now, the one in this profile", "mods on now, the ones in this profile")
        : Plural(AfterCount, "mod on in this profile", "mods on in this profile");

    /// <summary>Uma coluna para cada coisa que a troca faz, e outra com os mods atualizados desde que o perfil foi guardado.</summary>
    public IReadOnlyList<ProfileChanges> Changes => state.Plan is not { } plan ? [] :
    [
        .. from kind in new[] { SwitchChange.Enters, SwitchChange.Leaves, SwitchChange.Moves }
           let mods = plan.Mods.Where(m => m.Change == kind).Select(m => m.Mod).ToList()
           where mods.Count > 0
           select ProfileChanges.Of(TitleOf(kind, mods.Count), mods, kit.Names, kind),
        .. plan.Changed is { Count: > 0 } updated ? [ProfileChanges.Of(Plural(updated.Count, "{0} updated", "{0} updated"), updated, kit.Names, null, Tr("Since the profile was saved. The current version is the one that counts."))] : Array.Empty<ProfileChanges>(),
    ];

    private static string TitleOf(SwitchChange kind, int count) => kind switch
    {
        SwitchChange.Enters => Plural(count, "{0} turned on", "{0} turned on"),
        SwitchChange.Leaves => Plural(count, "{0} turned off", "{0} turned off"),
        _ => Plural(count, "{0} moved", "{0} moved"),
    };

    public string? Problem => state.Problem;

    public string? MissingText => state.Plan is { Missing: { Count: > 0 } missing } ? Plural(missing.Count, "{0} mod is missing: {1}.", "{0} mods are missing: {1}.", Some(missing, kit.Names)) : null;

    /// <summary>O mesmo, na lista, sem dizer quais.</summary>
    public string? MissingTag => state.Plan is { Missing.Count: > 0 and var count } ? Plural(count, "{0} mod missing", "{0} mods missing") : null;

    /// <summary>O nome está sendo trocado.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    public partial bool IsRenaming { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RenameCommand))]
    public partial string NewName { get; set; } = "";

    /// <summary>Falta confirmar que é para apagar.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    public partial bool IsDeleting { get; set; }

    public bool IsIdle => !IsRenaming && !IsDeleting;

    private bool CanRename => !string.IsNullOrWhiteSpace(NewName);

    [RelayCommand]
    private Task UseAsync() => shell.SwitchProfileAsync(Name);

    [RelayCommand]
    private void StartRenaming()
    {
        NewName = Name;
        IsRenaming = true;
    }

    [RelayCommand(CanExecute = nameof(CanRename))]
    private async Task RenameAsync()
    {
        if (await shell.RunAsync(Tr("Renaming…"), cancellation => kit.RenameProfileAsync(Name, NewName, cancellation))) await changed(NewName.Trim());
    }

    [RelayCommand]
    private void StartDeleting() => IsDeleting = true;

    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (await shell.RunAsync(Tr("Deleting the profile…"), cancellation => kit.DeleteProfileAsync(Name, cancellation))) await changed(null);
    }

    [RelayCommand]
    private void GoBack() => IsRenaming = IsDeleting = false;

    private static string Some(IReadOnlyList<string> mods, ModNames names)
    {
        var shown = string.Join(", ", mods.Take(NamesShown).Select(names.Of));
        return mods.Count > NamesShown ? Tr($"{shown} and {mods.Count - NamesShown} more") : shown;
    }
}

/// <summary>Os conjuntos de mods guardados, e a troca de um para outro.</summary>
public sealed partial class ProfilesViewModel(IShell shell, IModKit kit) : PageViewModel(shell, kit)
{
    private ProfileOverview? _view;

    /// <summary>O nome que um perfil acabou de ganhar: na próxima leitura, é ele o escolhido.</summary>
    private string? _chosen;

    public override string Title => Tr("Profiles");

    public ObservableCollection<ProfileItem> Profiles { get; } = [];

    /// <summary>O perfil que aparece ao lado da lista.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Shortcuts))]
    public partial ProfileItem? Selected { get; set; }

    public override IReadOnlyList<Shortcut> Shortcuts => Selected is null ? base.Shortcuts : [new("F2", Tr("Rename"), RenameCommand), .. base.Shortcuts];

    /// <summary>Abre o campo do nome do perfil escolhido. Com ele já aberto, o que foi digitado continua.</summary>
    [RelayCommand]
    private void Rename()
    {
        if (Selected is { IsIdle: true } profile) profile.StartRenamingCommand.Execute(null);
    }

    /// <summary>O que impede as trocas, e os arquivos de perfil que não puderam ser lidos.</summary>
    public ObservableCollection<string> Problems { get; } = [];

    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    /// <summary>Quantos mods estão ligados, e de que perfil são.</summary>
    [ObservableProperty]
    public partial string CurrentText { get; set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string NewName { get; set; } = "";

    /// <summary>O nome já é de um perfil; nulo se está livre. Só se guarda por cima dele com <see cref="Replaces"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasClash))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string? Clash { get; set; }

    public bool HasClash => Clash is not null;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool Replaces { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLastSwitch))]
    public partial string? LastSwitchText { get; set; }

    [ObservableProperty]
    public partial string LastSwitchTitle { get; set; } = "";

    public bool HasLastSwitch => LastSwitchText is not null;

    [ObservableProperty]
    public partial bool CanUndo { get; set; }

    partial void OnNewNameChanged(string value)
    {
        Replaces = false;
        CheckClash();
    }

    private void CheckClash() => Clash = Kit.FindProfileName(NewName) is { } taken ? Tr($"There's already a profile called {taken}.") : null;

    private bool CanSave => !string.IsNullOrWhiteSpace(NewName) && (!HasClash || Replaces);

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        var name = "";
        if (!await Shell.RunAsync(Tr("Saving the profile…"), async cancellation => name = (await Kit.SaveProfileAsync(NewName, Replaces, cancellation)).Name)) return;
        NewName = "";
        await ReadAgainAsync();
        Shell.Tell(Tr($"The active mods are now saved in the profile {name}."));
    }

    [RelayCommand]
    private Task UndoAsync() => Shell.UndoSwitchAsync();

    /// <param name="chosen">O perfil que fica escolhido; nulo para continuar no de agora.</param>
    private Task ReadAgainAsync(string? chosen = null)
    {
        _chosen = chosen;
        Shell.ProfilesChanged();
        return ShowAsync();
    }

    protected override ProfileOverview? LastRead => _view;

    protected override Task<bool> LoadAsync(bool refresh) => Shell.RunAsync(Tr("Reading the profiles…"), async cancellation =>
    {
        var view = _view = await Kit.FindProfilesAsync(refresh, cancellation);
        // A lista larga o escolhido ao ser esvaziada.
        var before = _chosen ?? Selected?.Name;
        _chosen = null;
        Profiles.Clear();
        foreach (var state in view.Profiles) Profiles.Add(new ProfileItem(Shell, Kit, state, view, ReadAgainAsync));
        Selected = Profiles.FirstOrDefault(p => p.Name.Equals(before, StringComparison.OrdinalIgnoreCase)) ?? Profiles.FirstOrDefault(p => p.IsInUse) ?? Profiles.FirstOrDefault();
        Problems.Clear();
        foreach (var problem in ProblemsOf(view, Kit.Names)) Problems.Add(problem);
        IsEmpty = Profiles.Count == 0;
        CurrentText = TextOf(view);
        LastSwitchText = view.LastSwitch is not { } last ? null
            : Tr($"{(last.Record.IsFolders ? FolderText.Done(last.Record, Kit.Names) : last.Record.IsToggle ? ToggleText.Done(last.Record.Mods, Kit.Names) : Tr($"To the profile {last.Record.Profile}"))}, on {last.Record.StartedAt.ToLocalTime():g}.")
                + (last.Problem is null ? "" : " " + last.Problem);
        LastSwitchTitle = view.LastSwitch?.Record is { IsToggle: false, IsFolders: false } ? Tr("Last switch") : Tr("Last change");
        CanUndo = view.LastSwitch is { Problem: null };
        // Um perfil pode ter sido apagado ou mudado de nome desde que o nome foi digitado.
        CheckClash();
    });

    /// <summary>O que a tela diz no alto, e o que põe um ponto na aba dela.</summary>
    public static IEnumerable<string> ProblemsOf(ProfileOverview view, ModNames names) => new[] { view.Interruption }.OfType<string>().Concat(StillLoaded(view.StillLoaded, names)).Concat(view.Unreadable);

    private static string TextOf(ProfileOverview view)
    {
        if (view.Interruption is not null) return Plural(view.ModsOn, "{0} active mod now.", "{0} active mods now.");
        if (view.Profiles.FirstOrDefault(p => p.IsCurrent) is { } current)
        {
            return Plural(view.ModsOn, "{0} active mod now, as in the profile {1}.", "{0} active mods now, as in the profile {1}.", current.Profile.Name);
        }
        if (view.IsAlmostSaved)
        {
            return Plural(view.ModsOn, "{0} active mod now, as in the profile {1}, with the differences shown in it.", "{0} active mods now, as in the profile {1}, with the differences shown in it.",
                view.Profiles.First(p => p.IsCurrentWithChanges).Profile.Name);
        }
        return Plural(view.ModsOn, "{0} active mod now. This set isn't saved in any profile.", "{0} active mods now. This set isn't saved in any profile.");
    }

    private static IEnumerable<string> StillLoaded(IReadOnlyList<string> mods, ModNames names)
    {
        if (mods.Count == 0) yield break;
        yield return Plural(mods.Count, "{0} mod is in ~mods_disabled without {1} at the end of its file names, and the game probably still loads it: {2}.",
            "{0} mods are in ~mods_disabled without {1} at the end of their file names, and the game probably still loads them: {2}.", GameLayout.DisabledSuffix, string.Join(", ", names.ListOf(mods)));
    }
}

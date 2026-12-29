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

/// <summary>Um perfil guardado.</summary>
/// <param name="changed">Lê a lista de novo, depois de um perfil mudar de nome ou ser apagado.</param>
public sealed partial class ProfileItem(IShell shell, IModKit kit, ProfileState state, Func<Task> changed) : ObservableObject
{
    private const int NamesShown = 5;

    public string Name => state.Profile.Name;

    public string Contents => Plural(state.Profile.Mods.Count(m => m.IsOn), "{0} active mod · saved on {1}", "{0} active mods · saved on {1}", state.Profile.SavedAt.ToLocalTime().ToString("g", Language.Current.Culture));

    /// <summary>Os mods ligados são os dele, ainda que um falte ou tenha sido atualizado.</summary>
    public bool IsInUse => state.IsCurrent || state.IsCurrentWithChanges;

    public bool CanUse => state.Plan is { Steps.Count: > 0 };

    /// <summary>Os mods ligados já são os dele, menos os que faltam: não há o que trocar, mas dá para procurá-los nos downloads.</summary>
    public bool CanSearch => state.Plan is { Steps.Count: 0, Missing.Count: > 0 };

    /// <summary>O que trocar para ele faria, ou por que não dá.</summary>
    public string? Effect
    {
        get
        {
            if (state.Plan is not { Steps.Count: > 0 } plan) return null;
            var parts = new List<string>();
            if (plan.Count(SwitchChange.Enters) is > 0 and var entering) parts.Add(Plural(entering, "{0} turned on", "{0} turned on"));
            if (plan.Count(SwitchChange.Leaves) is > 0 and var leaving) parts.Add(Plural(leaving, "{0} turned off", "{0} turned off"));
            if (plan.Count(SwitchChange.Moves) is > 0 and var moving) parts.Add(Plural(moving, "{0} moved", "{0} moved"));
            return Tr($"Switching to it: {string.Join(", ", parts)}.");
        }
    }

    public string? Problem => state.Problem;

    public string? MissingText => state.Plan is { Missing: { Count: > 0 } missing } ? Plural(missing.Count, "{0} mod is missing: {1}.", "{0} mods are missing: {1}.", Some(missing, kit.Names)) : null;

    public string? ChangedText => state.Plan is { Changed: { Count: > 0 } updated } ? Plural(updated.Count, "{0} mod was updated since it was saved: {1}.", "{0} mods were updated since it was saved: {1}.", Some(updated, kit.Names)) : null;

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
        if (await shell.RunAsync(Tr("Renaming…"), cancellation => kit.RenameProfileAsync(Name, NewName, cancellation))) await changed();
    }

    [RelayCommand]
    private void StartDeleting() => IsDeleting = true;

    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (await shell.RunAsync(Tr("Deleting the profile…"), cancellation => kit.DeleteProfileAsync(Name, cancellation))) await changed();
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

    public override string Title => Tr("Profiles");

    public ObservableCollection<ProfileItem> Profiles { get; } = [];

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

    private Task ReadAgainAsync()
    {
        Shell.ProfilesChanged();
        return ShowAsync();
    }

    protected override ProfileOverview? LastRead => _view;

    protected override Task<bool> LoadAsync(bool refresh) => Shell.RunAsync(Tr("Reading the profiles…"), async cancellation =>
    {
        var view = _view = await Kit.FindProfilesAsync(refresh, cancellation);
        Profiles.Clear();
        foreach (var state in view.Profiles) Profiles.Add(new ProfileItem(Shell, Kit, state, ReadAgainAsync));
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

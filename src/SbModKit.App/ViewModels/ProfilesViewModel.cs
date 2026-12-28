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

    public string Contents => $"{Counted.Of(state.Profile.Mods.Count(m => m.IsOn), "mod ligado", "mods ligados")} · guardado em {state.Profile.SavedAt.ToLocalTime():dd/MM/yyyy HH:mm}";

    /// <summary>Os mods ligados são os dele, ainda que um falte ou tenha sido atualizado.</summary>
    public bool IsInUse => state.IsCurrent || state.IsCurrentWithChanges;

    public bool CanUse => state.Plan is { Steps.Count: > 0 };

    /// <summary>Os mods ligados já são os dele, menos os que faltam: não há o que trocar, mas dá para procurá-los nos downloads.</summary>
    public bool CanSearch => state.Plan is { Steps.Count: 0, Missing.Count: > 0 };

    /// <summary>O que trocar para ele faria, ou por que não dá.</summary>
    public string? Effect => state.Plan is { Steps.Count: > 0 } plan
        ? "Trocar para ele: " + string.Join(", ", new[]
        {
            Part(plan.Count(SwitchChange.Enters), "entra", "entram"), Part(plan.Count(SwitchChange.Leaves), "sai", "saem"), Part(plan.Count(SwitchChange.Moves), "muda de lugar", "mudam de lugar"),
        }.OfType<string>()) + "."
        : null;

    public string? Problem => state.Problem;

    public string? MissingText => state.Plan is { Missing: { Count: > 0 } missing } ? $"{(missing.Count == 1 ? "Falta 1 mod" : $"Faltam {missing.Count} mods")}: {Some(missing, kit.Names)}." : null;

    public string? ChangedText => state.Plan is { Changed: { Count: > 0 } updated } ? $"{Counted.Of(updated.Count, "mod foi atualizado", "mods foram atualizados")} desde que ele foi guardado: {Some(updated, kit.Names)}." : null;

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
        if (await shell.RunAsync("Mudando o nome…", cancellation => kit.RenameProfileAsync(Name, NewName, cancellation))) await changed();
    }

    [RelayCommand]
    private void StartDeleting() => IsDeleting = true;

    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (await shell.RunAsync("Apagando o perfil…", cancellation => kit.DeleteProfileAsync(Name, cancellation))) await changed();
    }

    [RelayCommand]
    private void GoBack() => IsRenaming = IsDeleting = false;

    private static string? Part(int count, string one, string many) => count == 0 ? null : $"{count} {(count == 1 ? one : many)}";

    private static string Some(IReadOnlyList<string> mods, ModNames names) => string.Join(", ", mods.Take(NamesShown).Select(names.Of)) + (mods.Count > NamesShown ? $" e mais {mods.Count - NamesShown}" : "");
}

/// <summary>Os conjuntos de mods guardados, e a troca de um para outro.</summary>
public sealed partial class ProfilesViewModel(IShell shell, IModKit kit) : PageViewModel(shell, kit)
{
    public override string Title => "Perfis";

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

    private void CheckClash() => Clash = Kit.FindProfileName(NewName) is { } taken ? $"Já existe um perfil chamado {taken}." : null;

    private bool CanSave => !string.IsNullOrWhiteSpace(NewName) && (!HasClash || Replaces);

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        var name = "";
        if (!await Shell.RunAsync("Guardando o perfil…", async cancellation => name = (await Kit.SaveProfileAsync(NewName, Replaces, cancellation)).Name)) return;
        NewName = "";
        await ReadAgainAsync();
        Shell.Tell($"Os mods ligados agora estão guardados no perfil {name}.");
    }

    [RelayCommand]
    private Task UndoAsync() => Shell.UndoSwitchAsync();

    private Task ReadAgainAsync()
    {
        Invalidate();
        return ShowAsync();
    }

    protected override Task<bool> LoadAsync(bool refresh) => Shell.RunAsync("Lendo os perfis…", async cancellation =>
    {
        var view = await Kit.FindProfilesAsync(refresh, cancellation);
        Profiles.Clear();
        foreach (var state in view.Profiles) Profiles.Add(new ProfileItem(Shell, Kit, state, ReadAgainAsync));
        Problems.Clear();
        foreach (var problem in new[] { view.Interruption }.OfType<string>().Concat(StillLoaded(view.StillLoaded, Kit.Names)).Concat(view.Unreadable)) Problems.Add(problem);
        IsEmpty = Profiles.Count == 0;
        CurrentText = TextOf(view);
        LastSwitchText = view.LastSwitch is { } last
            ? $"{(last.Record.IsFolders ? FolderText.Done(last.Record, Kit.Names) : last.Record.IsToggle ? ToggleText.Done(last.Record.Mods, Kit.Names) : $"Para o perfil {last.Record.Profile}")}, em {last.Record.StartedAt.ToLocalTime():dd/MM/yyyy HH:mm}.{(last.Problem is null ? "" : " " + last.Problem)}"
            : null;
        LastSwitchTitle = view.LastSwitch?.Record is { IsToggle: false, IsFolders: false } ? "Última troca" : "Última mudança";
        CanUndo = view.LastSwitch is { Problem: null };
        // Um perfil pode ter sido apagado ou mudado de nome desde que o nome foi digitado.
        CheckClash();
    });

    private static string TextOf(ProfileOverview view)
    {
        var on = Counted.Of(view.ModsOn, "mod ligado", "mods ligados") + " agora";
        if (view.Interruption is not null) return $"{on}.";
        return view.Profiles.FirstOrDefault(p => p.IsCurrent) is { } current
            ? $"{on}, como no perfil {current.Profile.Name}."
            : view.IsAlmostSaved
                ? $"{on}, como no perfil {view.Profiles.First(p => p.IsCurrentWithChanges).Profile.Name}, com as diferenças que aparecem nele."
                : $"{on}. Este conjunto não está guardado em nenhum perfil.";
    }

    private static IEnumerable<string> StillLoaded(IReadOnlyList<string> mods, ModNames names)
    {
        if (mods.Count == 0) yield break;
        yield return $"{Counted.Of(mods.Count, "mod está", "mods estão")} em ~mods_disabled sem {GameLayout.DisabledSuffix} no fim do nome dos arquivos, e o jogo provavelmente ainda {(mods.Count == 1 ? "o" : "os")} carrega: {string.Join(", ", names.ListOf(mods))}.";
    }
}

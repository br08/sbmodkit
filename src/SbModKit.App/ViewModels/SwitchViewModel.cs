using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Merge;
using SbModKit.Workspace;

namespace SbModKit.App.ViewModels;

/// <summary>Os mods que mudam do mesmo jeito.</summary>
/// <param name="Kind">O que acontece com eles; nulo se nem entram nem saem.</param>
public sealed record SwitchGroup(string Title, IReadOnlyList<string> Names, SwitchChange? Kind = null)
{
    /// <summary>O sinal que a tela desenha antes de cada nome; nulo se nenhum.</summary>
    public bool? Enters => Kind switch
    {
        SwitchChange.Enters => true,
        SwitchChange.Leaves => false,
        _ => null,
    };
}

/// <summary>
/// O plano de uma troca de perfil, de ligar ou desligar mods, de dar às pastas o nome deles, ou de desfazer uma dessas
/// mudanças. Como na instalação, nada é escrito na pasta do jogo até o usuário ver o plano e confirmar (§4.2, regra 1).
/// </summary>
/// <param name="root">Pasta do jogo, para encurtar os caminhos.</param>
/// <param name="save">Guarda o conjunto de agora com um nome; falso se não conseguiu.</param>
/// <param name="names">Como chamar os mods.</param>
public sealed partial class SwitchViewModel(SwitchPreview preview, GameLayout game, Func<Task> confirm, Func<string, Task<bool>> save, Action close, ModNames names) : ObservableObject, IConfirmation
{
    private readonly SwitchPlan _plan = preview.Plan;

    public string Title => _plan switch
    {
        { IsFolders: true, IsUndo: true } => _plan.Rename is null ? Tr("Undo the change to the folder names") : Tr("Undo the renaming"),
        { Rename: { } rename } => Tr($"Rename {names.Of(rename.File)} to {preview.NewName}"),
        { IsFolders: true } => Tr("Name the folders after the mods"),
        { IsToggle: true, IsUndo: true } => Tr("Undo the last change"),
        _ when preview.Unmerged is { } package => UnmergeText.ToDo(package, names),
        { IsToggle: true } => ToggleText.ToDo(_plan.Mods, names),
        { IsUndo: true } => Tr("Undo the profile switch"),
        _ => Tr($"Switch to the profile {_plan.Profile}"),
    };

    public string HoldText => _plan switch
    {
        { IsUndo: true } => Tr("Hold to undo"),
        _ when preview.Unmerged is not null => Tr("Hold to undo the merge"),
        { Rename: not null } => Tr("Hold to rename"),
        { IsFolders: true } => Tr("Hold to rename the folders"),
        { IsToggle: false } => Tr("Hold to switch"),
        _ => _plan.Count(SwitchChange.Enters) > 0 ? Tr("Hold to turn on") : Tr("Hold to turn off"),
    };

    /// <summary>O que muda em outros mods e, numa troca de perfil, no que o resultado não vai ser igual ao que foi guardado.</summary>
    public IReadOnlyList<string> Notes { get; } =
    [
        .. preview.Notes,
        .. preview.Search is { } search ? MissingText.NotesOf(search, names) : [],
        .. NotesOf([.. preview.Missing.Where(m => m.Archives.Count > 0)], game, names, preview.Search),
        .. NotesOf([.. preview.Missing.Where(m => m.Archives.Count == 0)], game, names, preview.Search),
        .. preview.Plan.Changed.Count == 0 ? (IEnumerable<string>)[] :
        [
            Plural(preview.Plan.Changed.Count, "{0} mod was updated after the profile was saved, and the current version is used: {1}.",
                "{0} mods were updated after the profile was saved, and the current versions are used: {1}.", NamesOf(preview.Plan.Changed, names)),
        ],
    ];

    /// <summary>
    /// Primeiro o que entra: costuma ser a lista que interessa, e a do que sai pode ser longa. Vazio ao ligar ou desligar um
    /// mod só: o título já diz qual é. Ao desfazer uma junção, ele só diz o pacote.
    /// </summary>
    public IReadOnlyList<SwitchGroup> Groups { get; } = preview is { Unmerged: null, Plan: { IsToggle: true, IsUndo: false, Mods.Count: 1 } } ? [] :
        preview.Plan.IsFolders ? [GroupOfFolders(FolderText.Lines(preview.Plan, game))] :
    [
        .. from kind in new[] { SwitchChange.Enters, SwitchChange.Moves, SwitchChange.Leaves }
           let mods = preview.Plan.Mods.Where(m => m.Change == kind).Select(m => m.Mod).ToList()
           where mods.Count > 0
           select new SwitchGroup(TitleOf(kind, mods.Count), SortedNames(mods, names), kind),
    ];

    /// <summary>De que arquivo baixado vem cada mod que faltava; nulo se nenhum vem.</summary>
    public SwitchGroup? Downloads { get; } = preview.Plan.Downloads.Count == 0 ? null : GroupOfDownloads(preview.Plan, names);

    public string FilesHeader { get; } = preview.Plan.EmptyFolders.Count == 0
        ? Tr($"See each file ({preview.Plan.Moves.Count() + preview.Plan.Copies.Count()})")
        : Tr($"See each file ({preview.Plan.Moves.Count() + preview.Plan.Copies.Count()}) and each folder that's left empty ({preview.Plan.EmptyFolders.Count})");

    public string FilesText { get; } = string.Join('\n', preview.Plan.Moves.Select(m => $"{Path.GetRelativePath(game.Paks, m.Source)}  →  {Path.GetRelativePath(game.Paks, m.Target)}")
        .Concat(preview.Plan.Copies.Select(c => preview.Plan.IsUndo
            ? Tr($"deletes {Path.GetRelativePath(game.Paks, c.File)}, which is still in {Path.GetFileName(c.Archive)}")
            : $"{Path.GetFileName(c.Archive)}  →  {Path.GetRelativePath(game.Paks, c.File)}"))
        .Concat(preview.Plan.EmptyFolders.Select(f => Tr($"removes the empty folder {Path.GetRelativePath(game.Paks, f)}"))));

    public string Promise => _plan.IsFolders ? FolderText.Promise : preview.Unmerged is not null ? UnmergeText.Promise : _plan is { IsToggle: true, IsUndo: false } ? ToggleText.Promise
        : MissingText.Promise(_plan, Tr("the Profiles screen"));

    /// <summary>O conjunto de agora se perderia depois de outra troca: a janela oferece guardá-lo.</summary>
    [ObservableProperty]
    public partial bool OffersSave { get; set; } = !preview.IsSaved && !preview.Plan.IsUndo;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string SaveName { get; set; } = "";

    /// <summary>O recado que chegou com a janela aberta: a faixa do alto da tela fica apagada atrás dela.</summary>
    [ObservableProperty]
    public partial Notice? Notice { get; set; }

    [ObservableProperty]
    public partial Notice? GameNotice { get; set; }

    private bool CanSave => !string.IsNullOrWhiteSpace(SaveName);

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (await save(SaveName)) OffersSave = false;
    }

    [RelayCommand]
    private Task ConfirmAsync() => confirm();

    [RelayCommand]
    private void Cancel() => close();

    private static SwitchGroup GroupOfFolders(IReadOnlyList<string> lines) => new(Plural(lines.Count, "{0} folder is renamed", "{0} folders are renamed"), lines);

    /// <summary>De que arquivo baixado vem cada mod que faltava ou, ao desfazer, em qual ele continua.</summary>
    private static SwitchGroup GroupOfDownloads(SwitchPlan plan, ModNames names) => new(
        plan.IsUndo ? Plural(plan.Downloads.Count, "{0} mod leaves the game and stays in the downloads", "{0} mods leave the game and stay in the downloads")
            : Plural(plan.Downloads.Count, "{0} missing mod comes from the downloads", "{0} missing mods come from the downloads"),
        [.. plan.Downloads.Select(d => (Mod: names.Of(d.Mod), File: Path.GetFileName(d.Archive))).Select(d => plan.IsUndo ? Tr($"{d.Mod}, in {d.File}") : Tr($"{d.Mod}, from {d.File}")).Order(StringComparer.OrdinalIgnoreCase)]);

    /// <summary>Um aviso só para todos: um perfil antigo pode ter dezenas de mods faltando.</summary>
    /// <param name="missing">Todos com um arquivo compactado, ou todos sem.</param>
    /// <param name="search">O que se achou nos downloads; nulo se ninguém procurou.</param>
    private static IEnumerable<string> NotesOf(IReadOnlyList<MissingMod> missing, GameLayout game, ModNames names, MissingSearch? search)
    {
        // Dos que têm mais de uma versão nos downloads, o aviso é outro.
        missing = [.. missing.Where(m => search is null || search.Unsure.All(u => u.Mod != m.Mod))];
        if (missing.Count == 0) yield break;
        if (missing[0].Archives.Count == 0)
        {
            var absent = NamesOf(missing.Select(m => m.Mod), names);
            yield return search is null
                ? Plural(missing.Count, "{1} is no longer in ~mods or ~mods_disabled. The switch is made without it.",
                    "{0} mods are no longer in ~mods or ~mods_disabled, and the switch is made without them: {1}.", absent)
                : Plural(missing.Count, "{1} is no longer in ~mods or ~mods_disabled, nor in the downloads. The switch is made without it.",
                    "{0} mods are no longer in ~mods or ~mods_disabled, nor in the downloads. The switch is made without them: {1}.", absent);
            yield break;
        }
        yield return missing is [var only]
            ? Tr($"{names.Of(only.Mod)} only appears compressed, in {Archive(only)}. The switch doesn't extract files: if you want the mod, extract it first.")
            : Tr($"{missing.Count} mods only appear compressed: {string.Join(", ", missing.Select(m => $"{names.Of(m.Mod)} ({Archive(m)})"))}. The switch doesn't extract files: if you want the mods, extract them first.");

        string Archive(MissingMod mod) => Path.GetRelativePath(game.Paks, mod.Archives[0]);
    }

    private static string TitleOf(SwitchChange kind, int count) => kind switch
    {
        SwitchChange.Enters => Plural(count, "{0} mod becomes active", "{0} mods become active"),
        SwitchChange.Leaves => Plural(count, "{0} mod stops being active", "{0} mods stop being active"),
        _ => Plural(count, "{0} mod changes folder or name", "{0} mods change folder or name"),
    };

    private static IReadOnlyList<string> SortedNames(IEnumerable<string> mods, ModNames names) => [.. names.ListOf(mods.Order(StringComparer.OrdinalIgnoreCase)).Order(StringComparer.OrdinalIgnoreCase)];

    private static string NamesOf(IEnumerable<string> mods, ModNames names) => string.Join(", ", SortedNames(mods, names));
}

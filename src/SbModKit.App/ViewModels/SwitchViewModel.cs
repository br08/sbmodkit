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
public sealed record SwitchGroup(string Title, string Mods);

/// <summary>
/// O plano de uma troca de perfil, de ligar ou desligar mods, de dar às pastas o nome deles, ou de desfazer uma dessas
/// mudanças. Como na instalação, nada é escrito na pasta do jogo até o usuário ver o plano e confirmar (§4.2, regra 1).
/// </summary>
/// <param name="root">Pasta do jogo, para encurtar os caminhos.</param>
/// <param name="save">Guarda o conjunto de agora com um nome; falso se não conseguiu.</param>
/// <param name="names">Como chamar os mods.</param>
public sealed partial class SwitchViewModel(SwitchPreview preview, GameLayout game, Func<Task> confirm, Func<string, Task<bool>> save, Action close, ModNames names) : ObservableObject
{
    private readonly SwitchPlan _plan = preview.Plan;

    public string Title => _plan switch
    {
        { IsFolders: true, IsUndo: true } => _plan.Rename is null ? "Desfazer a mudança do nome das pastas" : "Desfazer a mudança de nome",
        { Rename: { } rename } => $"Mudar o nome do {names.Of(rename.File)} para {preview.NewName}",
        { IsFolders: true } => "Dar às pastas o nome dos mods",
        { IsToggle: true, IsUndo: true } => "Desfazer a última mudança",
        _ when preview.Unmerged is { } package => UnmergeText.ToDo(package, names),
        { IsToggle: true } => ToggleText.ToDo(_plan.Mods, names),
        { IsUndo: true } => "Desfazer a troca de perfil",
        _ => $"Trocar para o perfil {_plan.Profile}",
    };

    public string Action => _plan switch
    {
        { IsUndo: true } => "Desfazer",
        _ when preview.Unmerged is not null => "Desfazer a junção",
        { Rename: not null } => "Mudar o nome",
        { IsFolders: true } => "Mudar as pastas",
        { IsToggle: false } => "Trocar",
        _ => _plan.Count(SwitchChange.Enters) > 0 ? "Ligar" : "Desligar",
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
            $"{Counted.Of(preview.Plan.Changed.Count, "mod foi atualizado", "mods foram atualizados")} depois que o perfil foi guardado, e vale a versão de agora: {ListOf(preview.Plan.Changed, names)}.",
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
           select new SwitchGroup(TitleOf(kind, mods.Count), ListOf(mods, names)),
        .. preview.Plan.Downloads.Count == 0 ? (IEnumerable<SwitchGroup>)[] : [GroupOfDownloads(preview.Plan, names)],
    ];

    public string FilesHeader { get; } = $"Ver cada arquivo ({preview.Plan.Moves.Count() + preview.Plan.Copies.Count()})"
        + (preview.Plan.EmptyFolders.Count == 0 ? "" : $" e cada pasta que fica vazia ({preview.Plan.EmptyFolders.Count})");

    public string FilesText { get; } = string.Join('\n', preview.Plan.Moves.Select(m => $"{Path.GetRelativePath(game.Paks, m.Source)}  →  {Path.GetRelativePath(game.Paks, m.Target)}")
        .Concat(preview.Plan.Copies.Select(c => preview.Plan.IsUndo
            ? $"apaga {Path.GetRelativePath(game.Paks, c.File)}, que continua em {Path.GetFileName(c.Archive)}"
            : $"{Path.GetFileName(c.Archive)}  →  {Path.GetRelativePath(game.Paks, c.File)}"))
        .Concat(preview.Plan.EmptyFolders.Select(f => $"tira a pasta vazia {Path.GetRelativePath(game.Paks, f)}")));

    public string Promise => _plan.IsFolders ? FolderText.Promise : preview.Unmerged is not null ? UnmergeText.Promise : _plan is { IsToggle: true, IsUndo: false } ? ToggleText.Promise
        : MissingText.Promise(_plan, "a tela Perfis");

    /// <summary>O conjunto de agora se perderia depois de outra troca: a janela oferece guardá-lo.</summary>
    [ObservableProperty]
    public partial bool OffersSave { get; set; } = !preview.IsSaved && !preview.Plan.IsUndo;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string SaveName { get; set; } = "";

    /// <summary>O recado que chegou com a janela aberta: a faixa do alto da tela fica apagada atrás dela.</summary>
    [ObservableProperty]
    public partial Notice? Notice { get; set; }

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

    private static SwitchGroup GroupOfFolders(IReadOnlyList<string> lines) => new(Counted.Of(lines.Count, "pasta muda de nome", "pastas mudam de nome"), string.Join('\n', lines));

    /// <summary>De que arquivo baixado vem cada mod que faltava ou, ao desfazer, em qual ele continua.</summary>
    private static SwitchGroup GroupOfDownloads(SwitchPlan plan, ModNames names) => new(
        plan.IsUndo ? Counted.Of(plan.Downloads.Count, "mod sai do jogo e continua nos downloads", "mods saem do jogo e continuam nos downloads")
            : Counted.Of(plan.Downloads.Count, "mod que faltava vem dos downloads", "mods que faltavam vêm dos downloads"),
        string.Join('\n', plan.Downloads.Select(d => $"{names.Of(d.Mod)}, {(plan.IsUndo ? "em" : "de")} {Path.GetFileName(d.Archive)}").Order(StringComparer.OrdinalIgnoreCase)));

    /// <summary>Um aviso só para todos: um perfil antigo pode ter dezenas de mods faltando.</summary>
    /// <param name="missing">Todos com um arquivo compactado, ou todos sem.</param>
    /// <param name="search">O que se achou nos downloads; nulo se ninguém procurou.</param>
    private static IEnumerable<string> NotesOf(IReadOnlyList<MissingMod> missing, GameLayout game, ModNames names, MissingSearch? search)
    {
        // Dos que têm mais de uma versão nos downloads, o aviso é outro.
        missing = [.. missing.Where(m => search is null || search.Unsure.All(u => u.Mod != m.Mod))];
        if (missing.Count == 0) yield break;
        var one = missing.Count == 1;
        if (missing[0].Archives.Count == 0)
        {
            var places = "~mods nem em ~mods_disabled" + (search is null ? "" : ", e também não nos downloads");
            yield return one
                ? $"{names.Of(missing[0].Mod)} não está mais em {places}. A troca é feita sem ele."
                : $"{missing.Count} mods não estão mais em {places}{(search is null ? ", e a" : ". A")} troca é feita sem eles: {ListOf(missing.Select(m => m.Mod), names)}.";
            yield break;
        }
        yield return (one
            ? $"{names.Of(missing[0].Mod)} só aparece compactado, em {Archive(missing[0])}."
            : $"{missing.Count} mods só aparecem compactados: {string.Join(", ", missing.Select(m => $"{names.Of(m.Mod)} ({Archive(m)})"))}.")
            + $" A troca não extrai arquivos: se quiser {(one ? "o mod, extraia-o" : "os mods, extraia-os")} antes.";

        string Archive(MissingMod mod) => Path.GetRelativePath(game.Paks, mod.Archives[0]);
    }

    private static string TitleOf(SwitchChange kind, int count) => kind switch
    {
        SwitchChange.Enters => Counted.Of(count, "mod passa a valer", "mods passam a valer"),
        SwitchChange.Leaves => Counted.Of(count, "mod deixa de valer", "mods deixam de valer"),
        _ => Counted.Of(count, "mod muda de pasta ou de nome", "mods mudam de pasta ou de nome"),
    };

    private static string ListOf(IEnumerable<string> mods, ModNames names) => string.Join(", ", names.ListOf(mods.Order(StringComparer.OrdinalIgnoreCase)).Order(StringComparer.OrdinalIgnoreCase));
}

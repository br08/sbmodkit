using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SbModKit.Core.Domain;
using SbModKit.Workspace;

namespace SbModKit.App.ViewModels;

/// <summary>
/// A pergunta feita antes de trocar para um perfil de que faltam mods: procurá-los na pasta de downloads, ou trocar sem
/// eles. Responder não muda nada no jogo: a confirmação da troca vem depois.
/// </summary>
/// <param name="preview">O que a troca faria sem procurar.</param>
/// <param name="folder">A pasta de downloads; nula se o programa não sabe qual é, e aí ele a pede antes de procurar.</param>
/// <param name="search">Procura e mostra a confirmação com o que achou.</param>
/// <param name="goOn">Mostra a confirmação da troca sem os mods que faltam.</param>
public sealed partial class MissingViewModel(SwitchPreview preview, string? folder, ModNames names, Func<Task> search, Func<Task> goOn, Action close) : ObservableObject
{
    public string Title { get; } = MissingText.Title(preview.Missing.Count, preview.Plan.Profile);

    public IReadOnlyList<string> Mods { get; } = [.. names.ListOf(preview.Missing.Select(m => m.Mod)).Order(StringComparer.OrdinalIgnoreCase)];

    public string Question { get; } = MissingText.Question(preview.Missing.Count, folder);

    public string SearchText { get; } = folder is null ? Tr("Choose the folder and search…") : Tr("Search the downloads");

    /// <summary>Falso se os mods ligados já são os do perfil: sem os que faltam, não há o que trocar.</summary>
    public bool CanGoOn { get; } = preview.Plan.Steps.Count > 0;

    public string GoOnText { get; } = Plural(preview.Missing.Count, "Switch without it", "Switch without them");

    /// <summary>O recado que chegou com a janela aberta, como o de uma pasta que não existe mais.</summary>
    [ObservableProperty]
    public partial Notice? Notice { get; set; }

    [RelayCommand]
    private Task SearchAsync() => search();

    [RelayCommand]
    private Task GoOnAsync() => goOn();

    [RelayCommand]
    private void Cancel() => close();
}

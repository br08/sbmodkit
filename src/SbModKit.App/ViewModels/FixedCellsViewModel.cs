using CommunityToolkit.Mvvm.ComponentModel;
using SbModKit.Core.Domain;
using SbModKit.Core.Json;
using SbModKit.Core.Values;
using SbModKit.Diff;
using SbModKit.Merge;

namespace SbModKit.App.ViewModels;

/// <summary>Uma célula malformada e como ela vai para o pacote.</summary>
public sealed record FixedCellItem(string Address, string Text)
{
    /// <summary>O conteúdo da célula em árvore; nulo se ela está malformada e só dá para mostrar o texto.</summary>
    public OutlineViewModel? Outline => JsonText.ToCell(Text) is JsonCellNode cell ? new OutlineViewModel(OutlineNode.Of(null, cell).Children) : null;
}

/// <summary>As células malformadas que o pacote conserta, com a chave que as deixa como estão no mod.</summary>
/// <param name="cells">Cada célula, com o ID do mod; sem ele quando só há um.</param>
/// <param name="isOn">O pacote sai com elas consertadas.</param>
/// <param name="switched">Avisa que a chave mudou.</param>
/// <param name="names">Como chamar os mods; sem ela, pelo nome dos arquivos.</param>
public sealed partial class FixedCellsViewModel(IEnumerable<(string? Mod, FixedCell Cell)> cells, bool isOn, Action switched, ModNames? names = null) : ObservableObject
{
    private readonly IReadOnlyList<(string? Mod, FixedCell Cell)> _cells = [.. cells];

    /// <summary>Consertadas ou, com a chave desligada, como estão no mod.</summary>
    public IReadOnlyList<FixedCellItem> Cells =>
        [.. _cells.Select(c => new FixedCellItem((c.Mod is null ? "" : $"{(names ?? ModNames.None).Of(c.Mod)}: ") + ChangeText.Address(c.Cell.Path), IsOn ? c.Cell.Text : c.Cell.Original))];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Cells), nameof(Title), nameof(Text))]
    public partial bool IsOn { get; set; } = isOn;

    public int Count => _cells.Count;

    public string Title => IsOn ? Plural(Count, "{0} repaired cell", "{0} repaired cells") : Plural(Count, "{0} malformed cell", "{0} malformed cells");

    public string Text => Tr("The author closed the list too soon, and the game discards the whole cell, with everything it would do.") + " "
        + (IsOn ? Tr("In the package, the parts come out in a single list.") : Tr("In the package, it stays as it is in the mod, and the game keeps discarding it."));

    partial void OnIsOnChanged(bool value) => switched();
}

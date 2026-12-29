using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using SbModKit.Core.Domain;

namespace SbModKit.App.ViewModels;

/// <summary>
/// Uma árvore mostrada como um YAML, em que cada nó abre e fecha. As linhas visíveis ficam numa lista só, com o recuo de
/// cada uma: o que está fechado não existe na tela, e uma árvore pode ter centenas de nós.
/// </summary>
public sealed class OutlineViewModel
{
    /// <summary>Até quantas linhas a árvore abre sozinha.</summary>
    private const int Room = 25;

    public OutlineViewModel(IReadOnlyList<OutlineNode> nodes, int room = Room)
    {
        foreach (var node in nodes) Rows.Add(new OutlineRow(this, node, 0));
        // Abre um nível inteiro por vez, para irmãos não aparecerem uns abertos e outros fechados sem motivo.
        while (Rows.Where(r => r.CanOpen && !r.IsOpen).ToList() is { Count: > 0 } closed && Rows.Count + closed.Sum(r => r.Node.Children.Count) <= room)
        {
            foreach (var row in closed) row.IsOpen = true;
        }
    }

    public ObservableCollection<OutlineRow> Rows { get; } = [];

    internal void Open(OutlineRow row)
    {
        var at = Rows.IndexOf(row);
        foreach (var child in row.Node.Children) Rows.Insert(++at, new OutlineRow(this, child, row.Depth + 1));
    }

    internal void Close(OutlineRow row)
    {
        var next = Rows.IndexOf(row) + 1;
        while (next < Rows.Count && Rows[next].Depth > row.Depth) Rows.RemoveAt(next);
    }
}

/// <summary>Uma linha da árvore. O texto vem em partes, para cada uma ter a sua cor.</summary>
public sealed partial class OutlineRow(OutlineViewModel owner, OutlineNode node, int depth) : ObservableObject
{
    public OutlineNode Node { get; } = node;

    public int Depth { get; } = depth;

    public Thickness Margin { get; } = new(depth * 20, 0, 0, 0);

    public bool CanOpen => Node.Children.Count > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Note))]
    public partial bool IsOpen { get; set; }

    public string Added => Node.Mark == ChangeKind.Added ? "+ " : "";

    public string Removed => Node.Mark == ChangeKind.Removed ? "− " : "";

    /// <summary>O que o sinal quer dizer; nulo se não há sinal.</summary>
    public string? MarkTip => Node.Mark switch { ChangeKind.Added => Tr("The mod adds this"), ChangeKind.Removed => Tr("The mod removes this"), _ => null };

    public string Key => Node.Key is null ? "" : Node.Key + (Node.Value is not null || (CanOpen && Node.Note is null) ? ": " : "");

    public string Before => Node.Before is null ? "" : Node.Before + " → ";

    public string Value => Node.Value ?? "";

    /// <summary>O valor é novo, no lugar do que o jogo tem.</summary>
    public bool IsChange => Node.Before is not null;

    /// <summary>Os números têm letra própria.</summary>
    public bool IsNumber => double.TryParse(Value, NumberStyles.Float, CultureInfo.InvariantCulture, out _);

    /// <summary>A nota do nó; num nó fechado que é só uma chave, quantos itens há dentro.</summary>
    public string Note => Node switch
    {
        { Note: { } note } => (Node.Key ?? Node.Value) is null ? note : "  " + note,
        { Value: null } when CanOpen && !IsOpen => Plural(Node.Children.Count, "{0} item", "{0} items"),
        _ => "",
    };

    partial void OnIsOpenChanged(bool value)
    {
        if (value) owner.Open(this);
        else owner.Close(this);
    }
}

namespace SbModKit.App.ViewModels;

public enum DiagramLook
{
    /// <summary>O mod que vale: branco, com um anel.</summary>
    Winner,

    /// <summary>Um arquivo, com o contorno azul.</summary>
    File,

    /// <summary>Um mod que não vale: apagado.</summary>
    Loser,

    /// <summary>Um mod que entra numa junção: branco, com o nome em cima.</summary>
    Chosen,

    /// <summary>O pacote que ainda não existe: apagado, com o nome na cor do texto.</summary>
    Package,
}

/// <summary>Uma coisa do desenho: um mod ou um arquivo.</summary>
/// <param name="Row">A faixa em que ela fica, de cima para baixo.</param>
/// <param name="Icon">O nome do desenho no <c>App.axaml</c>; nulo no "e mais 3", que é só texto.</param>
/// <param name="Note">A linha embaixo do nome.</param>
public sealed record DiagramNode(int Row, DiagramLook Look, string? Icon, string Title, string? Note = null, string? Tip = null)
{
    /// <summary>A etiqueta em cima do nome.</summary>
    public string? Badge { get; init; }

    /// <summary>A linha de baixo diz algo que merece atenção.</summary>
    public bool IsDisputed { get; init; }

    public bool HasIcon => Icon is not null;

    public bool IsWinner => Look == DiagramLook.Winner;

    public bool IsLoser => Look == DiagramLook.Loser;

    public bool IsFile => Look == DiagramLook.File;

    public bool IsChosen => Look == DiagramLook.Chosen;

    /// <summary>O hexágono sai apagado.</summary>
    public bool IsDim => Look is DiagramLook.Loser or DiagramLook.Package;

    /// <summary>O nome fica embaixo do hexágono, e não em cima.</summary>
    public bool IsNamedBelow => !IsWinner && !IsChosen;
}

/// <param name="IsStrong">Uma linha cheia; senão, tracejada.</param>
public sealed record DiagramLink(DiagramNode From, DiagramNode To, bool IsStrong);

/// <summary>Um desenho em faixas: o que está em cima, no meio e embaixo, e as linhas entre eles.</summary>
public sealed record Diagram(IReadOnlyList<DiagramNode> Nodes, IReadOnlyList<DiagramLink> Links)
{
    /// <summary>Quantos cabem em cada faixa. O resto vira uma contagem.</summary>
    public const int Limit = 6;
}

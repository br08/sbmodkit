using SbModKit.Core.Domain;
using SbModKit.Edit;
using SbModKit.Knowledge;
using SbModKit.Knowledge.Grouping;

namespace SbModKit.Workspace;

/// <summary>O que o usuário quer mudar num mod.</summary>
public sealed record EditRequest
{
    /// <summary>Grupos a desligar, pelo número ou pelo nome, ou mudanças soltas, pelo código.</summary>
    public IReadOnlyCollection<string> Off { get; init; } = [];

    /// <summary>Valores trocados, como <c>EffectTable/Linha/Campo=5</c>.</summary>
    public IReadOnlyCollection<string> Set { get; init; } = [];

    /// <summary>O que fazer com as mudanças que só trazem de volta a versão anterior do jogo.</summary>
    public Reversions Reversions { get; init; } = Reversions.Keep;

    /// <summary>Copia como estão no mod as células malformadas, em vez de consertá-las. O jogo descarta essas células.</summary>
    public bool KeepBrokenJson { get; init; }
}

/// <summary>Uma edição já resolvida: dá para mostrar ao usuário antes de gerar qualquer coisa.</summary>
public sealed record EditPlan
{
    public required ModPackage Mod { get; init; }

    public required ModDiff Diff { get; init; }

    public required IReadOnlyList<ChangeGroup> Groups { get; init; }

    /// <summary>Mudanças que o usuário desligou.</summary>
    public required IReadOnlyList<Change> Off { get; init; }

    /// <summary>Mudanças deixadas de lado por <see cref="EditRequest.Reversions"/>.</summary>
    public required IReadOnlyList<Change> Ignored { get; init; }

    /// <summary>Mudanças desfeitas por dependerem das desligadas.</summary>
    public required IReadOnlyList<Dependent> Dependents { get; init; }

    public required IReadOnlyList<CustomValue> Custom { get; init; }

    /// <summary>O que o pacote vai mudar em relação ao jogo.</summary>
    public required IReadOnlyList<Change> Accepted { get; init; }

    /// <summary>As células que o mod traz malformadas e que entram consertadas no pacote. As que foram desligadas ficam como no jogo.</summary>
    public IReadOnlyList<FixedCell> FixedCells { get; init; } = [];

    /// <summary>O usuário pediu para copiar as células malformadas como estão no mod.</summary>
    public bool KeepBrokenJson { get; init; }

    /// <summary>O que o usuário deve saber antes de gerar.</summary>
    public required IReadOnlyList<string> Warnings { get; init; }

    public IReadOnlyList<Decision> Decisions =>
    [
        .. Off.Select(c => new Decision(c.Path, DecisionKind.Off, Mod.Id, Note: Groups.FirstOrDefault(g => g.Changes.Contains(c))?.Title)),
        .. Ignored.Select(c => new Decision(c.Path, DecisionKind.Stale, Mod.Id, Note: c.Suspicion?.Detail)),
        .. Dependents.Select(d => new Decision(d.Change.Path, DecisionKind.Dependency, Mod.Id, Note: d.Reason)),
        .. Custom.Select(c => new Decision(c.Path, DecisionKind.Custom, Value: c.Text)),
    ];
}

/// <summary>Pacote pronto, na pasta de saída ou, se ainda espera a confirmação (<see cref="PendingPackage"/>), numa temporária.</summary>
/// <param name="Files">O trio; vazio de .utoc e .ucas se o pacote só tem arquivos soltos.</param>
public sealed record BuiltPackage(string Directory, IReadOnlyList<string> Files, BuildManifest Manifest);

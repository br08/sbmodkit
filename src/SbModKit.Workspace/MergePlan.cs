using SbModKit.Core.Domain;
using SbModKit.Edit;
using SbModKit.Knowledge;
using SbModKit.Merge;

namespace SbModKit.Workspace;

/// <summary>O que o usuário quer juntar.</summary>
public sealed record MergeRequest
{
    /// <summary>A ordem decide só onde ficam as entradas novas.</summary>
    public required IReadOnlyList<ModPackage> Mods { get; init; }

    /// <summary>IDs dos mods cujas mudanças suspeitas (tabela velha ou citação de algo que não existe) devem ser deixadas de lado (§5.1).</summary>
    public IReadOnlyCollection<string> IgnoreSuspect { get; init; } = [];

    /// <summary>Deixa de lado, em todos os mods, as mudanças que só desfariam a atualização do jogo.</summary>
    public Reversions Reversions { get; init; } = Reversions.Keep;

    /// <summary>Copia como estão nos mods as células malformadas, em vez de consertá-las. O jogo descarta essas células.</summary>
    public bool KeepBrokenJson { get; init; }
}

/// <summary>O que fazer com mudanças que só trazem de volta o conteúdo de uma versão anterior do jogo.</summary>
public enum Reversions
{
    /// <summary>Valem como qualquer outra; só ficam marcadas.</summary>
    Keep,
    /// <summary>Saem as que são comprovadamente iguais à versão anterior.</summary>
    IgnoreProven,
    /// <summary>Saem também as linhas que faltam no mod. Serve para quando não há snapshot da versão anterior.</summary>
    IgnoreProvenAndMissingRows,
}

/// <summary>As mudanças dos mods já comparadas entre si, à espera das decisões.</summary>
public sealed record MergePlan
{
    public required MergeRequest Request { get; init; }

    /// <summary>Um por mod, na mesma ordem. As células malformadas aparecem consertadas, ainda que o pedido seja não consertá-las.</summary>
    public required IReadOnlyList<ModDiff> Diffs { get; init; }

    public required MergeOutcome Outcome { get; init; }

    /// <summary>Mudanças deixadas de lado por serem suspeitas.</summary>
    public required IReadOnlyList<MergedChange> Ignored { get; init; }

    public required IReadOnlyList<string> Warnings { get; init; }

    /// <summary>As células que os mods trazem malformadas e que entram consertadas, com o ID do mod; vazio se o pedido é não consertá-las.</summary>
    public IReadOnlyList<(string Mod, FixedCell Cell)> FixedCells => Request.KeepBrokenJson ? [] : [.. Diffs.SelectMany(d => d.FixedCells.Select(f => (d.ModId, f)))];
}

/// <summary>Um merge sem decisões pendentes, pronto para virar pacote.</summary>
public sealed record FinishedMerge
{
    public required MergePlan Plan { get; init; }

    /// <summary>O que o pacote vai mudar em relação ao jogo.</summary>
    public required IReadOnlyList<MergedChange> Accepted { get; init; }

    /// <summary>Mudanças que tiveram de sair por causa das decisões.</summary>
    public required IReadOnlyList<Dependent> Dependents { get; init; }

    public required IReadOnlyList<Decision> Decisions { get; init; }

    /// <summary>As células consertadas que de fato entram no pacote: uma que perdeu um conflito fica de fora.</summary>
    public IReadOnlyList<(string Mod, FixedCell Cell)> FixedCells =>
        [.. Plan.FixedCells.Where(f => Accepted.Any(a => f.Cell.IsTouchedBy(a.Change.Path) && a.Mods.Contains(f.Mod, StringComparer.OrdinalIgnoreCase)))];
}

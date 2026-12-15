using SbModKit.Core.Domain;
using SbModKit.Core.Values;

namespace SbModKit.Merge;

/// <summary>Uma das versões de uma entrada em disputa.</summary>
public sealed record ConflictSide
{
    /// <summary>Mods que querem esta versão.</summary>
    public required IReadOnlyList<string> Mods { get; init; }

    /// <summary>O que aplicar se ela vencer.</summary>
    public required IReadOnlyList<Change> Changes { get; init; }

    /// <summary>Como a entrada fica; nulo se este lado a tira, ou se só mexe em partes dela.</summary>
    public ValueNode? Value { get; init; }

    /// <summary>Este lado não troca a entrada inteira: mexe em partes dela.</summary>
    public bool IsPartial { get; init; }

    /// <summary>Verdadeiro se tudo aqui parece não ser intenção do mod: tabela velha ou citação de algo que não existe.</summary>
    public bool IsSuspect => Changes.Count > 0 && Changes.All(c => c.Suspicion is not null);
}

/// <summary>Uma entrada que dois ou mais mods querem deixar de jeitos diferentes (§5.1).</summary>
/// <param name="Vanilla">Valor no jogo; nulo se a entrada não existe nele.</param>
public sealed record Conflict(EntryPath Path, ValueNode? Vanilla, IReadOnlyList<ConflictSide> Sides)
{
    public string Id => Path.Id;

    /// <summary>
    /// Falso dentro de uma linha que só existe nos mods: não há versão do jogo para manter.
    /// </summary>
    public required bool CanKeepVanilla { get; init; }

    /// <summary>Algum dos lados é suspeito.</summary>
    public bool IsSuspect => Sides.Any(s => s.IsSuspect);

    /// <summary>
    /// O lado que faz mais sentido, se houver um: o único que não é suspeito (§5.1) ou, numa linha nova, o
    /// único que preenche um campo que os outros deixam vazio.
    /// </summary>
    public ConflictSide? Suggestion =>
        Only(s => !s.IsSuspect)
        ?? (CanKeepVanilla ? null : Only(s => s.Value is not null && !StructNode.IsUninteresting(s.Value)));

    private ConflictSide? Only(Func<ConflictSide, bool> accepts)
    {
        var found = Sides.Where(accepts).ToList();
        return found.Count == 1 && Sides.Count > 1 ? found[0] : null;
    }
}

/// <summary>Uma mudança que entra no resultado.</summary>
/// <param name="Mods">De quem ela é; mais de um se for idêntica em vários mods, nenhum se foi digitada.</param>
public sealed record MergedChange(Change Change, IReadOnlyList<string> Mods);

/// <summary>O que dá para juntar sozinho e o que depende de uma decisão.</summary>
public sealed record MergeOutcome(IReadOnlyList<MergedChange> Accepted, IReadOnlyList<Conflict> Conflicts)
{
    /// <summary>Mudanças que um só mod faz.</summary>
    public int Automatic => Accepted.Count(a => a.Mods.Count == 1);

    /// <summary>Mudanças que mais de um mod faz do mesmo jeito.</summary>
    public int Identical => Accepted.Count(a => a.Mods.Count > 1);
}

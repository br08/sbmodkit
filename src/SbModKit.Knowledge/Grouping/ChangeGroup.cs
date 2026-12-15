using SbModKit.Core.Domain;

namespace SbModKit.Knowledge.Grouping;

/// <summary>Uma linha da explicação; a profundidade mostra o que decorre de quê.</summary>
public sealed record ExplanationLine(int Depth, string Text);

/// <summary>
/// Mudanças que só fazem sentido juntas. É o grupo, e não o campo solto, que o usuário liga ou
/// desliga (§6).
/// </summary>
public sealed record ChangeGroup
{
    /// <summary>Único dentro do mod.</summary>
    public required string Title { get; init; }

    public required IReadOnlyList<Change> Changes { get; init; }

    public IReadOnlyList<string> Tags { get; init; } = [];

    public IReadOnlyList<ExplanationLine> Explanation { get; init; } = [];

    /// <summary>Verdadeiro se tudo no grupo parece não ser intenção do autor: tabela velha ou citação de algo que não existe.</summary>
    public bool IsSuspect => Changes.All(c => c.Suspicion is not null);
}

using SbModKit.Core.Domain;
using SbModKit.Merge;

namespace SbModKit.Workspace;

public static class ReversionsExtensions
{
    /// <summary>
    /// Verdadeiro se a mudança deve ser deixada de lado. Só a tabela velha conta: a citação de um asset que
    /// não existe não desfaz a atualização, e fica, como as outras suspeitas, a critério do usuário.
    /// </summary>
    public static bool Covers(this Reversions reversions, Change change) => change.Suspicion?.Reason switch
    {
        SuspicionReason.OldVersion => reversions != Reversions.Keep,
        SuspicionReason.MissingRow => reversions == Reversions.IgnoreProvenAndMissingRows,
        _ => false,
    };
}

/// <summary>Um pacote gerado pelo SBModKit.</summary>
/// <param name="IsCurrent">Verdadeiro se foi feito para a versão instalada do jogo.</param>
/// <param name="IsInstalled">Verdadeiro se está em <c>~mods</c>; falso se está na pasta de saída.</param>
public sealed record GeneratedPackage(string Directory, BuildManifest Manifest, bool IsCurrent, bool IsInstalled);

/// <summary>Um pacote refeito a partir do manifesto, sobre a versão atual do jogo, antes de ser gerado.</summary>
public sealed record RebasePlan
{
    /// <summary>A receita original.</summary>
    public required BuildManifest Manifest { get; init; }

    /// <summary>A nova edição; nula se o pacote é um merge.</summary>
    public EditPlan? Edit { get; init; }

    /// <summary>O novo merge; nulo se o pacote é uma edição.</summary>
    public MergePlan? Merge { get; init; }

    /// <summary>Decisões do manifesto que resolvem conflitos que continuam existindo.</summary>
    public IReadOnlyDictionary<string, Choice> Choices { get; init; } = new Dictionary<string, Choice>();

    /// <summary>Decisões do manifesto que não têm mais a que se aplicar, porque o jogo ou um dos mods mudou.</summary>
    public required IReadOnlyList<Decision> Unused { get; init; }

    /// <summary>Mudanças dos mods deixadas de lado porque só desfariam a atualização do jogo.</summary>
    public required IReadOnlyList<Change> Reverted { get; init; }

    /// <summary>O que mudou nos mods desde que o pacote foi feito.</summary>
    public required IReadOnlyList<string> Notes { get; init; }
}

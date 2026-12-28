using SbModKit.Core.Domain;
using SbModKit.Edit;

namespace SbModKit.Merge;

public enum ChoiceKind
{
    /// <summary>Vale a versão de um dos mods.</summary>
    Mod,
    /// <summary>Fica como está no jogo.</summary>
    Vanilla,
    /// <summary>Vale um texto digitado.</summary>
    Custom,
}

/// <summary>Como um conflito foi resolvido.</summary>
/// <param name="Value">ID do mod que vence, ou o texto digitado.</param>
public sealed record Choice(ChoiceKind Kind, string? Value = null)
{
    public static Choice Vanilla { get; } = new(ChoiceKind.Vanilla);

    public static Choice Of(string mod) => new(ChoiceKind.Mod, mod);

    public static Choice Typed(string text) => new(ChoiceKind.Custom, text);
}

/// <summary>Um merge sem nenhuma decisão pendente.</summary>
public sealed record ResolvedMerge
{
    public required IReadOnlyList<MergedChange> Accepted { get; init; }

    /// <summary>Mudanças que perderam um conflito.</summary>
    public required IReadOnlyList<Change> Rejected { get; init; }

    public required IReadOnlyList<CustomValue> Custom { get; init; }
}

public static class MergeResolver
{
    /// <param name="choices">Uma escolha para cada conflito, pelo código dele.</param>
    /// <exception cref="EditException">Falta uma escolha, ou ela não se aplica ao conflito.</exception>
    public static ResolvedMerge Resolve(MergeOutcome outcome, IReadOnlyDictionary<string, Choice> choices)
    {
        var accepted = outcome.Accepted.ToList();
        var rejected = new List<Change>();
        var custom = new List<CustomValue>();
        foreach (var conflict in outcome.Conflicts)
        {
            if (!choices.TryGetValue(conflict.Id, out var choice)) throw new EditException(Tr($"The conflict {conflict.Id} still needs a decision: {conflict.Path}."));
            var winner = choice.Kind == ChoiceKind.Mod ? SideOf(conflict, choice.Value!) : null;
            switch (choice.Kind)
            {
                case ChoiceKind.Vanilla when !conflict.CanKeepVanilla:
                    throw new EditException(Tr($"{conflict.Path}: the row is new, and there's no game value to keep. Choose one of the mods or type a value."));
                case ChoiceKind.Custom:
                    if (conflict.Path.Export is null) throw new EditException(Tr($"{conflict.Path}: it's a whole file, not a value. Choose one of the mods."));
                    custom.Add(new CustomValue(conflict.Path, choice.Value!));
                    break;
            }
            if (winner is not null) accepted.AddRange(winner.Changes.Select(c => new MergedChange(c, winner.Mods)));
            rejected.AddRange(conflict.Sides.Where(s => s != winner).SelectMany(s => s.Changes));
        }
        return new ResolvedMerge { Accepted = Fold(accepted), Rejected = rejected, Custom = custom };
    }

    private static ConflictSide SideOf(Conflict conflict, string mod) =>
        conflict.Sides.FirstOrDefault(s => s.Mods.Contains(mod, StringComparer.OrdinalIgnoreCase))
        ?? throw new EditException(Tr($"{conflict.Path}: \"{mod}\" isn't one of the mods in this conflict ({string.Join(", ", conflict.Sides.SelectMany(s => s.Mods))})."));

    /// <summary>
    /// Uma linha nova pode ter partes de mais de um mod. Aqui elas viram um valor só, porque para o jogo a
    /// linha inteira é uma mudança. Vai de dentro para fora: uma parte também pode ser uma entrada nova.
    /// </summary>
    private static List<MergedChange> Fold(List<MergedChange> accepted)
    {
        var result = accepted.ToList();
        foreach (var entry in accepted.Where(a => a.Change is { Kind: ChangeKind.Added, Path.Export: not null }).OrderByDescending(a => a.Change.Path.Field.Segments.Count))
        {
            var parts = result.Where(r => entry.Change.Path.Contains(r.Change.Path)).ToList();
            if (parts.Count == 0) continue;
            var value = ValueEditor.Apply(entry.Change.Value!, [.. parts.Select(p => p.Change)], entry.Change.Path.Field.Segments.Count);
            result[result.IndexOf(entry)] = new MergedChange(entry.Change with { Value = value }, [.. entry.Mods.Union(parts.SelectMany(p => p.Mods), StringComparer.OrdinalIgnoreCase)]);
            result.RemoveAll(parts.Contains);
        }
        return result;
    }
}

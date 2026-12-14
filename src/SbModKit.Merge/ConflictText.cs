using SbModKit.Diff;

namespace SbModKit.Merge;

/// <summary>Um conflito em texto curto, para a CLI, a interface e o arquivo de decisões.</summary>
public static class ConflictText
{
    private const int MaxParts = 3;

    /// <summary>A partir daqui, um começo igual em todos os lados só esconde o que difere.</summary>
    private const int LongPrefix = 40;

    private const int Context = 15;

    /// <summary>O que cada lado faz, na ordem de <see cref="Conflict.Sides"/>.</summary>
    public static IReadOnlyList<string> Sides(Conflict conflict, int width = 120)
    {
        var texts = conflict.Sides.Select(s => Describe(conflict, s)).ToList();
        var common = texts.Skip(1).Aggregate(texts[0].Length, (length, text) => Math.Min(length, texts[0].Zip(text).TakeWhile(p => p.First == p.Second).Count()));
        if (common > LongPrefix) texts = [.. texts.Select(t => "…" + t[(common - Context)..])];
        return [.. texts.Select(t => Cut(t, width))];
    }

    /// <summary>O que acontece se ninguém vencer; nulo se essa não é uma opção.</summary>
    public static string? Vanilla(Conflict conflict, int width = 120) => conflict switch
    {
        { CanKeepVanilla: false } => null,
        { Path.Export: null } => "o arquivo original",
        { Vanilla: { } value } => Cut(value.ToDisplay(width), width),
        _ when conflict.Sides.All(s => s.IsPartial) => "como está",
        _ => "não existe",
    };

    private static string Describe(Conflict conflict, ConflictSide side)
    {
        if (conflict.Path.Export is null && !side.IsPartial) return "o arquivo dele";
        if (!side.IsPartial) return side.Value?.ToDisplay(1000) ?? "tira";
        var start = conflict.Path.ToString().Length;
        var parts = side.Changes.Take(MaxParts).Select(c => $"{c.Path.ToString()[start..].TrimStart('.', ' ', '/')}: {(c.Value is null ? "tira" : ChangeText.Values(c, 200))}");
        return string.Join("; ", parts) + (side.Changes.Count > MaxParts ? $"; e mais {side.Changes.Count - MaxParts}" : "");
    }

    private static string Cut(string text, int width) => text.Length <= width ? text : string.Concat(text.AsSpan(0, width - 1), "…");
}

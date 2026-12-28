using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Diff;
using SbModKit.Merge;
using SbModKit.Workspace;
using Spectre.Console;

namespace SbModKit.Cli.Commands;

/// <summary>Como conflitos e totais de merge aparecem no terminal.</summary>
internal static class MergeReport
{
    private const int ValueWidth = 110;

    /// <summary>Uma linha por asset disputado, com o que se junta sozinho e o que não.</summary>
    /// <param name="mods">Os mods comparados. Com eles, cada grupo diz qual mod vale hoje.</param>
    public static void PrintSummary(IEnumerable<SharedAsset> assets, IReadOnlyList<ModPackage>? mods = null)
    {
        // O mesmo par de mods costuma repetir dezenas de texturas; as iguais em tudo viram uma linha só.
        foreach (var group in assets.GroupBy(a => (Mods: string.Join(" × ", a.Mods.Select(ModReference.LabelOf)), a.Content, Text: a.Content is null ? Summary(a.Outcome) : null, Table: a.Outcome.Accepted.Any(c => c.Change.Path.Row is not null) || a.Outcome.Conflicts.Any(c => c.Path.Row is not null))).OrderByDescending(g => g.Key.Table))
        {
            var names = group.Select(a => GamePath.ShortName(a.GamePath)).ToList();
            var title = names.Count > 3 ? Tr($"{string.Join(", ", names.Take(3))} and {names.Count - 3} more") : string.Join(", ", names);
            AnsiConsole.MarkupLineInterpolated($"  [bold]{title}[/] [grey]({group.Key.Mods})[/]");
            AnsiConsole.MarkupLineInterpolated($"    {(group.Key.Content is { } content ? ContentText(content, names.Count) : names.Count > 1 ? Tr($"{group.Key.Text} in each one") : group.Key.Text)}");
            if (mods is not null) PrintPrecedence(mods, group.First().Mods, [.. group.Select(a => a.GamePath)]);
        }
    }

    /// <summary>Qual dos mods vale hoje nos arquivos dados, pela ordem medida no jogo.</summary>
    private static void PrintPrecedence(IReadOnlyList<ModPackage> mods, IReadOnlyList<string> ids, IReadOnlyCollection<string> files)
    {
        var sharing = ids.Select(id => mods.FirstOrDefault(m => m.Id.Equals(id, StringComparison.OrdinalIgnoreCase))).ToList();
        if (sharing.Any(m => m is null)) return;
        var precedence = LoadOrder.Of([.. sharing.OfType<ModPackage>()], files);
        if (precedence.Winner is { } winner) Say.Line($"    [green]the game uses {ModReference.LabelOf(winner.Id)} now[/]");
        else Say.Line($"    [grey]there's no way to tell which one the game uses now: {precedence.Doubt}[/]");
    }

    /// <summary>Um arquivo comparado inteiro só diz se é o mesmo nos mods.</summary>
    private static string ContentText(ContentMatch content, int files) => content switch
    {
        ContentMatch.Identical => Plural(files, "identical file in the mods", "identical files in the mods"),
        ContentMatch.Different => Plural(files, "each one has its own version of the file", "each one has its own version of each file"),
        _ => Tr("couldn't compare the content"),
    };

    public static string Summary(MergeOutcome outcome)
    {
        var parts = new List<string>();
        if (outcome.Automatic > 0) parts.Add(Plural(outcome.Automatic, "{0} change merges by itself", "{0} changes merge by themselves"));
        if (outcome.Identical > 0) parts.Add(Plural(outcome.Identical, "{0} is the same in the mods", "{0} are the same in the mods"));
        var stale = outcome.Conflicts.Count(c => c.IsSuspect && SuspectChanges(c).All(s => s.Suspicion!.IsStale));
        var suspect = outcome.Conflicts.Count(c => c.IsSuspect) - stale;
        var real = outcome.Conflicts.Count - stale - suspect;
        if (real > 0) parts.Add(Plural(real, "{0} conflict", "{0} conflicts"));
        if (stale > 0) parts.Add(Plural(stale, "{0} conflict that seems to be an old table", "{0} conflicts that seem to be an old table"));
        if (suspect > 0) parts.Add(Plural(suspect, "{0} conflict in which one side mentions something that doesn't exist", "{0} conflicts in which one side mentions something that doesn't exist"));
        if (outcome.Conflicts.Count == 0) parts.Add(Tr("no conflicts"));
        return string.Join(", ", parts);
    }

    public static void Print(IReadOnlyList<Conflict> conflicts, int limit)
    {
        foreach (var conflict in conflicts.Take(limit))
        {
            AnsiConsole.MarkupLineInterpolated($"  [grey]{conflict.Id}[/] [bold]{ChangeText.Address(conflict.Path)}[/]{(conflict.IsSuspect ? $" ({ChangeText.Suspicion(SuspectChanges(conflict))})" : "")}");
            if (ConflictText.Vanilla(conflict, ValueWidth) is { } vanilla) Say.Line($"      in the game: {vanilla}");
            foreach (var side in Sides(conflict)) AnsiConsole.MarkupLineInterpolated($"      {side}");
        }
        if (conflicts.Count > limit) Say.Line($"  [grey]… and {conflicts.Count - limit} more (use --all to see them all)[/]##conflicts");
    }

    /// <summary>Uma linha por lado, com os mods, o que eles fazem e qual é o sugerido.</summary>
    public static IReadOnlyList<string> Sides(Conflict conflict) =>
        [.. conflict.Sides.Zip(ConflictText.Sides(conflict, ValueWidth), (side, text) => (Line: $"{string.Join(" + ", side.Mods.Select(ModReference.NameOf))}: {text}", IsSuggested: side == conflict.Suggestion))
            .Select(s => s.IsSuggested ? Tr($"{s.Line}  ← suggestion") : s.Line)];

    /// <summary>As mudanças dos lados suspeitos de um conflito.</summary>
    private static List<Change> SuspectChanges(Conflict conflict) => [.. conflict.Sides.Where(s => s.IsSuspect).SelectMany(s => s.Changes)];
}

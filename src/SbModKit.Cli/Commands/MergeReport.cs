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
            var title = string.Join(", ", names.Take(3)) + (names.Count > 3 ? $" e mais {names.Count - 3}" : "");
            AnsiConsole.MarkupLineInterpolated($"  [bold]{title}[/] [grey]({group.Key.Mods})[/]");
            AnsiConsole.MarkupLineInterpolated($"    {(group.Key.Content is { } content ? ContentText(content, names.Count) : group.Key.Text + (names.Count > 1 ? " em cada um" : ""))}");
            if (mods is not null) PrintPrecedence(mods, group.First().Mods, [.. group.Select(a => a.GamePath)]);
        }
    }

    /// <summary>Qual dos mods vale hoje nos arquivos dados, pela ordem medida no jogo.</summary>
    private static void PrintPrecedence(IReadOnlyList<ModPackage> mods, IReadOnlyList<string> ids, IReadOnlyCollection<string> files)
    {
        var sharing = ids.Select(id => mods.FirstOrDefault(m => m.Id.Equals(id, StringComparison.OrdinalIgnoreCase))).ToList();
        if (sharing.Any(m => m is null)) return;
        var precedence = LoadOrder.Of([.. sharing.OfType<ModPackage>()], files);
        if (precedence.Winner is { } winner) AnsiConsole.MarkupLineInterpolated($"    [green]hoje vale o {ModReference.LabelOf(winner.Id)}[/]");
        else AnsiConsole.MarkupLineInterpolated($"    [grey]não dá para saber qual vale hoje: {precedence.Doubt}[/]");
    }

    /// <summary>Um arquivo comparado inteiro só diz se é o mesmo nos mods.</summary>
    private static string ContentText(ContentMatch content, int files) => content switch
    {
        ContentMatch.Identical => files == 1 ? "arquivo idêntico nos mods" : "arquivos idênticos nos mods",
        ContentMatch.Different => files == 1 ? "cada um tem a sua versão do arquivo" : "cada um tem a sua versão de cada arquivo",
        _ => "não deu para comparar o conteúdo",
    };

    public static string Summary(MergeOutcome outcome)
    {
        var parts = new List<string>();
        if (outcome.Automatic > 0) parts.Add(Count(outcome.Automatic, "mudança se junta sozinha", "mudanças se juntam sozinhas"));
        if (outcome.Identical > 0) parts.Add(Count(outcome.Identical, "é igual nos mods", "são iguais nos mods"));
        var stale = outcome.Conflicts.Count(c => c.IsSuspect && SuspectChanges(c).All(s => s.Suspicion!.IsStale));
        var suspect = outcome.Conflicts.Count(c => c.IsSuspect) - stale;
        var real = outcome.Conflicts.Count - stale - suspect;
        if (real > 0) parts.Add(Count(real, "conflito", "conflitos"));
        if (stale > 0) parts.Add(Count(stale, "conflito que parece ser tabela velha", "conflitos que parecem ser tabela velha"));
        if (suspect > 0) parts.Add(Count(suspect, "conflito em que um lado cita o que não existe", "conflitos em que um lado cita o que não existe"));
        if (outcome.Conflicts.Count == 0) parts.Add("nenhum conflito");
        return string.Join(", ", parts);
    }

    public static void Print(IReadOnlyList<Conflict> conflicts, int limit)
    {
        foreach (var conflict in conflicts.Take(limit))
        {
            AnsiConsole.MarkupLineInterpolated($"  [grey]{conflict.Id}[/] [bold]{ChangeText.Address(conflict.Path)}[/]{(conflict.IsSuspect ? $" ({ChangeText.Suspicion(SuspectChanges(conflict))})" : "")}");
            if (ConflictText.Vanilla(conflict, ValueWidth) is { } vanilla) AnsiConsole.MarkupLineInterpolated($"      no jogo: {vanilla}");
            foreach (var side in Sides(conflict)) AnsiConsole.MarkupLineInterpolated($"      {side}");
        }
        if (conflicts.Count > limit) AnsiConsole.MarkupLineInterpolated($"  [grey]… e mais {conflicts.Count - limit} (use --all para ver todos)[/]");
    }

    /// <summary>Uma linha por lado, com os mods, o que eles fazem e qual é o sugerido.</summary>
    public static IReadOnlyList<string> Sides(Conflict conflict) =>
        [.. conflict.Sides.Zip(ConflictText.Sides(conflict, ValueWidth), (side, text) => $"{string.Join(" + ", side.Mods.Select(ModReference.NameOf))}: {text}{(side == conflict.Suggestion ? "  ← sugestão" : "")}")];

    public static string Count(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";

    /// <summary>As mudanças dos lados suspeitos de um conflito.</summary>
    private static List<Change> SuspectChanges(Conflict conflict) => [.. conflict.Sides.Where(s => s.IsSuspect).SelectMany(s => s.Changes)];
}

using SbModKit.Core.Domain;
using SbModKit.Diff;
using SbModKit.Edit;
using SbModKit.Merge;
using SbModKit.Workspace;
using Spectre.Console;

namespace SbModKit.Cli.Commands;

/// <summary>Do plano de um merge até o pacote: relatório, decisões e geração. Serve a <c>merge</c> e a <c>rebase</c>.</summary>
internal static class MergeFlow
{
    private const int Limit = 20;

    /// <summary>As decisões de um arquivo; vazio se nenhum foi dado.</summary>
    public static Dictionary<string, Choice> Load(string? file, MergePlan plan) =>
        file is null ? [] : new Dictionary<string, Choice>(ResolutionFile.Load(file).ChoicesFor(plan.Outcome.Conflicts));

    /// <summary>Completa as decisões que faltam e gera o pacote; se não der para decidir aqui, escreve o modelo a preencher.</summary>
    /// <returns>Código de saída do comando.</returns>
    /// <param name="package">O nome do pacote, como o usuário o digitou.</param>
    /// <param name="replace">Grava por cima de outro pacote com o mesmo nome.</param>
    public static async Task<int> FinishAsync(SbWorkspace workspace, MergePlan plan, string package, Dictionary<string, Choice> choices, string? prefer, bool replace, CancellationToken cancellation)
    {
        var conflicts = plan.Outcome.Conflicts;
        if (prefer is not null) Prefer(Pick(prefer, [.. plan.Request.Mods.Select(m => m.Id)]), conflicts, choices);
        if (choices.Count < conflicts.Count && AnsiConsole.Profile.Capabilities.Interactive && !Console.IsInputRedirected) Ask(conflicts, choices);
        if (choices.Count < conflicts.Count)
        {
            var template = Path.Combine(workspace.OutputDirectory, PackageName.Normalize(package), ResolutionFile.DefaultName);
            ResolutionFile.For(conflicts, choices).Save(template);
            AnsiConsole.WriteLine();
            Say.Plural(
                conflicts.Count - choices.Count, "[yellow]{0} conflict is left to decide.[/] Nothing was built. Fill in \"choice\" in it and run it again with:",
                "[yellow]{0} conflicts are left to decide.[/] Nothing was built. Fill in \"choice\" in each one and run it again with:");
            AnsiConsole.MarkupLineInterpolated($"  --resolutions \"{template}\"");
            Say.Line("Or use [bold]--prefer <mod>[/] for one of the mods to win in all of them.");
            return CliContext.NeedsDecision;
        }

        var merge = await workspace.FinishMergeAsync(plan, choices, cancellation);
        foreach (var dependent in merge.Dependents) Say.Line($"  [red]-[/] {ChangeText.Address(dependent.Change.Path)} is left out too [grey]({dependent.Reason})[/]");
        AnsiConsole.WriteLine();
        var built = await AnsiConsole.Status().StartAsync(Tr("Building the package and checking the result…"), _ => workspace.BuildMergeAsync(merge, package, replace, cancellation));
        Say.Plural(
            merge.Accepted.Count, "[green]Package checked:[/] the accepted change is the only difference from the game.",
            "[green]Package checked:[/] the {0} accepted changes are the only differences from the game.");
        foreach (var output in built.Files) AnsiConsole.MarkupLineInterpolated($"  {output}");
        foreach (var note in PackageNeeds.Describe(built.Manifest, workspace.Names)) AnsiConsole.MarkupLineInterpolated($"[yellow]![/] {note}");
        Say.Line($"Nothing was installed. To put it in the game in place of the mods it merges: sbmod install {built.Manifest.Package}");
        return CliContext.Ok;
    }

    /// <summary>O ID do mod do merge a que o texto se refere.</summary>
    public static string Pick(string text, IReadOnlyList<string> ids) =>
        ModReference.Match(text, ids) ?? throw new EditException(Tr($"\"{text}\" doesn't point to a single one of the mods in this merge: {string.Join(", ", ids)}."));

    public static void Print(MergePlan plan, bool all)
    {
        AnsiConsole.MarkupLineInterpolated($"[bold]{string.Join(" + ", plan.Request.Mods.Select(m => m.Name))}[/]");
        var outcome = plan.Outcome;
        var assets = outcome.Accepted.Select(a => a.Change.Path.Asset).Concat(outcome.Conflicts.Select(c => c.Path.Asset)).Distinct(StringComparer.OrdinalIgnoreCase);
        MergeReport.PrintSummary(assets.Select(path => new SharedAsset(
            path,
            [.. plan.Request.Mods.Where(m => m.Assets.Any(a => a.GamePath.Equals(path, StringComparison.OrdinalIgnoreCase))).Select(m => m.Id)],
            new MergeOutcome([.. outcome.Accepted.Where(a => a.Change.Path.Asset.Equals(path, StringComparison.OrdinalIgnoreCase))], [.. outcome.Conflicts.Where(c => c.Path.Asset.Equals(path, StringComparison.OrdinalIgnoreCase))]))));
        if (plan.Ignored.Count > 0) Say.Plural(plan.Ignored.Count, "  [grey]{0} change ignored: {1}[/]", "  [grey]{0} changes ignored: {1}[/]", Ignored(plan.Ignored));
        FixReport.Print(plan.FixedCells.Select(f => ((string?)f.Mod, f.Cell)));
        foreach (var warning in plan.Warnings) AnsiConsole.MarkupLineInterpolated($"[red]![/] {warning}");
        if (outcome.Conflicts.Count == 0) return;
        AnsiConsole.WriteLine();
        Say.Line("[bold]Conflicts[/]");
        MergeReport.Print(outcome.Conflicts, all ? int.MaxValue : Limit);
    }

    /// <summary>Por que as mudanças ficaram de fora, com quantas são de cada motivo.</summary>
    private static string Ignored(IReadOnlyList<MergedChange> ignored)
    {
        var missing = ignored.Where(i => i.Change.Suspicion is { IsStale: false }).ToList();
        var stale = ignored.Count - missing.Count;
        var shows = missing.TrueForAll(i => i.Change.Suspicion!.IsMissingShow);
        if (missing.Count == 0) return Plural(stale, "it seems to be just an old table", "they seem to be just an old table");
        if (stale == 0)
        {
            return shows
                ? Plural(missing.Count, "it mentions shows that don't exist", "they mention shows that don't exist")
                : Plural(missing.Count, "it mentions files that don't exist", "they mention files that don't exist");
        }
        var old = Plural(stale, "{0} seems to be just an old table", "{0} seem to be just an old table");
        return $"{old}, " + (shows
            ? Plural(missing.Count, "{0} mentions shows that don't exist", "{0} mention shows that don't exist")
            : Plural(missing.Count, "{0} mentions files that don't exist", "{0} mention files that don't exist"));
    }

    private static void Prefer(string mod, IEnumerable<Conflict> conflicts, Dictionary<string, Choice> choices)
    {
        foreach (var conflict in conflicts.Where(c => !choices.ContainsKey(c.Id) && c.Sides.Any(s => s.Mods.Contains(mod)))) choices.Add(conflict.Id, Choice.Of(mod));
    }

    /// <summary>Pergunta um conflito por vez; dá para responder de uma vez só por todos os que faltam.</summary>
    private static void Ask(IReadOnlyList<Conflict> conflicts, Dictionary<string, Choice> choices)
    {
        while (conflicts.FirstOrDefault(c => !choices.ContainsKey(c.Id)) is { } conflict)
        {
            var missing = conflicts.Count - choices.Count;
            var options = new List<(string Text, Action Apply)>();
            foreach (var (side, text) in conflict.Sides.Zip(MergeReport.Sides(conflict))) options.Add((text, () => choices.Add(conflict.Id, Choice.Of(side.Mods[0]))));
            if (ConflictText.Vanilla(conflict) is { } vanilla) options.Add((Tr($"keep the game's: {vanilla}"), () => choices.Add(conflict.Id, Choice.Vanilla)));
            if (!conflict.Path.Field.IsEmpty) options.Add((Tr("type a value"), () => choices.Add(conflict.Id, Choice.Typed(AnsiConsole.Prompt(new TextPrompt<string>(Tr("Value:")).AllowEmpty())))));
            if (missing > 1)
            {
                foreach (var mod in conflict.Sides.Select(s => s.Mods[0])) options.Add((Tr($"{ModReference.NameOf(mod)} in all the rest ({conflicts.Count(c => !choices.ContainsKey(c.Id) && c.Sides.Any(s => s.Mods.Contains(mod)))})"), () => Prefer(mod, conflicts, choices)));
            }
            AnsiConsole.WriteLine();
            AnsiConsole.Prompt(new SelectionPrompt<(string Text, Action Apply)>()
                .Title($"[[{Plural(missing, "{0} left", "{0} left")}]] [bold]{Markup.Escape(ChangeText.Address(conflict.Path))}[/]")
                .UseConverter(o => Markup.Escape(o.Text))
                .AddChoices(options)).Apply();
        }
    }
}

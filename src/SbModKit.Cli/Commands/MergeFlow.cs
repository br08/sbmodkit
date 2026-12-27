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
            AnsiConsole.MarkupLineInterpolated($"[yellow]Falta decidir {MergeReport.Count(conflicts.Count - choices.Count, "conflito", "conflitos")}.[/] Nada foi gerado. Preencha \"choice\" em cada um e rode de novo com:");
            AnsiConsole.MarkupLineInterpolated($"  --resolutions \"{template}\"");
            AnsiConsole.MarkupLine("Ou use [bold]--prefer <mod>[/] para um dos mods vencer em todos.");
            return CliContext.NeedsDecision;
        }

        var merge = await workspace.FinishMergeAsync(plan, choices, cancellation);
        foreach (var dependent in merge.Dependents) AnsiConsole.MarkupLineInterpolated($"  [red]-[/] {ChangeText.Address(dependent.Change.Path)} também sai [grey]({dependent.Reason})[/]");
        AnsiConsole.WriteLine();
        var built = await AnsiConsole.Status().StartAsync("Gerando o pacote e conferindo o resultado…", _ => workspace.BuildMergeAsync(merge, package, replace, cancellation));
        AnsiConsole.MarkupLineInterpolated($"[green]Pacote conferido:[/] difere do jogo exatamente {(merge.Accepted.Count == 1 ? "pela mudança aceita" : $"pelas {merge.Accepted.Count} mudanças aceitas")}.");
        foreach (var output in built.Files) AnsiConsole.MarkupLineInterpolated($"  {output}");
        foreach (var note in PackageNeeds.Describe(built.Manifest, workspace.Names)) AnsiConsole.MarkupLineInterpolated($"[yellow]![/] {note}");
        AnsiConsole.MarkupLineInterpolated($"Nada foi instalado. Para pôr no jogo no lugar dos mods que ele junta: sbmod install {built.Manifest.Package}");
        return CliContext.Ok;
    }

    /// <summary>O ID do mod do merge a que o texto se refere.</summary>
    public static string Pick(string text, IReadOnlyList<string> ids) =>
        ModReference.Match(text, ids) ?? throw new EditException($"\"{text}\" não aponta para um só dos mods deste merge: {string.Join(", ", ids)}.");

    public static void Print(MergePlan plan, bool all)
    {
        AnsiConsole.MarkupLineInterpolated($"[bold]{string.Join(" + ", plan.Request.Mods.Select(m => m.Name))}[/]");
        var outcome = plan.Outcome;
        var assets = outcome.Accepted.Select(a => a.Change.Path.Asset).Concat(outcome.Conflicts.Select(c => c.Path.Asset)).Distinct(StringComparer.OrdinalIgnoreCase);
        MergeReport.PrintSummary(assets.Select(path => new SharedAsset(
            path,
            [.. plan.Request.Mods.Where(m => m.Assets.Any(a => a.GamePath.Equals(path, StringComparison.OrdinalIgnoreCase))).Select(m => m.Id)],
            new MergeOutcome([.. outcome.Accepted.Where(a => a.Change.Path.Asset.Equals(path, StringComparison.OrdinalIgnoreCase))], [.. outcome.Conflicts.Where(c => c.Path.Asset.Equals(path, StringComparison.OrdinalIgnoreCase))]))));
        if (plan.Ignored.Count > 0) AnsiConsole.MarkupLineInterpolated($"  [grey]{MergeReport.Count(plan.Ignored.Count, "mudança ignorada", "mudanças ignoradas")}: {Ignored(plan.Ignored)}[/]");
        FixReport.Print(plan.FixedCells.Select(f => ((string?)f.Mod, f.Cell)));
        foreach (var warning in plan.Warnings) AnsiConsole.MarkupLineInterpolated($"[red]![/] {warning}");
        if (outcome.Conflicts.Count == 0) return;
        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine("[bold]Conflitos[/]");
        MergeReport.Print(outcome.Conflicts, all ? int.MaxValue : Limit);
    }

    /// <summary>Por que as mudanças ficaram de fora, com quantas são de cada motivo.</summary>
    private static string Ignored(IReadOnlyList<MergedChange> ignored)
    {
        var missing = ignored.Where(i => i.Change.Suspicion is { IsStale: false }).ToList();
        var stale = ignored.Count - missing.Count;
        var parts = new List<string>();
        if (stale > 0) parts.Add($"{(missing.Count > 0 ? $"{stale} " : "")}por {(stale == 1 ? "parecer" : "parecerem")} só tabela velha");
        if (missing.Count > 0) parts.Add($"{(stale > 0 ? $"{missing.Count} " : "")}por {(missing.Count == 1 ? "citar" : "citarem")} {(missing.All(i => i.Change.Suspicion!.IsMissingShow) ? "shows" : "arquivos")} que não existem");
        return string.Join(", ", parts);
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
            if (ConflictText.Vanilla(conflict) is { } vanilla) options.Add(($"manter o jogo: {vanilla}", () => choices.Add(conflict.Id, Choice.Vanilla)));
            if (!conflict.Path.Field.IsEmpty) options.Add(("digitar um valor", () => choices.Add(conflict.Id, Choice.Typed(AnsiConsole.Prompt(new TextPrompt<string>("Valor:").AllowEmpty())))));
            if (missing > 1)
            {
                foreach (var mod in conflict.Sides.Select(s => s.Mods[0])) options.Add(($"{ModReference.NameOf(mod)} em todos os que faltam ({conflicts.Count(c => !choices.ContainsKey(c.Id) && c.Sides.Any(s => s.Mods.Contains(mod)))})", () => Prefer(mod, conflicts, choices)));
            }
            AnsiConsole.WriteLine();
            AnsiConsole.Prompt(new SelectionPrompt<(string Text, Action Apply)>()
                .Title($"[[falta{(missing == 1 ? "" : "m")} {missing}]] [bold]{Markup.Escape(ChangeText.Address(conflict.Path))}[/]")
                .UseConverter(o => Markup.Escape(o.Text))
                .AddChoices(options)).Apply();
        }
    }
}

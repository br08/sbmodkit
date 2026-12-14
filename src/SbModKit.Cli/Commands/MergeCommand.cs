using System.CommandLine;
using SbModKit.Core.Domain;
using SbModKit.Diff;
using SbModKit.Edit;
using SbModKit.Merge;
using SbModKit.Workspace;
using Spectre.Console;

namespace SbModKit.Cli.Commands;

/// <summary><c>sbmod merge</c>: junta mods num pacote só, valor a valor (F5).</summary>
internal static class MergeCommand
{
    private const int Limit = 20;

    public static Command Create()
    {
        var mods = new Argument<string[]>("mods") { Description = "Mods a juntar: nomes, ou caminhos de zip ou .utoc que não estão instalados.", Arity = ArgumentArity.OneOrMore };
        var name = new Option<string>("--out") { Description = "Nome do pacote.", HelpName = "nome", DefaultValueFactory = _ => "ZZ_Merged_P" };
        var resolutions = new Option<string?>("--resolutions") { Description = "Arquivo com as decisões dos conflitos. O programa gera um modelo quando falta decidir algo.", HelpName = "res.json" };
        var prefer = new Option<string?>("--prefer") { Description = "Nos conflitos ainda sem decisão, vale este mod.", HelpName = "mod" };
        var ignore = new Option<string[]>("--ignore-suspect") { Description = "Ignora as mudanças deste mod que parecem ser só tabela velha. Pode repetir.", HelpName = "mod" };
        var all = new Option<bool>("--all") { Description = "Mostra todos os conflitos." };
        var dryRun = new Option<bool>("--dry-run") { Description = "Só mostra o que seria feito." };
        var command = new Command("merge", "Junta vários mods num pacote só, valor a valor. Os mods originais não são tocados.") { mods, name, resolutions, prefer, ignore, all, dryRun };
        command.SetWorkspaceAction(async (workspace, parse, cancellation) =>
        {
            var package = PackageName.Normalize(parse.GetRequiredValue(name));
            var chosen = new List<ModPackage>();
            foreach (var query in parse.GetRequiredValue(mods)) chosen.Add(await workspace.FindModAsync(query, cancellation));
            var ids = chosen.Select(m => m.Id).ToList();
            var plan = await workspace.PlanMergeAsync(new MergeRequest { Mods = chosen, IgnoreSuspect = [.. (parse.GetValue(ignore) ?? []).Select(m => Pick(m, ids))] }, cancellation);
            Print(plan, parse.GetValue(all) ? int.MaxValue : Limit);
            if (parse.GetValue(dryRun)) return CliContext.Ok;

            var conflicts = plan.Outcome.Conflicts;
            var choices = parse.GetValue(resolutions) is { } file ? new Dictionary<string, Choice>(ResolutionFile.Load(file).ChoicesFor(conflicts)) : [];
            if (parse.GetValue(prefer) is { } preferred) Prefer(Pick(preferred, ids), conflicts, choices);
            if (choices.Count < conflicts.Count && AnsiConsole.Profile.Capabilities.Interactive && !Console.IsInputRedirected) Ask(conflicts, choices);
            if (choices.Count < conflicts.Count)
            {
                var template = Path.Combine(workspace.OutputDirectory, package, ResolutionFile.DefaultName);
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
            var built = await AnsiConsole.Status().StartAsync("Gerando o pacote e conferindo o resultado…", _ => workspace.BuildMergeAsync(merge, package, cancellation));
            AnsiConsole.MarkupLineInterpolated($"[green]Pacote conferido:[/] difere do jogo exatamente {(merge.Accepted.Count == 1 ? "pela mudança aceita" : $"pelas {merge.Accepted.Count} mudanças aceitas")}.");
            foreach (var output in built.Files) AnsiConsole.MarkupLineInterpolated($"  {output}");
            AnsiConsole.MarkupLine("Nada foi instalado. O pacote toma o lugar dos mods que ele junta: eles não devem ficar ligados ao mesmo tempo.");
            return CliContext.Ok;
        });
        return command;
    }

    private static string Pick(string text, IReadOnlyList<string> ids) =>
        ModReference.Match(text, ids) ?? throw new EditException($"\"{text}\" não aponta para um só dos mods deste merge: {string.Join(", ", ids)}.");

    private static void Print(MergePlan plan, int limit)
    {
        AnsiConsole.MarkupLineInterpolated($"[bold]{string.Join(" + ", plan.Request.Mods.Select(m => m.Name))}[/]");
        var outcome = plan.Outcome;
        var assets = outcome.Accepted.Select(a => a.Change.Path.Asset).Concat(outcome.Conflicts.Select(c => c.Path.Asset)).Distinct(StringComparer.OrdinalIgnoreCase);
        MergeReport.PrintSummary(assets.Select(path => new SharedAsset(
            path,
            [.. plan.Request.Mods.Where(m => m.Assets.Any(a => a.GamePath.Equals(path, StringComparison.OrdinalIgnoreCase))).Select(m => m.Id)],
            new MergeOutcome([.. outcome.Accepted.Where(a => a.Change.Path.Asset.Equals(path, StringComparison.OrdinalIgnoreCase))], [.. outcome.Conflicts.Where(c => c.Path.Asset.Equals(path, StringComparison.OrdinalIgnoreCase))]))));
        if (plan.Ignored.Count > 0) AnsiConsole.MarkupLineInterpolated($"  [grey]{MergeReport.Count(plan.Ignored.Count, "mudança ignorada", "mudanças ignoradas")} por parecer só tabela velha[/]");
        foreach (var warning in plan.Warnings) AnsiConsole.MarkupLineInterpolated($"[red]![/] {warning}");
        if (outcome.Conflicts.Count == 0) return;
        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine("[bold]Conflitos[/]");
        MergeReport.Print(outcome.Conflicts, limit);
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
            if (conflict.Path.Row is not null && !conflict.Path.Field.IsEmpty) options.Add(("digitar um valor", () => choices.Add(conflict.Id, Choice.Typed(AnsiConsole.Prompt(new TextPrompt<string>("Valor:").AllowEmpty())))));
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

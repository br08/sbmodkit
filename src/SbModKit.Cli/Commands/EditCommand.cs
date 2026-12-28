using System.CommandLine;
using SbModKit.Core.Domain;
using SbModKit.Diff;
using SbModKit.Workspace;
using Spectre.Console;

namespace SbModKit.Cli.Commands;

/// <summary><c>sbmod edit</c>: gera uma versão do mod sem alguns grupos ou com valores trocados (F4).</summary>
internal static class EditCommand
{
    private const int DependentLimit = 20;

    public static Command Create()
    {
        var mod = new Argument<string>("mod") { Description = Tr("Name of the mod, or the path of a zip, 7z, rar or .utoc that isn't installed. If the file has more than one mod, put its name at the end: Hair.zip/Blue_P.") };
        var off = new Option<string[]>("--off") { Description = Tr("Turns off a group, by the number or name shown in the diff, or a single change, by its code. Can be repeated."), HelpName = Tr("group") };
        var set = new Option<string[]>("--set") { Description = Tr("Changes a value: Table/Row/Field=value, or the code of the change instead of the address. Can be repeated."), HelpName = Tr("entry=value") };
        var name = new Option<string?>("--out") { Description = Tr("Name of the package. Default: <mod>_edited_P. The package is shown with the given name; its files also get the ending _P, if it's missing."), HelpName = Tr("name") };
        var dryRun = new Option<bool>("--dry-run") { Description = Tr("Only shows what would be done.") };
        var replace = new Option<bool>("--replace") { Description = Tr("Writes over a package with the same name made from other mods, or of another type, or over a copy that you saved there. Without it, the command refuses.") };
        var keepBroken = FixReport.CreateOption();
        var command = new Command("edit", Tr("Builds a version of the mod without some groups of changes or with some values changed. Cells with malformed JSON come out repaired. The original mod isn't touched.")) { mod, off, set, keepBroken, name, dryRun, replace };
        command.SetWorkspaceAction(async (workspace, parse, cancellation) =>
        {
            var request = new EditRequest { Off = parse.GetValue(off) ?? [], Set = parse.GetValue(set) ?? [], KeepBrokenJson = parse.GetValue(keepBroken) };
            var package = await workspace.FindModAsync(parse.GetRequiredValue(mod), cancellation);
            // Sem pedir nada, ainda dá para gerar o mod só com as células malformadas consertadas.
            if (request.Off.Count == 0 && request.Set.Count == 0 && (request.KeepBrokenJson || !(await workspace.Differ.DiffAsync(package, cancellation: cancellation)).FixedCells.Any()))
            {
                Say.Line("Say what to change with [bold]--off[/] or [bold]--set[/]. [bold]sbmod diff[/] shows the mod's groups.");
                return CliContext.NeedsDecision;
            }
            var plan = await workspace.PlanEditAsync(package, request, cancellation);
            Print(plan);
            if (parse.GetValue(dryRun)) return CliContext.Ok;

            return await BuildAsync(workspace, plan, parse.GetValue(name), parse.GetValue(replace), cancellation);
        });
        return command;
    }

    /// <summary>Gera o pacote de uma edição e mostra onde ele ficou.</summary>
    /// <param name="replace">Grava por cima de outro pacote com o mesmo nome.</param>
    public static async Task<int> BuildAsync(SbWorkspace workspace, EditPlan plan, string? name, bool replace, CancellationToken cancellation)
    {
        AnsiConsole.WriteLine();
        var built = await AnsiConsole.Status().StartAsync(Tr("Building the package and checking the result…"), _ => workspace.BuildEditAsync(plan, name, replace, cancellation));
        Say.Plural(
            plan.Accepted.Count, "[green]Package checked:[/] the change above is the only difference from the game.",
            "[green]Package checked:[/] the {0} changes above are the only differences from the game.");
        foreach (var file in built.Files) AnsiConsole.MarkupLineInterpolated($"  {file}");
        foreach (var note in PackageNeeds.Describe(built.Manifest, workspace.Names)) AnsiConsole.MarkupLineInterpolated($"[yellow]![/] {note}");
        Say.Line($"Nothing was installed. To put it in the game in place of {plan.Mod.Name}: sbmod install {built.Manifest.Package}");
        return CliContext.Ok;
    }

    public static void Print(EditPlan plan)
    {
        AnsiConsole.MarkupLineInterpolated($"[bold]{plan.Mod.Id}[/]");
        FixReport.Print(plan.FixedCells.Select(f => ((string?)null, f)));
        if (plan.Off.Count > 0)
        {
            Say.Line("Off:");
            PrintGroups(plan, "[red]-[/]", plan.Off);
        }
        if (plan.Dependents.Count > 0)
        {
            Say.Line("This also undoes:");
            foreach (var dependent in plan.Dependents.Take(DependentLimit)) AnsiConsole.MarkupLineInterpolated($"  [red]-[/] {ChangeText.Address(dependent.Change.Path)} [grey]({dependent.Reason})[/]");
            if (plan.Dependents.Count > DependentLimit) Say.Line($"  [grey]… and {plan.Dependents.Count - DependentLimit} more[/]");
        }
        if (plan.Custom.Count > 0)
        {
            Say.Line("Changed values:");
            foreach (var custom in plan.Custom)
            {
                // Digitar o valor do jogo desfaz a mudança, e aí ela não está mais entre as aceitas.
                var change = plan.Accepted.FirstOrDefault(c => c.Path.Equals(custom.Path) || c.Path.Contains(custom.Path));
                AnsiConsole.MarkupLineInterpolated($"  [yellow]~[/] {ChangeText.Address(custom.Path)}: {(change is null ? Tr($"{custom.Text} [the same as in the game]") : change.Path.Equals(custom.Path) ? ChangeText.Values(change) : custom.Text)}");
            }
        }
        if (plan.Groups.SelectMany(g => g.Changes).Any(plan.Accepted.Contains)) Say.Line("Still on:");
        PrintGroups(plan, "[green]+[/]", plan.Accepted);
        foreach (var warning in plan.Warnings) AnsiConsole.MarkupLineInterpolated($"[red]![/] {warning}");
    }

    /// <summary>Os grupos que têm alguma das mudanças, com quantas são quando não são todas.</summary>
    private static void PrintGroups(EditPlan plan, string sign, IEnumerable<Change> changes)
    {
        var wanted = changes.ToHashSet();
        for (var i = 0; i < plan.Groups.Count; i++)
        {
            var group = plan.Groups[i];
            var found = group.Changes.Count(wanted.Contains);
            if (found == 0) continue;
            var count = found == group.Changes.Count ? Plural(found, "{0} change", "{0} changes") : Plural(group.Changes.Count, "{1} of {0} change", "{1} of {0} changes", found);
            AnsiConsole.MarkupLine($"  {sign} {i + 1} {Markup.Escape(group.Title)} [grey]({count})[/]");
        }
    }
}

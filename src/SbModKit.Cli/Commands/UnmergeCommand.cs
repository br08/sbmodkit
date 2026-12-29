using System.CommandLine;
using SbModKit.Core.Domain;
using SbModKit.Workspace;
using Spectre.Console;

namespace SbModKit.Cli.Commands;

/// <summary><c>sbmod unmerge</c>: desliga um resultado de junção e liga os mods de que ele foi feito.</summary>
internal static class UnmergeCommand
{
    public static Command Create()
    {
        var package = new Argument<string>(Tr("package")) { Description = Tr("Package made by a merge: its name, a part of it or the path of its .pak.") };
        var command = new Command("unmerge", Tr("Undoes the merge of a package: it's turned off, and the mods it was made from are turned back on. Shows the plan and asks for confirmation.")) { package, Confirmation.Option };
        command.SetWorkspaceAction(async (workspace, parse, cancellation) =>
        {
            var mod = await workspace.FindToToggleAsync(parse.GetRequiredValue(package), isOn: false, cancellation);
            if (mod.GeneratedAs == PackageKind.Merge)
            {
                Say.Line($"[bold]{mod.Label}[/] merges:");
                foreach (var source in PackageSource.Find(mod, (await workspace.ScanAsync(cancellation: cancellation)).Mods))
                {
                    AnsiConsole.MarkupLineInterpolated($"  {source.Mod?.Label ?? workspace.Names.Of(source.Input.Mod)} [grey]({(source.Mod is null ? Tr("no longer in the game") : source.Mod.Enabled ? Tr("on") : Tr("off"))})[/]");
                }
                AnsiConsole.WriteLine();
            }
            var preview = await workspace.Profiles.PlanUnmergeAsync(mod, cancellation);
            var plan = preview.Plan;
            if (plan.Steps.Count == 0)
            {
                Say.Line("There's nothing to change: the merge is already undone.");
                return CliContext.Ok;
            }
            AnsiConsole.MarkupLineInterpolated($"[bold]{UnmergeText.ToDo(preview.Unmerged!, workspace.Names)}[/]:");
            SwitchReport.Print(plan, workspace.Game.Paks);
            foreach (var note in preview.Notes) AnsiConsole.MarkupLineInterpolated($"[yellow]![/] {note}");
            if (!await Confirmation.IsGivenAsync(parse, plan.Code, UnmergeText.Promise, cancellation)) return CliContext.NeedsDecision;

            workspace.Profiles.Execute(preview, plan.Code);
            Say.Line($"[green]Done.[/] {UnmergeText.Done(preview, workspace.Names)}. To go back:");
            CliContext.WriteUnwrapped("  sbmod profile undo");
            return CliContext.Ok;
        });
        return command;
    }
}

using System.CommandLine;
using SbModKit.Core;
using SbModKit.Install;
using SbModKit.Workspace;
using Spectre.Console;

namespace SbModKit.Cli.Commands;

/// <summary><c>sbmod toggle</c>: liga e desliga mods avulsos (F9).</summary>
internal static class ToggleCommand
{
    public static Command Create()
    {
        var on = Mods("--on", Tr("Mod to turn on: its name, a part of it or the path of its .pak. Can be repeated."));
        var off = Mods("--off", Tr("Mod to turn off: its name, a part of it or the path of its .pak. Can be repeated."));
        var command = new Command("toggle", Tr("Turns mods in ~mods on and off, one or several at once. What's turned off goes to ~mods_disabled and returns to its place when it's turned on. Shows the plan and asks for confirmation.")) { on, off, Confirmation.Option };
        command.Validators.Add(result =>
        {
            if ((result.GetValue(on) ?? []).Length + (result.GetValue(off) ?? []).Length == 0) result.AddError(Tr("Say what to change: --off <mod> to turn off, --on <mod> to turn on."));
        });
        command.SetWorkspaceAction(async (workspace, parse, cancellation) =>
        {
            var toggles = new List<ModToggle>();
            foreach (var name in parse.GetValue(off) ?? []) toggles.Add(new ModToggle(await workspace.FindToToggleAsync(name, isOn: false, cancellation), false));
            foreach (var name in parse.GetValue(on) ?? []) toggles.Add(new ModToggle(await workspace.FindToToggleAsync(name, isOn: true, cancellation), true));
            if (toggles.GroupBy(t => t.Mod.Files.FirstOrDefault() ?? t.Mod.Id, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Select(t => t.IsOn).Distinct().Count() > 1) is { } both) throw new WorkspaceException(Tr($"{both.First().Mod.Label} is in both --on and --off."));

            var preview = await workspace.Profiles.PlanToggleAsync(toggles, cancellation);
            var plan = preview.Plan;
            if (plan.Steps.Count == 0)
            {
                Say.Line("There's nothing to change: the mods are already as requested.");
                return CliContext.Ok;
            }
            AnsiConsole.MarkupLineInterpolated($"[bold]{ToggleText.ToDo(plan.Mods, workspace.Names)}[/]:");
            SwitchReport.Print(plan, workspace.Game.Paks);
            foreach (var note in preview.Notes) AnsiConsole.MarkupLineInterpolated($"[yellow]![/] {note}");
            if (!await Confirmation.IsGivenAsync(parse, plan.Code, ToggleText.Promise, cancellation)) return CliContext.NeedsDecision;

            workspace.Profiles.Execute(preview, plan.Code);
            Say.Line($"[green]Done.[/] {ToggleText.Done(plan.Mods, workspace.Names)}. To undo it:");
            CliContext.WriteUnwrapped("  sbmod profile undo");
            return CliContext.Ok;
        });
        return command;
    }

    private static Option<string[]> Mods(string name, string description) => new(name) { Description = description, HelpName = "mod", AllowMultipleArgumentsPerToken = true };
}

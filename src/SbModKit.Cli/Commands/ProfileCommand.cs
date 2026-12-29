using System.CommandLine;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Workspace;
using Spectre.Console;

namespace SbModKit.Cli.Commands;

/// <summary><c>sbmod profile</c>: guarda conjuntos de mods e troca de um para outro (F9).</summary>
internal static class ProfileCommand
{
    public static Command Create()
    {
        var command = new Command("profile", Tr("Saves which mods are on in ~mods and switches from one set to another. Without a subcommand, lists the profiles and what each switch would do."))
        {
            CreateSave(), CreateUse(), CreateUndo(), CreateRename(), CreateDelete(),
        };
        command.SetWorkspaceAction(async (workspace, _, cancellation) =>
        {
            List(await workspace.Profiles.ViewAsync(cancellation: cancellation), workspace.Names);
            return CliContext.Ok;
        });
        return command;
    }

    private static Argument<string> Name(string? description = null) => new(Tr("name")) { Description = description ?? Tr("Name of the profile, in upper or lower case.") };

    private static Command CreateSave()
    {
        var name = Name(Tr("Name of the profile. If it has spaces, put it in quotes."));
        var replace = new Option<bool>("--replace") { Description = Tr("Saves over a profile with the same name.") };
        var command = new Command("save", Tr("Saves the mods that are on now, with the place of each one. Doesn't touch ~mods.")) { name, replace };
        command.SetWorkspaceAction(async (workspace, parse, cancellation) =>
        {
            var (given, overwrite) = (parse.GetRequiredValue(name), parse.GetValue(replace));
            if (!overwrite && workspace.Profiles.FindName(given) is { } taken)
            {
                Say.Line($"[yellow]There's already a profile named {taken}.[/] Nothing was saved. To save over it, run it again with --replace.");
                return CliContext.NeedsDecision;
            }
            var profile = await workspace.Profiles.SaveAsync(given, overwrite, cancellation);
            Say.Plural(
                profile.Mods.Count(m => m.IsOn), "[green]Saved.[/] {0} active mod in [bold]{1}[/]. To return to this set:", "[green]Saved.[/] {0} active mods in [bold]{1}[/]. To return to this set:", profile.Name);
            CliContext.WriteUnwrapped($"  sbmod profile use \"{profile.Name}\"");
            return CliContext.Ok;
        });
        return command;
    }

    private static Command CreateUse()
    {
        var name = Name();
        var search = new Option<bool>("--search-downloads") { Description = Tr("Looks in the downloads folder for the profile's mods that are missing from the game, and includes the ones it finds in the switch. Without it, the question is asked along the way, if there's a terminal to answer in.") };
        var command = new Command("use", Tr("Leaves ~mods as it was when the profile was saved: what isn't part of it goes to ~mods_disabled, and what is part of it comes back. Shows the plan and asks for confirmation.")) { name, search, Confirmation.Option };
        command.SetWorkspaceAction(async (workspace, parse, cancellation) =>
        {
            var preview = await workspace.Profiles.PlanAsync(parse.GetRequiredValue(name), cancellation, parse.GetValue(search));
            if (preview is { Missing.Count: > 0, Search: null } && !Confirmation.IsCodeGiven(parse) && Confirmation.CanAsk && AsksToSearch(preview, workspace))
            {
                preview = await workspace.Profiles.PlanAsync(preview.Plan.Profile, cancellation, searchDownloads: true);
            }
            var plan = preview.Plan;
            if (plan.Steps.Count == 0)
            {
                if (preview.Missing.Count == 0) Say.Line($"There's nothing to move: the active mods are already the ones in the profile [bold]{plan.Profile}[/].");
                else Say.Line($"There's nothing to move: the active mods are already the ones in the profile [bold]{plan.Profile}[/], except the missing ones.");
                PrintDifferences(preview, workspace.Game.Paks, workspace.Names);
                return CliContext.Ok;
            }
            Say.Line($"Switch to the profile [bold]{plan.Profile}[/]: {Summary(plan)}");
            SwitchReport.Print(plan, workspace.Game.Paks);
            PrintDifferences(preview, workspace.Game.Paks, workspace.Names);
            if (!preview.IsSaved) Say.Line("[yellow]Warning:[/] the current set isn't saved in any profile. To be able to return to it whenever you want, save it first: sbmod profile save <name>");
            if (!await Confirmation.IsGivenAsync(parse, plan.Code, Promise(plan), cancellation)) return CliContext.NeedsDecision;

            workspace.Profiles.Execute(preview, plan.Code);
            Say.Line("[green]Switched.[/] To undo this switch:");
            CliContext.WriteUnwrapped("  sbmod profile undo");
            return CliContext.Ok;
        });
        return command;
    }

    /// <summary>Pergunta se é para procurar nos downloads os mods que faltam.</summary>
    private static bool AsksToSearch(SwitchPreview preview, SbWorkspace workspace)
    {
        AnsiConsole.MarkupLineInterpolated($"[yellow]{MissingText.Title(preview.Missing.Count, preview.Plan.Profile)}:[/] {string.Join(", ", workspace.Names.ListOf(preview.Missing.Select(m => m.Mod)))}");
        AnsiConsole.MarkupLineInterpolated($"{MissingText.Question(preview.Missing.Count, workspace.DownloadsDirectory)}");
        return Confirmation.Accepts(Tr($"Type {Confirmation.Yes} to search, or just press Enter to go on without searching:"));
    }

    private static Command CreateUndo()
    {
        var command = new Command("undo", Tr("Undoes the last change to the active mods (a profile switch, an sbmod toggle or a change to the folder names), if the mods haven't moved since then. Shows the plan and asks for confirmation.")) { Confirmation.Option };
        command.SetWorkspaceAction(async (workspace, parse, cancellation) =>
        {
            var preview = workspace.Profiles.PlanUndo();
            var plan = preview.Plan;
            var record = SwitchRecord.Load(preview.Record!);
            if (record.IsFolders) Say.Line($"Undo the last change ({FolderText.Done(record, workspace.Names)}, on {record.StartedAt:yyyy-MM-dd HH:mm}):");
            else if (record.IsToggle) Say.Line($"Undo the last change ({ToggleText.Done(record.Mods, workspace.Names)}, on {record.StartedAt:yyyy-MM-dd HH:mm}):");
            else Say.Line($"Undo the switch to the profile [bold]{plan.Profile}[/], made on {record.StartedAt:yyyy-MM-dd HH:mm}: {Summary(plan)}");
            if (record.IsFolders) FoldersCommand.Print(plan, workspace.Game);
            else SwitchReport.Print(plan, workspace.Game.Paks);
            if (!await Confirmation.IsGivenAsync(parse, plan.Code, Promise(plan), cancellation)) return CliContext.NeedsDecision;
            workspace.Profiles.Execute(preview, plan.Code);
            Say.Line("[green]Undone.[/] The mods are as they were before the change.");
            return CliContext.Ok;
        });
        return command;
    }

    private static Command CreateRename()
    {
        var name = Name();
        var newName = new Argument<string>(Tr("new-name")) { Description = Tr("The new name.") };
        var command = new Command("rename", Tr("Gives a profile another name. Doesn't touch the mods.")) { name, newName };
        command.SetWorkspaceAction((workspace, parse, _) =>
        {
            Say.Line($"The profile is now called [bold]{workspace.Profiles.Rename(parse.GetRequiredValue(name), parse.GetRequiredValue(newName))}[/].");
            return Task.FromResult(CliContext.Ok);
        });
        return command;
    }

    private static Command CreateDelete()
    {
        var name = Name();
        var command = new Command("delete", Tr("Deletes a profile. The mods stay where they are.")) { name };
        command.SetWorkspaceAction((workspace, parse, _) =>
        {
            Say.Line($"The profile [bold]{workspace.Profiles.Delete(parse.GetRequiredValue(name))}[/] was deleted. The mods stayed where they were.");
            return Task.FromResult(CliContext.Ok);
        });
        return command;
    }

    private static void List(ProfileOverview view, ModNames names)
    {
        if (view.Interruption is not null) AnsiConsole.MarkupLineInterpolated($"[red]![/] {view.Interruption}");
        if (view.Profiles.Count == 0) Say.Line("No profile saved yet.");
        foreach (var state in view.Profiles)
        {
            Say.Plural(
                state.Profile.Mods.Count(m => m.IsOn), "[bold]{1}[/], {0} active mod, saved on {2}", "[bold]{1}[/], {0} active mods, saved on {2}", state.Profile.Name, $"{state.Profile.SavedAt.ToLocalTime():yyyy-MM-dd HH:mm}");
            if (state.IsCurrent) Say.Line("  [green]it's the current one[/]");
            else if (state.IsCurrentWithChanges) Say.Line("  [green]it's the current one[/], with differences");
            else if (state.Plan is { } plan) Say.Line($"  switch to it: {Summary(plan)}");
            else if (state.Problem is { } problem) AnsiConsole.MarkupLineInterpolated($"  [yellow]{problem}[/]");
            if (state.Plan is { Missing.Count: > 0 } lacking) Say.Line($"  [yellow]{lacking.Missing.Count} missing:[/] {Some(lacking.Missing)}");
            if (state.Plan is { Changed.Count: > 0 } updated) Say.Line($"  [yellow]{updated.Changed.Count} changed since then:[/] {Some(updated.Changed)}");
        }
        foreach (var problem in view.Unreadable) AnsiConsole.MarkupLineInterpolated($"[yellow]![/] {problem}");
        if (view.StillLoaded.Count > 0)
        {
            Say.Plural(
                view.StillLoaded.Count, "[yellow]![/] {0} mod is in ~mods_disabled without {1} at the end of its file names, and the game probably still loads it: {2}",
                "[yellow]![/] {0} mods are in ~mods_disabled without {1} at the end of their file names, and the game probably still loads them: {2}", GameLayout.DisabledSuffix, Some(view.StillLoaded));
        }
        if (view.Interruption is null && !view.IsSaved)
        {
            if (view.IsAlmostSaved)
            {
                Say.Plural(
                    view.ModsOn, "The current set, with {0} active mod, doesn't exactly match any profile. To save it: sbmod profile save <name>",
                    "The current set, with {0} active mods, doesn't exactly match any profile. To save it: sbmod profile save <name>");
            }
            else
            {
                Say.Plural(
                    view.ModsOn, "The current set, with {0} active mod, isn't saved in any profile. To save it: sbmod profile save <name>",
                    "The current set, with {0} active mods, isn't saved in any profile. To save it: sbmod profile save <name>");
            }
        }
        if (view.LastSwitch is not { } last) return;
        var after = last.Problem ?? Tr("To undo it: sbmod profile undo");
        if (last.Record.IsFolders) Say.Line($"Last change: {FolderText.Done(last.Record, names)}, on {last.Record.StartedAt:yyyy-MM-dd HH:mm}. {after}");
        else if (last.Record.IsToggle) Say.Line($"Last change: {ToggleText.Done(last.Record.Mods, names)}, on {last.Record.StartedAt:yyyy-MM-dd HH:mm}. {after}");
        else Say.Line($"Last switch: to [bold]{last.Record.Profile}[/], on {last.Record.StartedAt:yyyy-MM-dd HH:mm}. {after}");
    }

    /// <summary>No que o resultado não vai ser igual ao que foi guardado.</summary>
    private static void PrintDifferences(SwitchPreview preview, string paks, ModNames names)
    {
        foreach (var note in preview.Search is { } search ? MissingText.NotesOf(search, names) : []) AnsiConsole.MarkupLineInterpolated($"[yellow]![/] {note}");
        foreach (var (mod, archives) in preview.Missing.Where(m => preview.Search?.Unsure.Any(u => u.Mod == m.Mod) != true))
        {
            var effect = archives.Count == 0
                ? Tr("the switch is made without it")
                : Tr($"there's {Path.GetRelativePath(paks, archives[0])}, with its name: the switch doesn't extract compressed files, so extract it first if you want the mod");
            if (preview.Search is null) Say.Line($"[yellow]![/] [bold]{mod}[/] is no longer in ~mods or ~mods_disabled; {effect}");
            else Say.Line($"[yellow]![/] [bold]{mod}[/] is no longer in ~mods or ~mods_disabled, nor in the downloads; {effect}");
        }
        if (preview is { Missing.Count: > 0, Search: null }) Say.Line("To look for what's missing in the downloads folder, run it again with [bold]--search-downloads[/].");
        foreach (var mod in preview.Plan.Changed) Say.Line($"[yellow]![/] [bold]{mod}[/] was updated or replaced after the profile was saved; the current version is used");
    }

    private static string Summary(SwitchPlan plan) => string.Join(", ", new[]
    {
        plan.Count(SwitchChange.Leaves) is > 0 and var leave ? Plural(leave, "{0} turned off", "{0} turned off") : null,
        plan.Count(SwitchChange.Enters) is > 0 and var enter ? Plural(enter, "{0} turned on", "{0} turned on") : null,
        plan.Count(SwitchChange.Moves) is > 0 and var move ? Plural(move, "{0} moved", "{0} moved") : null,
    }.OfType<string>());

    private static string Some(IReadOnlyList<string> mods) => mods.Count > 5 ? Tr($"{string.Join(", ", mods.Take(5))} and {mods.Count - 5} more") : string.Join(", ", mods);

    private static string Promise(SwitchPlan plan) => MissingText.Promise(plan, "sbmod profile undo");
}

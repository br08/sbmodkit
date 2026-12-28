using System.CommandLine;
using SbModKit.Core.Domain;
using SbModKit.Diff;
using SbModKit.Merge;
using SbModKit.Workspace;
using Spectre.Console;

namespace SbModKit.Cli.Commands;

/// <summary><c>sbmod rebase</c>: refaz um pacote depois de uma atualização do jogo (F7).</summary>
internal static class RebaseCommand
{
    private const int Limit = 15;

    public static Command Create()
    {
        var package = new Argument<string?>(Tr("package")) { Description = Tr("Name of the package, or its folder. Without it, lists the packages and says which ones need to be rebuilt."), Arity = ArgumentArity.ZeroOrOne };
        var keep = new Option<bool>("--keep-reversions") { Description = Tr("Keeps the mods' changes that only bring back the previous version of the game.") };
        var resolutions = new Option<string?>("--resolutions") { Description = Tr("File with the decisions for the new conflicts."), HelpName = "res.json" };
        var prefer = new Option<string?>("--prefer") { Description = Tr("This mod wins the conflicts that still have no decision."), HelpName = "mod" };
        var all = new Option<bool>("--all") { Description = Tr("Doesn't shorten long lists.") };
        var dryRun = new Option<bool>("--dry-run") { Description = Tr("Only shows what would be done.") };
        var replace = new Option<bool>("--replace") { Description = Tr("Also writes over a copy that you saved in the output folder with the name of the package. Without it, the command refuses.") };
        var command = new Command("rebase", Tr("Rebuilds a package for the current version of the game, with the same decisions.")) { package, keep, resolutions, prefer, all, dryRun, replace };
        command.SetWorkspaceAction(async (workspace, parse, cancellation) =>
        {
            if (parse.GetValue(package) is not { } name)
            {
                List(workspace);
                return CliContext.Ok;
            }
            var plan = await workspace.PlanRebaseAsync(name, parse.GetValue(keep), cancellation);
            Print(plan, workspace.Build, parse.GetValue(all) ? int.MaxValue : Limit);
            // Refazer é gerar de novo este mesmo pacote, ainda que os mods dele tenham mudado de nome. Só uma cópia que o
            // usuário guardou com o mesmo nome pede --replace.
            var replaces = parse.GetValue(replace) || workspace.FindPackageClash(plan.Manifest.Package, plan.Manifest.Kind, plan.Manifest.Inputs.Select(i => i.Mod))?.SavedAt is null;
            if (plan.Merge is { } merge)
            {
                MergeFlow.Print(merge, parse.GetValue(all));
                if (parse.GetValue(dryRun)) return CliContext.Ok;
                // Uma decisão nova no arquivo vale mais que a do manifesto.
                var choices = new Dictionary<string, Choice>(plan.Choices);
                foreach (var (id, choice) in MergeFlow.Load(parse.GetValue(resolutions), merge)) choices[id] = choice;
                return await MergeFlow.FinishAsync(workspace, merge, plan.Manifest.Package, choices, parse.GetValue(prefer), replaces, cancellation);
            }
            EditCommand.Print(plan.Edit!);
            return parse.GetValue(dryRun) ? CliContext.Ok : await EditCommand.BuildAsync(workspace, plan.Edit!, plan.Manifest.Package, replaces, cancellation);
        });
        return command;
    }

    private static void List(SbWorkspace workspace)
    {
        Say.Line($"Installed version of the game: compiled on {workspace.Build.CompiledAt:yyyy-MM-dd}");
        var packages = workspace.FindPackages();
        if (packages.Count == 0) Say.Line($"No package built with SBModKit in {workspace.OutputDirectory} or in ~mods.");
        foreach (var package in packages)
        {
            var state = package.IsCurrent ? Tr("[green]up to date[/]") : Tr($"[yellow]made for the version from {package.Manifest.Game.CompiledAt:yyyy-MM-dd}; rebuild it with: sbmod rebase {Markup.Escape(package.Manifest.Package)}[/]");
            AnsiConsole.MarkupLine($"  [bold]{Markup.Escape(package.Manifest.Package)}[/]{(package.IsInstalled ? $" [grey]({Tr("installed")})[/]" : "")}: {state}");
        }
    }

    private static void Print(RebasePlan plan, GameBuild build, int limit)
    {
        var manifest = plan.Manifest;
        if (manifest.Game.Id == build.Id) Say.Line($"[bold]{manifest.Package}[/], made for the current version of the game, rebuilt on the one from {build.CompiledAt:yyyy-MM-dd}");
        else Say.Line($"[bold]{manifest.Package}[/], made for the version from {manifest.Game.CompiledAt:yyyy-MM-dd}, rebuilt on the one from {build.CompiledAt:yyyy-MM-dd}");
        foreach (var note in plan.Notes) AnsiConsole.MarkupLineInterpolated($"[red]![/] {note}");
        if (plan.Reverted.Count > 0)
        {
            Say.Plural(
                plan.Reverted.Count, "{0} change is left out because it would only undo the game's update (use --keep-reversions to keep it):",
                "{0} changes are left out because they would only undo the game's update (use --keep-reversions to keep them):");
            foreach (var change in plan.Reverted.Take(limit)) AnsiConsole.MarkupLineInterpolated($"  [red]-[/] {ChangeText.Address(change.Path)}: {ChangeText.Values(change, 90)}");
            if (plan.Reverted.Count > limit) Say.Line($"  [grey]… and {plan.Reverted.Count - limit} more (use --all to see them all)[/]");
        }
        if (plan.Choices.Count > 0) Say.Plural(plan.Choices.Count, "{0} conflict already decided before", "{0} conflicts already decided before");
        foreach (var decision in plan.Unused.Take(limit)) Say.Line($"  [grey]{ChangeText.Address(decision.Path)}: the previous decision no longer applies[/]");
        if (plan.Unused.Count > limit) Say.Line($"  [grey]… and {plan.Unused.Count - limit} more[/]");
    }
}

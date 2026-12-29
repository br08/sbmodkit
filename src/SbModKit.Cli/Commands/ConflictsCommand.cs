using System.CommandLine;
using SbModKit.Core.Domain;
using SbModKit.Edit;
using SbModKit.Merge;
using Spectre.Console;

namespace SbModKit.Cli.Commands;

/// <summary><c>sbmod conflicts</c>: o que os mods ligados disputam entre si, valor a valor (F5).</summary>
internal static class ConflictsCommand
{
    private const int Limit = 10;

    public static Command Create()
    {
        var mods = new Argument<string[]>("mods") { Description = Tr("Mods to compare, from ~mods or LogicMods. If none is given, all the active ones."), Arity = ArgumentArity.ZeroOrMore };
        var all = new Option<bool>("--all") { Description = Tr("Shows all the conflicts.") };
        var command = new Command("conflicts", Tr("Shows where the mods conflict with each other, and what a merge would combine by itself.")) { mods, all };
        command.SetWorkspaceAction(async (workspace, parse, cancellation) =>
        {
            var chosen = new List<ModPackage>();
            foreach (var name in parse.GetValue(mods) ?? []) chosen.Add(await workspace.FindPakModAsync(name, cancellation));
            var report = await workspace.FindConflictsAsync(chosen.Count > 0 ? chosen : null, cancellation);
            if (report.Assets.Count == 0)
            {
                Say.Line($"[green]None of the files is in more than one of the {report.Mods.Count} mods compared.[/]");
                return CliContext.Ok;
            }
            Say.Plural(
                report.Assets.Count, "[bold]{0} file is in more than one mod.[/] Without a merge, only one of them has an effect on it.",
                "[bold]{0} files are in more than one mod.[/] Without a merge, only one of them has an effect on each file.");
            MergeReport.PrintSummary(report.Assets, report.Mods);

            var conflicts = report.Assets.SelectMany(a => a.Outcome.Conflicts).Where(c => c.Path.Export is not null).ToList();
            if (conflicts.Count > 0)
            {
                AnsiConsole.WriteLine();
                Say.Line("[bold]Conflicting values[/]");
                MergeReport.Print(conflicts, parse.GetValue(all) ? int.MaxValue : Limit);
            }
            AnsiConsole.WriteLine();
            var logicMods = report.Mods.Where(m => m.Kind == ModKind.LogicMod).Select(m => m.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (report.Assets.Any(a => a.Mods.Any(logicMods.Contains)))
            {
                Say.Line("The mods in LogicMods are loaded by UE4SS and don't go into packages: only their content is compared.");
            }
            var package = PackageName.DefaultMerge;
            Say.Line($"To merge mods into a single package: [bold]sbmod merge <mods…>[/] (the package comes out as {package}).");
            return CliContext.Ok;
        });
        return command;
    }
}

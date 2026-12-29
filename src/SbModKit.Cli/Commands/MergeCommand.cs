using System.CommandLine;
using SbModKit.Core.Domain;
using SbModKit.Edit;
using SbModKit.Workspace;

namespace SbModKit.Cli.Commands;

/// <summary><c>sbmod merge</c>: junta mods num pacote só, valor a valor (F5).</summary>
internal static class MergeCommand
{
    public static Command Create()
    {
        var mods = new Argument<string[]>("mods") { Description = Tr("Mods to merge: names, or paths of zip, 7z, rar or .utoc files that aren't installed. If the file has more than one mod, put its name at the end: Hair.zip/Blue_P."), Arity = ArgumentArity.OneOrMore };
        var standard = PackageName.DefaultMerge;
        var name = new Option<string>("--out")
        {
            Description = Tr($"Name of the package. The default, {standard}, comes before the other mods in alphabetical order, so the game uses the package for the files that they also have. The package is shown with the given name; its files also get the ending {PackageName.Suffix}, if it's missing."),
            HelpName = Tr("name"),
            DefaultValueFactory = _ => standard,
        };
        var resolutions = new Option<string?>("--resolutions") { Description = Tr("File with the decisions for the conflicts. A template is created when there's something left to decide."), HelpName = "res.json" };
        var prefer = new Option<string?>("--prefer") { Description = Tr("This mod wins the conflicts that still have no decision."), HelpName = "mod" };
        var ignore = new Option<string[]>("--ignore-suspect") { Description = Tr("Ignores the suspicious changes of this mod: the ones that seem to be just an old table and the ones that mention shows or files that don't exist. Can be repeated."), HelpName = "mod" };
        var keepBroken = FixReport.CreateOption();
        var all = new Option<bool>("--all") { Description = Tr("Shows all the conflicts.") };
        var dryRun = new Option<bool>("--dry-run") { Description = Tr("Only shows what would be done.") };
        var replace = new Option<bool>("--replace") { Description = Tr("Writes over a package with the same name made from other mods, or of another type, or over a copy that you saved there. Without it, the command refuses.") };
        var command = new Command("merge", Tr("Merges several mods into a single package, value by value. The original mods aren't touched.")) { mods, name, resolutions, prefer, ignore, keepBroken, all, dryRun, replace };
        command.SetWorkspaceAction(async (workspace, parse, cancellation) =>
        {
            var package = parse.GetRequiredValue(name);
            // Um nome que não serve é recusado já, e não depois da comparação, que demora.
            PackageName.Normalize(package);
            var chosen = new List<ModPackage>();
            foreach (var query in parse.GetRequiredValue(mods)) chosen.Add(await workspace.FindModAsync(query, cancellation));
            var ids = chosen.Select(m => m.Id).ToList();
            var request = new MergeRequest { Mods = chosen, IgnoreSuspect = [.. (parse.GetValue(ignore) ?? []).Select(m => MergeFlow.Pick(m, ids))], KeepBrokenJson = parse.GetValue(keepBroken) };
            var plan = await workspace.PlanMergeAsync(request, cancellation);
            MergeFlow.Print(plan, parse.GetValue(all));
            if (parse.GetValue(dryRun)) return CliContext.Ok;
            var choices = MergeFlow.Load(parse.GetValue(resolutions), plan);
            return await MergeFlow.FinishAsync(workspace, plan, package, choices, parse.GetValue(prefer), parse.GetValue(replace), cancellation);
        });
        return command;
    }
}

using SbModKit.Core;
using SbModKit.Install;
using Spectre.Console;

namespace SbModKit.Cli.Commands;

/// <summary>O plano de uma mudança dos mods ligados, na tela.</summary>
internal static class SwitchReport
{
    /// <summary>Um bloco por tipo de mudança, com uma linha por mod.</summary>
    public static void Print(SwitchPlan plan, string paks)
    {
        var moves = plan.Moves.GroupBy(m => (m.Mod, From: Path.GetDirectoryName(m.Source)!, To: Path.GetDirectoryName(m.Target)!, On: !GameLayout.IsDisabledName(m.Target), WasOn: !GameLayout.IsDisabledName(m.Source))).ToList();
        var kinds = moves.ToLookup(m => (m.Key.WasOn, m.Key.On) switch { (true, false) => SwitchChange.Leaves, (false, true) => SwitchChange.Enters, _ => SwitchChange.Moves });
        foreach (var kind in (SwitchChange[])[SwitchChange.Enters, SwitchChange.Moves, SwitchChange.Leaves])
        {
            foreach (var group in kinds[kind])
            {
                var (from, to) = (Path.GetRelativePath(paks, group.Key.From), Path.GetRelativePath(paks, group.Key.To));
                AnsiConsole.MarkupLineInterpolated($"  {Verb(kind),-6} [bold]{group.Key.Mod}[/]: {(from == to ? Tr($"{from}, with another name") : $"{from} → {to}")}");
            }
        }
        foreach (var (mod, folder, archive) in plan.Copies.Select(c => (c.Mod, Path.GetDirectoryName(c.File)!, c.Archive)).Distinct())
        {
            var (place, file) = (Path.GetRelativePath(paks, folder), Path.GetFileName(archive));
            AnsiConsole.MarkupLineInterpolated($"  {Verb(plan.IsUndo ? SwitchChange.Leaves : SwitchChange.Enters),-6} [bold]{mod}[/]: {(plan.IsUndo ? Tr($"deleted from {place}, and still in {file}") : $"{file} → {place}")}");
        }
        if (plan.EmptyFolders.Count == 0) return;
        var which = Plural(plan.EmptyFolders.Count, "the folder that's left empty", "the {0} folders that are left empty");
        AnsiConsole.MarkupLineInterpolated($"  {Tr("remove##in a plan"),-6} {which}: {string.Join(", ", plan.EmptyFolders.Select(f => Path.GetRelativePath(paks, f)))}");
    }

    private static string Verb(SwitchChange change) => change switch
    {
        SwitchChange.Leaves => Tr("off##in a plan"),
        SwitchChange.Enters => Tr("on##in a plan"),
        _ => Tr("move##a mod, in a plan"),
    };
}

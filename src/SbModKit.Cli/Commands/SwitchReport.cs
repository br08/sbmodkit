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
        foreach (var kind in moves.GroupBy(m => (m.Key.WasOn, m.Key.On) switch { (true, false) => "sai", (false, true) => "entra", _ => "muda" }).OrderBy(k => k.Key, StringComparer.Ordinal))
        {
            foreach (var group in kind)
            {
                var (from, to) = (Path.GetRelativePath(paks, group.Key.From), Path.GetRelativePath(paks, group.Key.To));
                AnsiConsole.MarkupLineInterpolated($"  {kind.Key,-6} [bold]{group.Key.Mod}[/]: {(from == to ? $"{from}, com outro nome" : $"{from} → {to}")}");
            }
        }
        foreach (var (mod, folder, archive) in plan.Copies.Select(c => (c.Mod, Path.GetDirectoryName(c.File)!, c.Archive)).Distinct())
        {
            var place = Path.GetRelativePath(paks, folder);
            AnsiConsole.MarkupLineInterpolated($"  {(plan.IsUndo ? "sai" : "entra"),-6} [bold]{mod}[/]: {(plan.IsUndo ? $"apagado de {place}, e continua em {Path.GetFileName(archive)}" : $"{Path.GetFileName(archive)} → {place}")}");
        }
        if (plan.EmptyFolders.Count > 0) AnsiConsole.MarkupLineInterpolated($"  {"tira",-6} {(plan.EmptyFolders.Count == 1 ? "a pasta que fica vazia" : $"as {plan.EmptyFolders.Count} pastas que ficam vazias")}: {string.Join(", ", plan.EmptyFolders.Select(f => Path.GetRelativePath(paks, f)))}");
    }
}

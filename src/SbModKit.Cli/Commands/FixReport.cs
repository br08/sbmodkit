using System.CommandLine;
using SbModKit.Core.Domain;
using SbModKit.Diff;
using SbModKit.Merge;
using Spectre.Console;

namespace SbModKit.Cli.Commands;

/// <summary>As células malformadas que um pacote traz consertadas, no terminal.</summary>
internal static class FixReport
{
    public static Option<bool> CreateOption() => new("--keep-broken-json")
    {
        Description = Tr("Copies the cells in which the author closed the list too soon as they are in the mod, instead of repairing them. The game discards these whole cells."),
    };

    /// <param name="cells">Cada célula, com o ID do mod; sem ele quando só há um mod.</param>
    public static void Print(IEnumerable<(string? Mod, FixedCell Cell)> cells)
    {
        var all = cells.ToList();
        if (all.Count == 0) return;
        Say.Line("Repaired cells (the author closed the list too soon, and the game discards the whole cell):");
        foreach (var (mod, cell) in all)
        {
            AnsiConsole.MarkupLineInterpolated($"  [green]*[/] {(mod is null ? "" : $"{ModReference.NameOf(mod)}: ")}{ChangeText.Address(cell.Path)}");
            AnsiConsole.MarkupLineInterpolated($"      {cell.Text}");
        }
        Say.Line("  [grey]To copy them as they are in the mod: --keep-broken-json[/]");
    }
}

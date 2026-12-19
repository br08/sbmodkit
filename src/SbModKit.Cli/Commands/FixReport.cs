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
        Description = "Copia como estão no mod as células em que o autor fechou a lista antes da hora, em vez de consertá-las. O jogo descarta essas células inteiras.",
    };

    /// <param name="cells">Cada célula, com o ID do mod; sem ele quando só há um mod.</param>
    public static void Print(IEnumerable<(string? Mod, FixedCell Cell)> cells)
    {
        var all = cells.ToList();
        if (all.Count == 0) return;
        AnsiConsole.MarkupLine("Células consertadas (o autor fechou a lista antes da hora, e o jogo descarta uma célula assim inteira):");
        foreach (var (mod, cell) in all)
        {
            AnsiConsole.MarkupLineInterpolated($"  [green]*[/] {(mod is null ? "" : $"{ModReference.NameOf(mod)}: ")}{ChangeText.Address(cell.Path)}");
            AnsiConsole.MarkupLineInterpolated($"      {cell.Text}");
        }
        AnsiConsole.MarkupLine("  [grey]Para copiá-las como estão no mod: --keep-broken-json[/]");
    }
}

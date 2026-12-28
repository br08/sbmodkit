using System.CommandLine;
using System.Diagnostics;
using Spectre.Console;

namespace SbModKit.Cli.Commands;

/// <summary><c>sbmod vanilla build</c>: guarda o estado do jogo atual no cache (F2).</summary>
internal static class VanillaCommand
{
    public static Command Create()
    {
        var vanilla = new Command("vanilla", Tr("Local cache of the game's original tables."));
        var build = new Command("build", Tr("Extracts the tables of the installed game and indexes all the assets. Only reads the game folder."));
        build.SetWorkspaceAction(async (workspace, _, cancellation) =>
        {
            var clock = Stopwatch.StartNew();
            var snapshot = await workspace.BuildVanillaAsync(cancellation);
            Say.Line($"Build [bold]{snapshot.Build.ShortId}[/], compiled on {snapshot.Build.CompiledAt:yyyy-MM-dd}: {snapshot.Packages} assets indexed and {snapshot.Tables} tables ready ({clock.Elapsed.TotalSeconds:0.0} s).");
            AnsiConsole.MarkupLineInterpolated($"[grey]{snapshot.Directory}[/]");
            return CliContext.Ok;
        });
        vanilla.Subcommands.Add(build);
        return vanilla;
    }
}

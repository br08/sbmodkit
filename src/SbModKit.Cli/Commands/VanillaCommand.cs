using System.CommandLine;
using System.Diagnostics;
using Spectre.Console;

namespace SbModKit.Cli.Commands;

/// <summary><c>sbmod vanilla build</c>: guarda o estado do jogo atual no cache (F2).</summary>
internal static class VanillaCommand
{
    public static Command Create()
    {
        var vanilla = new Command("vanilla", "Cache local das tabelas originais do jogo.");
        var build = new Command("build", "Extrai as tabelas do jogo instalado e indexa todos os assets. Só lê a pasta do jogo.");
        build.SetWorkspaceAction(async (workspace, _, cancellation) =>
        {
            var clock = Stopwatch.StartNew();
            var snapshot = await AnsiConsole.Status().StartAsync("Extraindo as tabelas do jogo…", _ => workspace.BuildVanillaAsync(cancellation));
            AnsiConsole.MarkupLineInterpolated($"Build [bold]{snapshot.Build.ShortId}[/], compilado em {snapshot.Build.CompiledAt:yyyy-MM-dd}: {snapshot.Packages} assets indexados e {snapshot.Tables} tabelas prontas ({clock.Elapsed.TotalSeconds:0.0} s).");
            AnsiConsole.MarkupLineInterpolated($"[grey]{snapshot.Directory}[/]");
            return CliContext.Ok;
        });
        vanilla.Subcommands.Add(build);
        return vanilla;
    }
}

using System.CommandLine;
using SbModKit.Toolchain.Probes;
using Spectre.Console;

namespace SbModKit.Cli.Commands;

/// <summary>Testes que só o jogo responde. Geram paks; não instalam nada.</summary>
internal static class LabCommand
{
    public static Command Create()
    {
        var lab = new Command("lab", Tr("Builds paks for the tests that have to be checked in the game."));
        var priority = new Command("priority", Tr("Four paks that show, on the loading screen, which mod wins when they overlap."));
        priority.SetWorkspaceAction(async (workspace, _, cancellation) =>
        {
            var directory = Path.Combine(workspace.OutputDirectory, "testes-no-jogo", "prioridade");
            await AnsiConsole.Status().StartAsync(Tr("Building and checking the paks…"), _ => workspace.BuildPriorityProbeAsync(directory, cancellation));

            var table = new Table().Border(TableBorder.Rounded).AddColumns(Tr("If the tip is about…"), Tr("Who won"), Tr("Priority rule"));
            foreach (var candidate in PriorityProbe.Candidates)
            {
                table.AddRow(
                    new Markup($"[bold]{candidate.Keyword}[/]\n[grey]{Markup.Escape(candidate.Portuguese)}\n{Markup.Escape(candidate.English)}[/]"),
                    new Text($"{candidate.Folder}/{candidate.PackageName}"),
                    new Text(candidate.Rule));
            }
            AnsiConsole.Write(table);
            Say.Line($"Paks built in [bold]{directory}[/]. Nothing was installed.");
            Say.Line("To test, follow [bold]docs/TESTES_NO_JOGO.md[/].");
            return CliContext.Ok;
        });
        lab.Subcommands.Add(priority);

        var order = new Command("order", Tr("Pairs of paks and a UE4SS script that show which mod wins in the cases that the priority test didn't cover."));
        order.SetWorkspaceAction(async (workspace, _, cancellation) =>
        {
            var directory = Path.Combine(workspace.OutputDirectory, "testes-no-jogo", "ordem");
            var files = await AnsiConsole.Status().StartAsync(Tr("Building and checking the paks…"), _ => workspace.BuildOrderProbeAsync(directory, cancellation));

            Say.Line($"{OrderProbe.Cases.Count} cases, {files.Count} files. Nothing was installed. To test, copy to the game folder the SB folder that's in:");
            CliContext.WriteUnwrapped("  " + directory);
            var result = $"ue4ss/Mods/{OrderProbe.ScriptMod}/{OrderProbe.ResultFile}";
            Say.Line($"The result comes out in {result}. Follow [bold]docs/TESTES_NO_JOGO.md[/].");
            return CliContext.Ok;
        });
        lab.Subcommands.Add(order);

        var copies = new Command("copies", Tr("A pak with two copies of the tips table, one in the .ucas and another in the .pak, which shows which of them the game reads."));
        copies.SetWorkspaceAction(async (workspace, _, cancellation) =>
        {
            var directory = Path.Combine(workspace.OutputDirectory, "testes-no-jogo", "copias");
            await AnsiConsole.Status().StartAsync(Tr("Building and checking the pak…"), _ => workspace.BuildCopyProbeAsync(directory, cancellation));

            var table = new Table().Border(TableBorder.Rounded).AddColumns(Tr("If the tip is about…"), Tr("It means"));
            foreach (var candidate in (CopyCandidate[])[CopyProbe.Container, CopyProbe.Legacy])
            {
                table.AddRow(
                    new Markup($"[bold]{candidate.Keyword}[/]\n[grey]{Markup.Escape(candidate.Portuguese)}\n{Markup.Escape(candidate.English)}[/]"),
                    new Text(candidate.Meaning));
            }
            table.AddRow(new Markup(Tr("[bold]Various tips[/]\n[grey]the usual ones[/]")), new Text(Tr("the game didn't load the pak")));
            AnsiConsole.Write(table);
            Say.Line($"Pak built in [bold]{directory}[/]. Nothing was installed.");
            Say.Line("To test, follow [bold]docs/TESTES_NO_JOGO.md[/].");
            return CliContext.Ok;
        });
        lab.Subcommands.Add(copies);

        var dependency = new Command("dependency", Tr("A mod that shows, on the Mods screen, the box This also undoes. It isn't meant to be installed."));
        dependency.SetWorkspaceAction(async (workspace, _, cancellation) =>
        {
            var directory = Path.Combine(workspace.OutputDirectory, "testes-no-jogo", "dependencia");
            await AnsiConsole.Status().StartAsync(Tr("Building and checking the mod…"), _ => workspace.BuildDependencyProbeAsync(directory, cancellation));

            Say.Line("Mod built and checked. Nothing was installed, and this mod isn't meant to be installed:");
            CliContext.WriteUnwrapped("  " + Path.Combine(directory, DependencyProbe.Folder, DependencyProbe.PackageName + ".utoc"));
            var group = DependencyProbe.ChangedRow;
            Say.Line($"Open it on the Mods screen with [bold]Open file…[/] and turn off the group [bold]{group}[/]: the box [bold]This also undoes[/] appears.");
            Say.Line("To test, follow [bold]docs/TESTES_NO_JOGO.md[/].");
            return CliContext.Ok;
        });
        lab.Subcommands.Add(dependency);
        return lab;
    }
}

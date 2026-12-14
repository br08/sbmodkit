using System.CommandLine;
using SbModKit.Toolchain.Probes;
using Spectre.Console;

namespace SbModKit.Cli.Commands;

/// <summary>Testes que só o jogo responde. Geram paks; não instalam nada.</summary>
internal static class LabCommand
{
    public static Command Create()
    {
        var lab = new Command("lab", "Gera paks para os testes que precisam ser conferidos no jogo.");
        var priority = new Command("prioridade", "Quatro paks que mostram, na tela de carregamento, qual mod vence quando há sobreposição.");
        priority.SetWorkspaceAction(async (workspace, _, cancellation) =>
        {
            var directory = Path.Combine(workspace.OutputDirectory, "testes-no-jogo", "prioridade");
            await AnsiConsole.Status().StartAsync("Gerando e conferindo os paks…", _ => workspace.BuildPriorityProbeAsync(directory, cancellation));

            var table = new Table().Border(TableBorder.Rounded).AddColumns("Se a dica falar de…", "Quem venceu", "Regra de prioridade");
            foreach (var candidate in PriorityProbe.Candidates)
            {
                table.AddRow(
                    new Markup($"[bold]{candidate.Keyword}[/]\n[grey]{Markup.Escape(candidate.Portuguese)}\n{Markup.Escape(candidate.English)}[/]"),
                    new Text($"{candidate.Folder}/{candidate.PackageName}"),
                    new Text(candidate.Rule));
            }
            AnsiConsole.Write(table);
            AnsiConsole.MarkupLineInterpolated($"Paks gerados em [bold]{directory}[/]. Nada foi instalado.");
            AnsiConsole.MarkupLine("Para testar, siga [bold]docs/TESTES-NO-JOGO.md[/].");
            return CliContext.Ok;
        });
        lab.Subcommands.Add(priority);
        return lab;
    }
}

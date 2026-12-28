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
            AnsiConsole.MarkupLine("Para testar, siga [bold]docs/TESTES_NO_JOGO.md[/].");
            return CliContext.Ok;
        });
        lab.Subcommands.Add(priority);

        var order = new Command("ordem", "Pares de paks e um script do UE4SS que mostram qual mod vence nos casos que o teste de prioridade não cobriu.");
        order.SetWorkspaceAction(async (workspace, _, cancellation) =>
        {
            var directory = Path.Combine(workspace.OutputDirectory, "testes-no-jogo", "ordem");
            var files = await AnsiConsole.Status().StartAsync("Gerando e conferindo os paks…", _ => workspace.BuildOrderProbeAsync(directory, cancellation));

            AnsiConsole.MarkupLineInterpolated($"{OrderProbe.Cases.Count} casos, {files.Count} arquivos. Nada foi instalado. Para testar, copie para a pasta do jogo a pasta SB que está em:");
            CliContext.WriteUnwrapped("  " + directory);
            AnsiConsole.MarkupLineInterpolated($"O resultado sai em ue4ss/Mods/{OrderProbe.ScriptMod}/{OrderProbe.ResultFile}. Siga [bold]docs/TESTES_NO_JOGO.md[/].");
            return CliContext.Ok;
        });
        lab.Subcommands.Add(order);

        var copies = new Command("copias", "Um pak com duas cópias da tabela de dicas, uma no .ucas e outra no .pak, que mostra qual delas o jogo lê.");
        copies.SetWorkspaceAction(async (workspace, _, cancellation) =>
        {
            var directory = Path.Combine(workspace.OutputDirectory, "testes-no-jogo", "copias");
            await AnsiConsole.Status().StartAsync("Gerando e conferindo o pak…", _ => workspace.BuildCopyProbeAsync(directory, cancellation));

            var table = new Table().Border(TableBorder.Rounded).AddColumns("Se a dica falar de…", "Quer dizer");
            foreach (var candidate in (CopyCandidate[])[CopyProbe.Container, CopyProbe.Legacy])
            {
                table.AddRow(
                    new Markup($"[bold]{candidate.Keyword}[/]\n[grey]{Markup.Escape(candidate.Portuguese)}\n{Markup.Escape(candidate.English)}[/]"),
                    new Text(candidate.Meaning));
            }
            table.AddRow(new Markup("[bold]Dicas variadas[/]\n[grey]as de sempre[/]"), new Text("o jogo não carregou o pak"));
            AnsiConsole.Write(table);
            AnsiConsole.MarkupLineInterpolated($"Pak gerado em [bold]{directory}[/]. Nada foi instalado.");
            AnsiConsole.MarkupLine("Para testar, siga [bold]docs/TESTES_NO_JOGO.md[/].");
            return CliContext.Ok;
        });
        lab.Subcommands.Add(copies);

        var dependency = new Command("dependencia", "Um mod que mostra, na tela Mods, o quadro Isso também desfaz. Não é para instalar.");
        dependency.SetWorkspaceAction(async (workspace, _, cancellation) =>
        {
            var directory = Path.Combine(workspace.OutputDirectory, "testes-no-jogo", "dependencia");
            await AnsiConsole.Status().StartAsync("Gerando e conferindo o mod…", _ => workspace.BuildDependencyProbeAsync(directory, cancellation));

            AnsiConsole.MarkupLine("Mod gerado e conferido. Nada foi instalado, e este mod não é para instalar:");
            CliContext.WriteUnwrapped("  " + Path.Combine(directory, DependencyProbe.Folder, DependencyProbe.PackageName + ".utoc"));
            AnsiConsole.MarkupLineInterpolated($"Abra-o na tela Mods com [bold]Abrir arquivo…[/] e desligue o grupo [bold]{DependencyProbe.ChangedRow}[/]: aparece o quadro [bold]Isso também desfaz[/].");
            AnsiConsole.MarkupLine("Para testar, siga [bold]docs/TESTES_NO_JOGO.md[/].");
            return CliContext.Ok;
        });
        lab.Subcommands.Add(dependency);
        return lab;
    }
}

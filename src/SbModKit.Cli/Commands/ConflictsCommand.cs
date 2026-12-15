using System.CommandLine;
using SbModKit.Core.Domain;
using SbModKit.Edit;
using SbModKit.Merge;
using Spectre.Console;

namespace SbModKit.Cli.Commands;

/// <summary><c>sbmod conflicts</c>: o que os mods ligados disputam entre si, valor a valor (F5).</summary>
internal static class ConflictsCommand
{
    private const int Limit = 10;

    public static Command Create()
    {
        var mods = new Argument<string[]>("mods") { Description = "Mods a comparar, de ~mods ou de LogicMods. Sem isto, todos os que estão ligados.", Arity = ArgumentArity.ZeroOrMore };
        var all = new Option<bool>("--all") { Description = "Mostra todos os conflitos." };
        var command = new Command("conflicts", "Mostra o que os mods disputam entre si e o que um merge juntaria sozinho.") { mods, all };
        command.SetWorkspaceAction(async (workspace, parse, cancellation) =>
        {
            var chosen = new List<ModPackage>();
            foreach (var name in parse.GetValue(mods) ?? []) chosen.Add(await workspace.FindPakModAsync(name, cancellation));
            var report = await workspace.FindConflictsAsync(chosen.Count > 0 ? chosen : null, cancellation);
            if (report.Assets.Count == 0)
            {
                AnsiConsole.MarkupLineInterpolated($"[green]Nenhum arquivo é trazido por mais de um dos {report.Mods.Count} mods comparados.[/]");
                return CliContext.Ok;
            }
            AnsiConsole.MarkupLineInterpolated($"[bold]{MergeReport.Count(report.Assets.Count, "arquivo é trazido", "arquivos são trazidos")} por mais de um mod.[/] Sem merge, só um deles tem efeito em cada arquivo.");
            MergeReport.PrintSummary(report.Assets, report.Mods);

            var conflicts = report.Assets.SelectMany(a => a.Outcome.Conflicts).Where(c => c.Path.Export is not null).ToList();
            if (conflicts.Count > 0)
            {
                AnsiConsole.WriteLine();
                AnsiConsole.MarkupLine("[bold]Valores em disputa[/]");
                MergeReport.Print(conflicts, parse.GetValue(all) ? int.MaxValue : Limit);
            }
            AnsiConsole.WriteLine();
            var logicMods = report.Mods.Where(m => m.Kind == ModKind.LogicMod).Select(m => m.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (report.Assets.Any(a => a.Mods.Any(logicMods.Contains)))
            {
                AnsiConsole.MarkupLine("Os mods de LogicMods são carregados pelo UE4SS e não entram em pacotes: só são comparados pelo conteúdo.");
            }
            AnsiConsole.MarkupLineInterpolated($"Para juntar mods num pacote só: [bold]sbmod merge <mods…>[/] (o pacote sai como {PackageName.DefaultMerge}).");
            return CliContext.Ok;
        });
        return command;
    }
}

using System.CommandLine;
using SbModKit.Core.Domain;
using SbModKit.Workspace;
using Spectre.Console;

namespace SbModKit.Cli.Commands;

/// <summary><c>sbmod unmerge</c>: desliga um resultado de junção e liga os mods de que ele foi feito.</summary>
internal static class UnmergeCommand
{
    public static Command Create()
    {
        var package = new Argument<string>("pacote") { Description = "Pacote feito pelo merge: o nome, um trecho dele ou o caminho do .pak." };
        var command = new Command("unmerge", "Desfaz a junção de um pacote: ele é desligado, e os mods de que foi feito são ligados de volta. Mostra o plano e pede confirmação.") { package, Confirmation.Option };
        command.SetWorkspaceAction(async (workspace, parse, cancellation) =>
        {
            var mod = await workspace.FindToToggleAsync(parse.GetRequiredValue(package), isOn: false, cancellation);
            if (mod.GeneratedAs == PackageKind.Merge)
            {
                AnsiConsole.MarkupLineInterpolated($"[bold]{mod.Label}[/] junta:");
                foreach (var source in PackageSource.Find(mod, (await workspace.ScanAsync(cancellation: cancellation)).Mods))
                {
                    AnsiConsole.MarkupLineInterpolated($"  {source.Mod?.Label ?? workspace.Names.Of(source.Input.Mod)} [grey]({(source.Mod is null ? "não está mais no jogo" : source.Mod.Enabled ? "ligado" : "desligado")})[/]");
                }
                AnsiConsole.WriteLine();
            }
            var preview = await workspace.Profiles.PlanUnmergeAsync(mod, cancellation);
            var plan = preview.Plan;
            if (plan.Steps.Count == 0)
            {
                AnsiConsole.MarkupLine("Não há nada a mudar: a junção já está desfeita.");
                return CliContext.Ok;
            }
            AnsiConsole.MarkupLineInterpolated($"[bold]{UnmergeText.ToDo(preview.Unmerged!, workspace.Names)}[/]:");
            SwitchReport.Print(plan, workspace.Game.Paks);
            foreach (var note in preview.Notes) AnsiConsole.MarkupLineInterpolated($"[yellow]![/] {note}");
            if (!await Confirmation.IsGivenAsync(parse, plan.Code, UnmergeText.Promise, cancellation)) return CliContext.NeedsDecision;

            workspace.Profiles.Execute(preview, plan.Code);
            AnsiConsole.MarkupLineInterpolated($"[green]Feito.[/] {UnmergeText.Done(preview, workspace.Names)}. Para voltar atrás:");
            CliContext.WriteUnwrapped("  sbmod profile undo");
            return CliContext.Ok;
        });
        return command;
    }
}

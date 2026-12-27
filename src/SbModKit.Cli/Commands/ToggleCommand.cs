using System.CommandLine;
using SbModKit.Core;
using SbModKit.Install;
using SbModKit.Workspace;
using Spectre.Console;

namespace SbModKit.Cli.Commands;

/// <summary><c>sbmod toggle</c>: liga e desliga mods avulsos (F9).</summary>
internal static class ToggleCommand
{
    public static Command Create()
    {
        var on = Mods("--on", "Mod a ligar. Pode repetir.");
        var off = Mods("--off", "Mod a desligar. Pode repetir.");
        var command = new Command("toggle", "Liga e desliga mods de ~mods, um ou vários de uma vez. O que é desligado vai para ~mods_disabled e volta para o lugar dele ao ser ligado. Mostra o plano e pede confirmação.") { on, off, Confirmation.Option };
        command.Validators.Add(result =>
        {
            if ((result.GetValue(on) ?? []).Length + (result.GetValue(off) ?? []).Length == 0) result.AddError("Diga o que mudar: --off <mod> para desligar, --on <mod> para ligar.");
        });
        command.SetWorkspaceAction(async (workspace, parse, cancellation) =>
        {
            var toggles = new List<ModToggle>();
            foreach (var name in parse.GetValue(off) ?? []) toggles.Add(new ModToggle(await workspace.FindToToggleAsync(name, isOn: false, cancellation), false));
            foreach (var name in parse.GetValue(on) ?? []) toggles.Add(new ModToggle(await workspace.FindToToggleAsync(name, isOn: true, cancellation), true));
            if (toggles.GroupBy(t => t.Mod.Files.FirstOrDefault() ?? t.Mod.Id, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Select(t => t.IsOn).Distinct().Count() > 1) is { } both) throw new WorkspaceException($"O {both.First().Mod.Label} está em --on e em --off.");

            var preview = await workspace.Profiles.PlanToggleAsync(toggles, cancellation);
            var plan = preview.Plan;
            if (plan.Steps.Count == 0)
            {
                AnsiConsole.MarkupLine("Não há nada a mudar: os mods já estão como pedido.");
                return CliContext.Ok;
            }
            AnsiConsole.MarkupLineInterpolated($"[bold]{ToggleText.ToDo(plan.Mods, workspace.Names)}[/]:");
            SwitchReport.Print(plan, workspace.Game.Paks);
            foreach (var note in preview.Notes) AnsiConsole.MarkupLineInterpolated($"[yellow]![/] {note}");
            if (!await Confirmation.IsGivenAsync(parse, plan.Code, ToggleText.Promise, cancellation)) return CliContext.NeedsDecision;

            workspace.Profiles.Execute(preview, plan.Code);
            AnsiConsole.MarkupLineInterpolated($"[green]Feito.[/] {ToggleText.Done(plan.Mods, workspace.Names)}. Para desfazer:");
            CliContext.WriteUnwrapped("  sbmod profile undo");
            return CliContext.Ok;
        });
        return command;
    }

    private static Option<string[]> Mods(string name, string description) => new(name) { Description = description + " Vale o nome, um trecho dele ou o caminho do .pak.", HelpName = "mod", AllowMultipleArgumentsPerToken = true };
}

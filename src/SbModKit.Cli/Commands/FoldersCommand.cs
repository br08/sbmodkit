using System.CommandLine;
using SbModKit.Core;
using SbModKit.Install;
using SbModKit.Workspace;
using Spectre.Console;

namespace SbModKit.Cli.Commands;

/// <summary><c>sbmod folders</c>: dá à pasta de cada mod o nome com que ele aparece no programa (F9).</summary>
internal static class FoldersCommand
{
    public static Command Create()
    {
        var command = new Command("folders", "Dá à pasta de cada mod de ~mods e ~mods_disabled o nome com que ele aparece no programa. Mostra o plano e pede confirmação.") { Confirmation.Option };
        command.SetWorkspaceAction(async (workspace, parse, cancellation) =>
        {
            var preview = await workspace.Profiles.PlanFoldersAsync(cancellation);
            if (preview.Plan.Steps.Count == 0)
            {
                AnsiConsole.MarkupLine("Não há nada a mover: a pasta de cada mod já tem o nome dele.");
                return CliContext.Ok;
            }
            AnsiConsole.MarkupLine("[bold]Dar às pastas o nome dos mods[/]:");
            if (!await ConfirmAsync(preview, workspace.Game, parse, cancellation)) return CliContext.NeedsDecision;
            workspace.Profiles.Execute(preview, preview.Plan.Code);
            AnsiConsole.MarkupLine("[green]Feito.[/] A pasta de cada mod agora tem o nome dele. Para desfazer:");
            CliContext.WriteUnwrapped("  sbmod profile undo");
            return CliContext.Ok;
        });
        return command;
    }

    /// <summary>Mostra que pastas mudam de nome e o que isso muda no jogo, e pede a confirmação.</summary>
    public static Task<bool> ConfirmAsync(SwitchPreview preview, GameLayout game, ParseResult parse, CancellationToken cancellation)
    {
        Print(preview.Plan, game);
        foreach (var note in preview.Notes) AnsiConsole.MarkupLineInterpolated($"[yellow]![/] {note}");
        return Confirmation.IsGivenAsync(parse, preview.Plan.Code, FolderText.Promise, cancellation);
    }

    public static void Print(SwitchPlan plan, GameLayout game)
    {
        foreach (var line in FolderText.Lines(plan, game)) AnsiConsole.MarkupLineInterpolated($"  {line}");
    }
}

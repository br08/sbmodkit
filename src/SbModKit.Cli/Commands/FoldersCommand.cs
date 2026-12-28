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
        var command = new Command("folders", Tr("Gives each mod's folder in ~mods and ~mods_disabled the name that the mod is shown with. Shows the plan and asks for confirmation.")) { Confirmation.Option };
        command.SetWorkspaceAction(async (workspace, parse, cancellation) =>
        {
            var preview = await workspace.Profiles.PlanFoldersAsync(cancellation);
            if (preview.Plan.Steps.Count == 0)
            {
                Say.Line("There's nothing to move: each mod's folder already has its name.");
                return CliContext.Ok;
            }
            Say.Line("[bold]Name the folders after the mods[/]:");
            if (!await ConfirmAsync(preview, workspace.Game, parse, cancellation)) return CliContext.NeedsDecision;
            workspace.Profiles.Execute(preview, preview.Plan.Code);
            Say.Line("[green]Done.[/] Each mod's folder now has its name. To undo it:");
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

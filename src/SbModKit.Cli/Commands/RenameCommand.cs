using System.CommandLine;
using SbModKit.Workspace;
using Spectre.Console;

namespace SbModKit.Cli.Commands;

/// <summary><c>sbmod rename</c>: escolhe o nome com que um mod ou pacote aparece no programa, que é também o da pasta dele (F9).</summary>
internal static class RenameCommand
{
    public static Command Create()
    {
        var mod = new Argument<string>("mod") { Description = Tr("File name of an installed mod or of a package you built, its ID, or a part that matches only one of them.") };
        var name = new Argument<string?>(Tr("name")) { Description = Tr("The new name. If it has spaces, put it in quotes."), Arity = ArgumentArity.ZeroOrOne };
        var reset = new Option<bool>("--reset") { Description = Tr("Goes back to the name on the Nexus page or, without one, to the file name.") };
        var command = new Command("rename", Tr("Chooses the name that a mod, or a package you built, is shown with, which is also the name of its folder in ~mods. The files keep the same name. If the folder changes, shows the plan and asks for confirmation.")) { mod, name, reset, Confirmation.Option };
        command.SetWorkspaceAction(async (workspace, parse, cancellation) =>
        {
            var given = GivenNameStore.Clean(parse.GetValue(name));
            if ((given is null) != parse.GetValue(reset)) throw new WorkspaceException(Tr("Say the new name, or use --reset to go back to the previous one."));
            var file = await workspace.FindFileToRenameAsync(parse.GetRequiredValue(mod), cancellation);
            if (await workspace.PlanRenameAsync(file, given, cancellation) is { } preview)
            {
                Say.Line($"Rename {file} to [bold]{preview.NewName}[/]:");
                if (!await FoldersCommand.ConfirmAsync(preview, workspace.Game, parse, cancellation)) return CliContext.NeedsDecision;
                workspace.Profiles.Execute(preview, preview.Plan.Code);
                Say.Line($"[green]Done.[/] {file} is now shown as [bold]{preview.NewName}[/], and its folder has that name. To undo it:");
                CliContext.WriteUnwrapped("  sbmod profile undo");
                return CliContext.Ok;
            }
            var shown = workspace.Rename(file, given);
            if (given is null) Say.Line($"{file} is shown as [bold]{shown}[/] again.");
            else Say.Line($"{file} is now shown as [bold]{shown}[/]. Its files keep the same name.");
            return CliContext.Ok;
        });
        return command;
    }
}

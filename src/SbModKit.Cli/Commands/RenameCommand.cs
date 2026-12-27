using System.CommandLine;
using SbModKit.Workspace;
using Spectre.Console;

namespace SbModKit.Cli.Commands;

/// <summary><c>sbmod rename</c>: escolhe o nome com que um mod ou pacote aparece no programa (F9).</summary>
internal static class RenameCommand
{
    public static Command Create()
    {
        var mod = new Argument<string>("mod") { Description = "Nome do arquivo de um mod instalado ou de um pacote gerado, o ID ou um trecho sem ambiguidade." };
        var name = new Argument<string?>("nome") { Description = "O nome novo. Com espaços, entre aspas.", Arity = ArgumentArity.ZeroOrOne };
        var reset = new Option<bool>("--reset") { Description = "Volta ao nome da página do Nexus ou, sem ela, ao do arquivo." };
        var command = new Command("rename", "Escolhe o nome com que um mod, ou um pacote gerado, aparece no programa. Os arquivos não mudam: é o nome deles que decide qual mod vale no jogo.") { mod, name, reset };
        command.SetWorkspaceAction(async (workspace, parse, cancellation) =>
        {
            var given = GivenNameStore.Clean(parse.GetValue(name));
            if ((given is null) != parse.GetValue(reset)) throw new WorkspaceException("Diga o nome novo, ou use --reset para voltar ao nome de antes.");
            var file = await workspace.FindFileToRenameAsync(parse.GetRequiredValue(mod), cancellation);
            var shown = workspace.Rename(file, given);
            if (given is null) AnsiConsole.MarkupLineInterpolated($"{file} voltou a aparecer como [bold]{shown}[/].");
            else AnsiConsole.MarkupLineInterpolated($"{file} agora aparece como [bold]{shown}[/]. Os arquivos dele continuam com o mesmo nome.");
            return CliContext.Ok;
        });
        return command;
    }
}

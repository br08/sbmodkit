using System.CommandLine;
using SbModKit.Cli;
using SbModKit.Cli.Commands;
using Spectre.Console;

// Sem terminal, o Spectre assume 80 colunas e quebra caminhos no meio; num arquivo ou num pipe isso só atrapalha.
if (Console.IsOutputRedirected) AnsiConsole.Profile.Width = 240;

var root = new RootCommand("SBModKit: inspeciona, edita e mescla mods do Stellar Blade.");
CliContext.AddGlobalOptions(root);
root.Subcommands.Add(ScanCommand.Create());
root.Subcommands.Add(DownloadsCommand.Create());
root.Subcommands.Add(RenameCommand.Create());
root.Subcommands.Add(FoldersCommand.Create());
root.Subcommands.Add(VanillaCommand.Create());
root.Subcommands.Add(DiffCommand.Create());
root.Subcommands.Add(ConflictsCommand.Create());
root.Subcommands.Add(EditCommand.Create());
root.Subcommands.Add(MergeCommand.Create());
root.Subcommands.Add(RebaseCommand.Create());
root.Subcommands.Add(InstallCommand.CreateInstall());
root.Subcommands.Add(InstallCommand.CreateRollback());
root.Subcommands.Add(ToggleCommand.Create());
root.Subcommands.Add(UnmergeCommand.Create());
root.Subcommands.Add(ProfileCommand.Create());
root.Subcommands.Add(LabCommand.Create());

return await root.Parse(args).InvokeAsync();

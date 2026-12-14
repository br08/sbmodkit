using System.CommandLine;
using SbModKit.Cli;
using SbModKit.Cli.Commands;

var root = new RootCommand("SBModKit: inspeciona, edita e mescla mods do Stellar Blade.");
CliContext.AddGlobalOptions(root);
root.Subcommands.Add(LabCommand.Create());

return await root.Parse(args).InvokeAsync();

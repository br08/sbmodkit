using SbModKit.Cli;
using SbModKit.Workspace;
using Spectre.Console;

// Sem terminal, o Spectre assume 80 colunas e quebra caminhos no meio; num arquivo ou num pipe isso só atrapalha.
if (Console.IsOutputRedirected) AnsiConsole.Profile.Width = 240;

var language = LanguageSetting.Load();
Sbmod.Speak(language.Chosen);
return await Sbmod.Create(language).Parse(args).InvokeAsync();

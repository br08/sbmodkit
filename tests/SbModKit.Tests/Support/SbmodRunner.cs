using System.CommandLine;
using System.Globalization;
using SbModKit.Cli;
using SbModKit.Workspace;
using Spectre.Console;

namespace SbModKit.Tests.Support;

/// <summary>Executa o <c>sbmod</c> neste processo e devolve o que ele escreveria no terminal.</summary>
internal static class SbmodRunner
{
    /// <param name="language">O que há de idiomas e qual está escolhido, como o <c>Program.cs</c> lê ao começar.</param>
    public static async Task<(int Code, string Output)> RunAsync(LanguageSetting language, params string[] args)
    {
        var (console, culture) = (AnsiConsole.Console, CultureInfo.CurrentUICulture);
        using var output = new StringWriter { NewLine = "\n" };
        AnsiConsole.Console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Ansi = AnsiSupport.No, ColorSystem = ColorSystemSupport.NoColors, Interactive = InteractionSupport.No, Out = new AnsiConsoleOutput(output),
            // Sem isto, o Spectre liga as cores quando vê que está no GitHub Actions, mesmo com o que foi pedido acima.
            Enrichment = new ProfileEnrichment { UseDefaultEnrichers = false },
        });
        AnsiConsole.Profile.Width = 240;
        try
        {
            Sbmod.Speak(language.Chosen);
            var code = await Sbmod.Create(language).Parse(args).InvokeAsync(new InvocationConfiguration { Output = output, Error = output }, TestContext.Current.CancellationToken);
            return (code, output.ToString());
        }
        finally
        {
            AnsiConsole.Console = console;
            CultureInfo.CurrentUICulture = culture;
        }
    }
}

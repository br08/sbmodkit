using System.CommandLine;
using Spectre.Console;

namespace SbModKit.Cli;

/// <summary>A regra 1 da §4.2: sem um "sim" explícito, nada muda na pasta do jogo.</summary>
internal static class Confirmation
{
    private const string Yes = "sim";

    public static readonly Option<string?> Option = new("--confirm")
    {
        Description = "Código que confirma o plano sem perguntar. O comando o mostra quando não há terminal para digitar.", HelpName = "código",
    };

    /// <param name="code">O código do plano que acabou de ser mostrado.</param>
    /// <param name="promise">O que acontece com os arquivos que saem, dito antes da pergunta.</param>
    public static bool IsGiven(ParseResult parse, string code, string promise)
    {
        if (parse.GetValue(Option) is { } given)
        {
            if (given == code) return true;
            AnsiConsole.MarkupLineInterpolated($"[yellow]O código {given} não é o deste plano.[/] Nada foi feito. Confira o plano acima e, se estiver certo, rode de novo com --confirm {code}");
            return false;
        }
        if (!AnsiConsole.Profile.Capabilities.Interactive || Console.IsInputRedirected)
        {
            AnsiConsole.MarkupLineInterpolated($"Nada foi feito. Para confirmar este plano, rode de novo com [bold]--confirm {code}[/]");
            return false;
        }
        AnsiConsole.MarkupLineInterpolated($"Feche o jogo antes de continuar. {promise}");
        if (AnsiConsole.Prompt(new TextPrompt<string>($"Digite [bold]{Yes}[/] para confirmar:").AllowEmpty()).Trim().Equals(Yes, StringComparison.OrdinalIgnoreCase)) return true;
        AnsiConsole.MarkupLine("Nada foi feito.");
        return false;
    }
}

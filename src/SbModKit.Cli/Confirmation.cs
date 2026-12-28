using System.CommandLine;
using SbModKit.Core;
using SbModKit.Toolchain;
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

    /// <summary>
    /// Pede a confirmação e, com ela dada, olha se o jogo está aberto: é logo antes de os arquivos mudarem que isso importa.
    /// </summary>
    /// <param name="code">O código do plano que acabou de ser mostrado.</param>
    /// <param name="promise">O que acontece com os arquivos que saem, dito antes da pergunta.</param>
    /// <returns>Verdadeiro se o usuário confirmou e o jogo está fechado.</returns>
    public static Task<bool> IsGivenAsync(ParseResult parse, string code, string promise, CancellationToken cancellation) => IsGivenAsync(
        parse.GetValue(Option),
        code,
        promise,
        CanAsk ? Ask : null,
        () => GameProcess.IsRunningAsync(GameLayout.ExecutableName, cancellation));

    /// <summary>Há um terminal em que o usuário possa responder.</summary>
    public static bool CanAsk => AnsiConsole.Profile.Capabilities.Interactive && !Console.IsInputRedirected;

    /// <summary>O código do plano já veio na linha de comando: quem chamou não espera perguntas.</summary>
    public static bool IsCodeGiven(ParseResult parse) => parse.GetValue(Option) is not null;

    /// <summary>Uma pergunta que não muda nada no jogo; só "sim" vale como sim.</summary>
    public static bool Accepts(string question) => AnsiConsole.Prompt(new TextPrompt<string>(Markup.Escape(question)).AllowEmpty()).Trim().Equals(Yes, StringComparison.OrdinalIgnoreCase);

    /// <param name="given">O código que veio na linha de comando; nulo se não veio.</param>
    /// <param name="ask">Pergunta ao usuário e devolve o que ele digitou; nulo se não há terminal.</param>
    internal static async Task<bool> IsGivenAsync(string? given, string code, string promise, Func<string>? ask, Func<Task<bool>> isGameRunning)
    {
        if (given is not null)
        {
            if (given != code)
            {
                AnsiConsole.MarkupLineInterpolated($"[yellow]O código {given} não é o deste plano.[/] Nada foi feito. Confira o plano acima e, se estiver certo, rode de novo com --confirm {code}");
                return false;
            }
            if (!await isGameRunning()) return true;
            AnsiConsole.MarkupLineInterpolated($"[yellow]O Stellar Blade está aberto, e nada foi mudado.[/] Feche o jogo e rode de novo com --confirm {code}");
            return false;
        }
        if (ask is null)
        {
            AnsiConsole.MarkupLineInterpolated($"Nada foi feito. Para confirmar este plano, rode de novo com [bold]--confirm {code}[/]");
            return false;
        }
        AnsiConsole.MarkupLineInterpolated($"{promise}");
        while (ask().Trim().Equals(Yes, StringComparison.OrdinalIgnoreCase))
        {
            if (!await isGameRunning()) return true;
            AnsiConsole.MarkupLine("[yellow]O Stellar Blade está aberto, e nada foi mudado.[/] Feche o jogo e confirme de novo, ou só tecle Enter para desistir.");
        }
        AnsiConsole.MarkupLine("Nada foi feito.");
        return false;
    }

    private static string Ask() => AnsiConsole.Prompt(new TextPrompt<string>($"Digite [bold]{Yes}[/] para confirmar:").AllowEmpty());
}

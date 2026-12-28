using System.CommandLine;
using SbModKit.Core;
using SbModKit.Toolchain;
using Spectre.Console;

namespace SbModKit.Cli;

/// <summary>A regra 1 da §4.2: sem um "sim" explícito, no idioma em uso, nada muda na pasta do jogo.</summary>
internal static class Confirmation
{
    private static readonly Option<string?> Code = new("--confirm");

    /// <summary>A palavra que confirma. A pergunta a mostra a partir daqui, para nunca pedir uma e esperar outra.</summary>
    public static string Yes => Tr("yes");

    /// <summary>A opção que confirma um plano, com a descrição no idioma em uso.</summary>
    public static Option<string?> Option
    {
        get
        {
            (Code.Description, Code.HelpName) = (Tr("Code that confirms the plan without asking. It appears when there's no terminal to type in."), Tr("code"));
            return Code;
        }
    }

    /// <summary>
    /// Pede a confirmação e, com ela dada, olha se o jogo está aberto: é logo antes de os arquivos mudarem que isso importa.
    /// </summary>
    /// <param name="code">O código do plano que acabou de ser mostrado.</param>
    /// <param name="promise">O que acontece com os arquivos que saem, dito antes da pergunta.</param>
    /// <returns>Verdadeiro se o usuário confirmou e o jogo está fechado.</returns>
    public static Task<bool> IsGivenAsync(ParseResult parse, string code, string promise, CancellationToken cancellation) => IsGivenAsync(
        parse.GetValue(Code),
        code,
        promise,
        CanAsk ? Ask : null,
        () => GameProcess.IsRunningAsync(GameLayout.ExecutableName, cancellation));

    /// <summary>Há um terminal em que o usuário possa responder.</summary>
    public static bool CanAsk => AnsiConsole.Profile.Capabilities.Interactive && !Console.IsInputRedirected;

    /// <summary>O código do plano já veio na linha de comando: quem chamou não espera perguntas.</summary>
    public static bool IsCodeGiven(ParseResult parse) => parse.GetValue(Code) is not null;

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
                Say.Line($"[yellow]The code {given} isn't the one of this plan.[/] Nothing was done. Check the plan above and, if it's right, run it again with --confirm {code}");
                return false;
            }
            if (!await isGameRunning()) return true;
            Say.Line($"[yellow]Stellar Blade is running, and nothing was changed.[/] Close the game and run it again with --confirm {code}");
            return false;
        }
        if (ask is null)
        {
            Say.Line($"Nothing was done. To confirm this plan, run it again with [bold]--confirm {code}[/]");
            return false;
        }
        AnsiConsole.MarkupLineInterpolated($"{promise}");
        while (ask().Trim().Equals(Yes, StringComparison.OrdinalIgnoreCase))
        {
            if (!await isGameRunning()) return true;
            Say.Line("[yellow]Stellar Blade is running, and nothing was changed.[/] Close the game and confirm again, or just press Enter to give up.");
        }
        Say.Line("Nothing was done.");
        return false;
    }

    private static string Ask() => AnsiConsole.Prompt(new TextPrompt<string>(Tr($"Type [bold]{Markup.Escape(Yes)}[/] to confirm:")).AllowEmpty());
}

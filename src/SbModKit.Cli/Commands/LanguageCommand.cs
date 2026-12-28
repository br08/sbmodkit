using System.CommandLine;
using SbModKit.Workspace;
using Spectre.Console;

namespace SbModKit.Cli.Commands;

/// <summary><c>sbmod language</c>: mostra os idiomas que há e troca o do <c>sbmod</c> e da janela (F10).</summary>
internal static class LanguageCommand
{
    public static Command Create(LanguageSetting setting)
    {
        var code = new Argument<string?>(Tr("code")) { Description = Tr("Code of the language, like pt-BR. Without it, lists the languages."), Arity = ArgumentArity.ZeroOrOne };
        var command = new Command("language", Tr("Lists the languages, or changes the one that sbmod and the window use.")) { code };
        command.SetSafeAction((parse, _) =>
        {
            if (parse.GetValue(code) is { } wanted) Choose(setting, wanted);
            else Show(setting);
            return Task.FromResult(CliContext.Ok);
        });
        return command;
    }

    private static void Choose(LanguageSetting setting, string code)
    {
        var language = setting.Find(code) ?? throw new WorkspaceException(Tr($"There's no language with the code \"{code}\". Use one of these: {string.Join(", ", setting.All.Select(l => $"{l.Code} ({l.Name})"))}."));
        var warning = setting.Save(language);
        Sbmod.Speak(language);
        Say.Line($"[green]Done.[/] The language is now {language.Name}. In the window, it changes the next time you open it.");
        if (warning is not null) Say.Line($"[yellow]Warning:[/] {warning}");
    }

    private static void Show(LanguageSetting setting)
    {
        var width = setting.All.Max(l => l.Code.Length);
        foreach (var language in setting.All) AnsiConsole.MarkupLineInterpolated($"{(language == Language.Current ? "*" : " ")} [bold]{language.Code.PadRight(width)}[/]  {language.Name}");
        foreach (var problem in setting.Problems) AnsiConsole.MarkupLineInterpolated($"[red]![/] {problem}");
        AnsiConsole.WriteLine();
        Say.Line("To change it, for the window too:");
        CliContext.WriteUnwrapped($"  sbmod language {setting.All.First(l => l != Language.Current || setting.All.Count == 1).Code}");
    }
}

using System.Diagnostics.CodeAnalysis;
using Spectre.Console;

namespace SbModKit.Cli;

/// <summary>
/// Escreve uma linha no terminal, no idioma em uso. O texto pode ter as cores do Spectre, como <c>[bold]</c>; o que vem nos
/// valores sai como está, ainda que pareça uma delas.
/// </summary>
internal static class Say
{
    /// <inheritdoc cref="Texts.Tr(string)"/>
    public static void Line([ConstantExpected] string text) => AnsiConsole.MarkupLine(Tr(text));

    /// <inheritdoc cref="Texts.Tr(TextHandler)"/>
    public static void Line(TextHandler text) => AnsiConsole.MarkupLine(text.ToString(Language.Current, Markup.Escape));

    /// <inheritdoc cref="Texts.Plural"/>
    public static void Plural(int count, [ConstantExpected] string one, [ConstantExpected] string other, params object?[] values) =>
        AnsiConsole.MarkupLine(Texts.Plural(count, one, other, [.. values.Select(v => Markup.Escape(v?.ToString() ?? ""))]));
}

using System.Diagnostics.CodeAnalysis;

namespace SbModKit.Core.Localization;

/// <summary>
/// Os textos que o usuário lê, no idioma em uso (<see cref="Language.Current"/>). No código eles são escritos em inglês, dentro de <see cref="Tr(string)"/> ou
/// <see cref="Plural"/>, e o texto em inglês é a chave com que cada arquivo de <c>translations/</c> traz a tradução.
/// </summary>
public static class Texts
{
    /// <inheritdoc cref="Language.Translate(string)"/>
    public static string Tr([ConstantExpected] string text) => Language.Current.Translate(text);

    /// <inheritdoc cref="Language.Translate(string)"/>
    public static string Tr(TextHandler text) => text.ToString(Language.Current);

    /// <summary>
    /// Um texto que muda com a quantidade: <c>Plural(n, "{0} mod in {1}", "{0} mods in {1}", folder)</c>. A chave da tradução é
    /// o do plural.
    /// </summary>
    /// <param name="count">A quantidade, que é o <c>{0}</c> dos dois textos.</param>
    /// <param name="values">O <c>{1}</c>, o <c>{2}</c>…</param>
    public static string Plural(int count, [ConstantExpected] string one, [ConstantExpected] string other, params object?[] values) =>
        TextValue.Fill(Language.Current, Language.Current.Translate(count, one, other), [new TextValue(count), .. values.Select(v => new TextValue(v))]);

    /// <summary>"A, B and C".</summary>
    public static string ListOf(IEnumerable<string> items) => Join([.. items], (first, last) => Tr($"{first} and {last}"));

    /// <summary>"A, B or C".</summary>
    public static string AnyOf(IEnumerable<string> items) => Join([.. items], (first, last) => Tr($"{first} or {last}"));

    private static string Join(IReadOnlyList<string> items, Func<string, string, string> pair) =>
        items.Count < 2 ? string.Concat(items) : pair(string.Join(", ", items.SkipLast(1)), items[^1]);
}

using System.Runtime.CompilerServices;
using System.Text;

namespace SbModKit.Core.Localization;

/// <summary>
/// Um texto com valores no meio, escrito como <c>$"Already a profile named {name}."</c>. Guarda o texto e os valores separados,
/// para a tradução poder mudar a ordem deles: o texto acima é procurado como <c>Already a profile named {0}.</c>.
/// </summary>
[InterpolatedStringHandler]
public readonly struct TextHandler(int literalLength, int formattedCount)
{
    private readonly StringBuilder _text = new(literalLength + formattedCount * 3);
    private readonly List<TextValue> _values = new(formattedCount);

    public void AppendLiteral(string value) => _text.Append(value.Replace("{", "{{", StringComparison.Ordinal).Replace("}", "}}", StringComparison.Ordinal));

    public void AppendFormatted<T>(T value, int alignment = 0, string? format = null)
    {
        _text.Append('{').Append(_values.Count).Append('}');
        _values.Add(new TextValue(value, alignment, format));
    }

    internal string Text => _text.ToString();

    internal IReadOnlyList<TextValue> Values => _values;

    /// <param name="escape">Muda cada valor antes de ele entrar no texto; nulo para deixá-los como são.</param>
    public string ToString(Language language, Func<string, string>? escape = null) => TextValue.Fill(language, language.Translate(Text), _values, escape);

    public override string ToString() => ToString(Language.Current);
}

/// <summary>Um valor no meio de um texto, com o alinhamento e o formato que vieram junto: <c>{date:d}</c>.</summary>
internal readonly record struct TextValue(object? Value, int Alignment = 0, string? Format = null)
{
    /// <summary>Põe os valores no lugar de <c>{0}</c>, <c>{1}</c>…</summary>
    internal static string Fill(Language language, string text, IReadOnlyList<TextValue> values, Func<string, string>? escape = null) =>
        string.Format(language.Culture, text, [.. values.Select(v => v.In(language, escape))]);

    private string In(Language language, Func<string, string>? escape)
    {
        var text = Value switch
        {
            Message message => message.In(language),
            IFormattable formattable => formattable.ToString(Format, language.Culture),
            _ => Value?.ToString() ?? "",
        };
        if (escape is not null) text = escape(text);
        return Alignment < 0 ? text.PadRight(-Alignment) : text.PadLeft(Alignment);
    }
}

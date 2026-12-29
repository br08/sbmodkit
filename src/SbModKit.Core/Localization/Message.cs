using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SbModKit.Core.Localization;

/// <summary>
/// Um texto sem idioma: o original em inglês e os valores. Só vira frase quando alguém o lê, no idioma em uso. É assim que um
/// texto vai para o cache, que passa de um dia para o outro e serve aos dois idiomas.
/// </summary>
[JsonConverter(typeof(MessageConverter))]
public sealed class Message : IEquatable<Message>
{
    private readonly string _text;
    private readonly IReadOnlyList<TextValue> _values;

    private Message(string text, IReadOnlyList<TextValue> values)
    {
        _text = text;
        _values = values;
    }

    public static Message Of([ConstantExpected] string text) => new(text, []);

    public static Message Of(TextHandler text) => new(text.Text, text.Values);

    /// <summary>Um texto que vem de fora, como o erro de uma ferramenta, e que não tem tradução.</summary>
    public static Message Raw(string text) => new("{0}", [new TextValue(text)]);

    [return: NotNullIfNotNull(nameof(message))]
    public static implicit operator string?(Message? message) => message?.ToString();

    public static bool operator ==(Message? left, Message? right) => left is null ? right is null : left.Equals(right);

    public static bool operator !=(Message? left, Message? right) => !(left == right);

    public override string ToString() => In(Language.Current);

    /// <summary>A frase no idioma pedido.</summary>
    public string In(Language language) => _values.Count == 0 ? language.Translate(_text) : TextValue.Fill(language, language.Translate(_text), _values);

    public bool Equals(Message? other) => other is not null && _text == other._text && In(Language.English) == other.In(Language.English);

    public override bool Equals(object? obj) => Equals(obj as Message);

    public override int GetHashCode() => _text.GetHashCode(StringComparison.Ordinal);

    /// <summary>Um texto sozinho, ou uma lista com o texto e os valores.</summary>
    private sealed class MessageConverter : JsonConverter<Message>
    {
        public override Message Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String) return new Message(reader.GetString()!, []);
            if (reader.TokenType != JsonTokenType.StartArray || !reader.Read()) throw new JsonException();
            var text = reader.GetString() ?? throw new JsonException();
            var values = new List<TextValue>();
            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                values.Add(new TextValue(reader.TokenType switch
                {
                    JsonTokenType.StartArray => Read(ref reader, typeToConvert, options),
                    JsonTokenType.Number => reader.GetInt64(),
                    _ => reader.GetString(),
                }));
            }
            return new Message(text, values);
        }

        public override void Write(Utf8JsonWriter writer, Message value, JsonSerializerOptions options)
        {
            if (value._values.Count == 0)
            {
                writer.WriteStringValue(value._text);
                return;
            }
            writer.WriteStartArray();
            writer.WriteStringValue(value._text);
            foreach (var item in value._values)
            {
                switch (item.Value)
                {
                    case Message message:
                        // Mesmo sem valores, uma mensagem dentro de outra vai como lista: um texto solto não seria traduzido.
                        if (message._values.Count == 0) writer.WriteStartArray();
                        Write(writer, message, options);
                        if (message._values.Count == 0) writer.WriteEndArray();
                        break;
                    case int or long:
                        writer.WriteNumberValue(Convert.ToInt64(item.Value, CultureInfo.InvariantCulture));
                        break;
                    default:
                        writer.WriteStringValue(string.Format(CultureInfo.InvariantCulture, "{0}", item.Value));
                        break;
                }
            }
            writer.WriteEndArray();
        }
    }
}

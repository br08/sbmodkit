using System.Text.Json;
using System.Text.Json.Serialization;
using SbModKit.Core.Domain;

namespace SbModKit.Core.Json;

/// <summary>Grava em JSON, como um texto só, um tipo que já tem forma de texto.</summary>
public abstract class TextJsonConverter<T>(Func<string, T> parse) : JsonConverter<T>
    where T : class
{
    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String) throw new JsonException($"Era esperado um texto para {typeof(T).Name}.");
        try
        {
            return parse(reader.GetString()!);
        }
        catch (FormatException e)
        {
            throw new JsonException(e.Message, e);
        }
    }

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToString());
}

public sealed class EntryPathJsonConverter() : TextJsonConverter<EntryPath>(EntryPath.Parse);

using System.Text.Json;
using System.Text.Json.Serialization;
using SbModKit.Core.Json;

namespace SbModKit.Core.Values;

/// <summary>Grava a árvore de valores no cache sem perder os tipos.</summary>
internal sealed class ValueNodeJsonConverter : JsonConverter<ValueNode>
{
    public override ValueNode Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        return Read(document.RootElement);
    }

    private static ValueNode Read(JsonElement element)
    {
        var parts = element;
        return parts[0].GetString() switch
        {
            "default" => DefaultNode.Instance,
            "struct" or "object" => new StructNode(
                parts[1].GetString()!,
                [.. parts[2].EnumerateArray().Chunk(2).Select(p => new Member(p[0].GetString()!, Read(p[1])))],
                isJson: parts[0].GetString() == "object"),
            "list" or "array" => new ListNode(
                parts[1].GetString()!,
                [.. parts[2].EnumerateArray().Select(Read)],
                isJson: parts[0].GetString() == "array"),
            "map" => new MapNode([.. parts[1].EnumerateArray().Chunk(2).Select(p => new MapEntry(Read(p[0]), Read(p[1])))]),
            "cell" => JsonText.ToCell(parts[1].GetString()),
            { } type => new ScalarNode(Enum.Parse<ScalarType>(type), parts[1].GetString()),
            null => throw new JsonException(Tr("Value node without a type.")),
        };
    }

    public override void Write(Utf8JsonWriter writer, ValueNode value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        switch (value)
        {
            case DefaultNode:
                writer.WriteStringValue("default");
                break;
            case ScalarNode scalar:
                writer.WriteStringValue(scalar.Type.ToString());
                writer.WriteStringValue(scalar.Text);
                break;
            case StructNode node:
                writer.WriteStringValue(node.IsJson ? "object" : "struct");
                writer.WriteStringValue(node.TypeName);
                writer.WriteStartArray();
                foreach (var (name, member) in node.Members)
                {
                    writer.WriteStringValue(name);
                    Write(writer, member, options);
                }
                writer.WriteEndArray();
                break;
            case ListNode node:
                writer.WriteStringValue(node.IsJson ? "array" : "list");
                writer.WriteStringValue(node.ItemType);
                writer.WriteStartArray();
                foreach (var item in node.Items) Write(writer, item, options);
                writer.WriteEndArray();
                break;
            case MapNode node:
                writer.WriteStringValue("map");
                writer.WriteStartArray();
                foreach (var (key, item) in node.Entries)
                {
                    Write(writer, key, options);
                    Write(writer, item, options);
                }
                writer.WriteEndArray();
                break;
            case JsonCellNode cell:
                writer.WriteStringValue("cell");
                writer.WriteStringValue(cell.Raw);
                break;
            default:
                throw new JsonException(Tr($"Can't write a {value.GetType().Name}."));
        }
        writer.WriteEndArray();
    }
}

using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;

namespace SbModKit.Core.Values;

/// <summary>
/// Nó imutável da árvore de valores de um asset. O diff e o merge trabalham sobre esta árvore;
/// quem lê e grava o asset de verdade é o UAssetAPI (projetos Toolchain e Edit).
/// </summary>
[JsonConverter(typeof(ValueNodeJsonConverter))]
public abstract class ValueNode
{
    /// <summary>
    /// De onde o nó foi lido: a propriedade do UAssetAPI ou o nó do JSON embutido. Serve para copiar
    /// o valor original sem reconstruí-lo. É nulo em nós vindos do cache ou criados à mão.
    /// </summary>
    public object? Source { get; init; }

    /// <summary>
    /// Igualdade semântica: ignora diferenças que o jogo não enxerga (string nula ou vazia,
    /// <c>1</c> e <c>1.0</c> em JSON, maiúsculas em FName, espaços do JSON embutido).
    /// </summary>
    public abstract bool SameValue(ValueNode? other);

    protected abstract void AppendDisplay(StringBuilder sb, int budget);

    /// <summary>Texto curto para mostrar ao usuário.</summary>
    public string ToDisplay(int maxLength = 120)
    {
        var sb = new StringBuilder();
        AppendDisplay(sb, maxLength);
        if (sb.Length <= maxLength) return sb.ToString();
        return sb.ToString(0, Math.Max(1, maxLength - 1)) + "…";
    }

    public override string ToString() => ToDisplay();

    protected static void AppendChild(ValueNode child, StringBuilder sb, int budget)
    {
        if (sb.Length <= budget) child.AppendDisplay(sb, budget);
    }
}

/// <summary>Propriedade ausente no asset: vale o padrão da classe, que não está gravado em lugar nenhum.</summary>
public sealed class DefaultNode : ValueNode
{
    public static readonly DefaultNode Instance = new();

    private DefaultNode() { }

    public override bool SameValue(ValueNode? other) => other is DefaultNode;

    protected override void AppendDisplay(StringBuilder sb, int budget) => sb.Append(Tr("(class default)"));
}

public enum ScalarType
{
    Str,
    Name,
    Enum,
    Bool,
    Int,
    Float,
    Text,
    /// <summary>Referência a um objeto (import ou export), pelo caminho completo.</summary>
    Object,
    SoftPath,
    /// <summary>Struct nativa tratada como valor único (Vector, Rotator, LinearColor…).</summary>
    Native,
    JsonString,
    JsonNumber,
    JsonBool,
    JsonNull,
    /// <summary>Conteúdo binário; o texto é tamanho + hash.</summary>
    Bytes,
    /// <summary>Tipo sem tratamento próprio; o texto é a forma serializada pelo UAssetAPI.</summary>
    Other,
}

public sealed class ScalarNode(ScalarType type, string? text) : ValueNode
{
    public ScalarType Type { get; } = type;

    public string Text { get; } = text ?? "";

    public bool IsEmptyString => Type is ScalarType.Str && Text.Length == 0;

    public override bool SameValue(ValueNode? other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (other is JsonCellNode cell) return cell.SameValue(this);
        if (other is not ScalarNode scalar || scalar.Type != Type) return false;
        return Type switch
        {
            // FName não diferencia maiúsculas no motor.
            ScalarType.Name or ScalarType.Enum or ScalarType.Object or ScalarType.SoftPath =>
                string.Equals(Text, scalar.Text, StringComparison.OrdinalIgnoreCase),
            ScalarType.JsonNumber => SameNumber(Text, scalar.Text),
            _ => string.Equals(Text, scalar.Text, StringComparison.Ordinal),
        };
    }

    protected override void AppendDisplay(StringBuilder sb, int budget)
    {
        switch (Type)
        {
            case ScalarType.Str or ScalarType.JsonString or ScalarType.Text:
                sb.Append('"').Append(Text.Replace("\r", "").Replace("\n", "⏎")).Append('"');
                break;
            case ScalarType.Name when Text.Length == 0:
                sb.Append("None");
                break;
            // Um nome feito só de espaços existe em alguns mods; sem aspas, pareceria vazio.
            case ScalarType.Name when char.IsWhiteSpace(Text[0]) || char.IsWhiteSpace(Text[^1]):
                sb.Append('"').Append(Text).Append('"');
                break;
            default:
                sb.Append(Text);
                break;
        }
    }

    internal static bool SameNumber(string a, string b)
    {
        if (string.Equals(a, b, StringComparison.Ordinal)) return true;
        return double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
            && double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out var y)
            && x.Equals(y);
    }
}

public readonly record struct Member(string Name, ValueNode Value);

/// <summary>Struct da Unreal, linha de tabela ou objeto JSON.</summary>
public sealed class StructNode : ValueNode
{
    private readonly Dictionary<string, ValueNode> _byName;

    public StructNode(string typeName, IEnumerable<Member> members, bool isJson = false)
    {
        TypeName = typeName;
        IsJson = isJson;
        Members = members as IReadOnlyList<Member> ?? [.. members];
        // Nomes de propriedade e de campo JSON não diferenciam maiúsculas no motor.
        _byName = new Dictionary<string, ValueNode>(Members.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var member in Members) _byName.TryAdd(member.Name, member.Value);
    }

    public string TypeName { get; }

    public bool IsJson { get; }

    public IReadOnlyList<Member> Members { get; }

    public ValueNode? this[string name] => _byName.GetValueOrDefault(name);

    public override bool SameValue(ValueNode? other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (other is not StructNode node || node.IsJson != IsJson || node._byName.Count != _byName.Count) return false;
        if (!IsJson && !string.Equals(node.TypeName, TypeName, StringComparison.OrdinalIgnoreCase)) return false;
        foreach (var (name, value) in _byName)
        {
            if (!node._byName.TryGetValue(name, out var theirs) || !value.SameValue(theirs)) return false;
        }
        return true;
    }

    protected override void AppendDisplay(StringBuilder sb, int budget)
    {
        sb.Append('{');
        var first = true;
        foreach (var (name, value) in Members)
        {
            if (sb.Length > budget) break;
            if (!IsJson && IsUninteresting(value)) continue;
            if (!first) sb.Append(", ");
            first = false;
            sb.Append(name).Append(": ");
            AppendChild(value, sb, budget);
        }
        sb.Append('}');
    }

    /// <summary>Valores zerados ou vazios, que só poluem a exibição de uma linha inteira.</summary>
    public static bool IsUninteresting(ValueNode value) => value switch
    {
        DefaultNode => true,
        ScalarNode { Type: ScalarType.Name } s => s.Text is "" or "None",
        ScalarNode { Type: ScalarType.Bool } s => s.Text == "False",
        ScalarNode { Type: ScalarType.Enum } s => s.Text.Length == 0 || s.Text.EndsWith("None", StringComparison.OrdinalIgnoreCase),
        ScalarNode { Type: ScalarType.Int or ScalarType.Float } s => s.Text is "0" or "-0",
        ScalarNode { Type: ScalarType.Native } s => s.Text.All(c => !char.IsDigit(c) || c == '0'),
        ScalarNode s => s.Text.Length == 0,
        ListNode l => l.Items.Count == 0,
        MapNode m => m.Entries.Count == 0,
        _ => false,
    };
}

/// <summary>Array ou Set da Unreal, ou array JSON.</summary>
public sealed class ListNode(string itemType, IReadOnlyList<ValueNode> items, bool isJson = false) : ValueNode
{
    public string ItemType { get; } = itemType;

    public IReadOnlyList<ValueNode> Items { get; } = items;

    public bool IsJson { get; } = isJson;

    public override bool SameValue(ValueNode? other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (other is not ListNode node || node.Items.Count != Items.Count || node.IsJson != IsJson) return false;
        for (var i = 0; i < Items.Count; i++)
        {
            if (!Items[i].SameValue(node.Items[i])) return false;
        }
        return true;
    }

    protected override void AppendDisplay(StringBuilder sb, int budget)
    {
        sb.Append('[');
        for (var i = 0; i < Items.Count && sb.Length <= budget; i++)
        {
            if (i > 0) sb.Append(", ");
            AppendChild(Items[i], sb, budget);
        }
        sb.Append(']');
    }
}

public readonly record struct MapEntry(ValueNode Key, ValueNode Value);

public sealed class MapNode(IReadOnlyList<MapEntry> entries) : ValueNode
{
    public IReadOnlyList<MapEntry> Entries { get; } = entries;

    public override bool SameValue(ValueNode? other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (other is not MapNode node || node.Entries.Count != Entries.Count) return false;
        for (var i = 0; i < Entries.Count; i++)
        {
            if (!Entries[i].Key.SameValue(node.Entries[i].Key) || !Entries[i].Value.SameValue(node.Entries[i].Value)) return false;
        }
        return true;
    }

    protected override void AppendDisplay(StringBuilder sb, int budget)
    {
        sb.Append('{');
        for (var i = 0; i < Entries.Count && sb.Length <= budget; i++)
        {
            if (i > 0) sb.Append(", ");
            AppendChild(Entries[i].Key, sb, budget);
            sb.Append(" → ");
            AppendChild(Entries[i].Value, sb, budget);
        }
        sb.Append('}');
    }
}

/// <summary>Célula de texto cujo conteúdo é JSON. Guarda o texto original e a árvore já interpretada.</summary>
public sealed class JsonCellNode(string raw, ValueNode root) : ValueNode
{
    public string Raw { get; } = raw;

    /// <summary><see cref="StructNode"/> ou <see cref="ListNode"/>, ambos com <c>IsJson</c>.</summary>
    public ValueNode Root { get; } = root;

    public bool IsEmptyArray => Root is ListNode { Items.Count: 0 };

    public override bool SameValue(ValueNode? other) => other switch
    {
        JsonCellNode json => Root.SameValue(json.Root),
        ScalarNode { IsEmptyString: true } => IsEmptyArray,
        _ => false,
    };

    protected override void AppendDisplay(StringBuilder sb, int budget) => AppendChild(Root, sb, budget);
}

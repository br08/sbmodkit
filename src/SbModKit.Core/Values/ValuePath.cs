using System.Globalization;
using System.Text;

namespace SbModKit.Core.Values;

public enum SegmentKind
{
    /// <summary>Campo de struct, coluna de tabela ou campo de objeto JSON: <c>.Nome</c>.</summary>
    Field,
    /// <summary>Elemento de array achado pela chave natural: <c>[Alias=X]</c>, ou <c>[Alias=X#2]</c> na segunda repetição.</summary>
    Element,
    /// <summary>Elemento de um array que é um conjunto de valores simples: <c>[=X]</c>.</summary>
    Item,
    /// <summary>Entrada de um mapa: <c>{X}</c>.</summary>
    Entry,
    /// <summary>A ordem dos elementos de um array com chave: <c>[*]</c>.</summary>
    Order,
}

/// <summary>Um passo dentro da árvore de valores. Nomes não diferenciam maiúsculas, como no motor.</summary>
public sealed class PathSegment : IEquatable<PathSegment>
{
    private const string Special = @"\.[]{}#=";

    private readonly string _text;

    private PathSegment(SegmentKind kind, string name, string key, int occurrence)
    {
        Kind = kind;
        Name = name;
        Key = key;
        Occurrence = occurrence;
        _text = kind switch
        {
            SegmentKind.Field => Escape(name),
            SegmentKind.Element => $"[{Escape(name)}={Escape(key)}{(occurrence > 1 ? "#" + occurrence.ToString(CultureInfo.InvariantCulture) : "")}]",
            SegmentKind.Item => $"[={Escape(key)}]",
            SegmentKind.Entry => $"{{{Escape(key)}}}",
            _ => "[*]",
        };
    }

    public static PathSegment Order { get; } = new(SegmentKind.Order, "", "", 0);

    public SegmentKind Kind { get; }

    /// <summary>Nome do campo; em <see cref="SegmentKind.Element"/>, o do campo usado como chave.</summary>
    public string Name { get; }

    public string Key { get; }

    /// <summary>Qual das repetições da mesma chave, a partir de 1.</summary>
    public int Occurrence { get; }

    public static PathSegment Field(string name) => new(SegmentKind.Field, name, "", 0);

    public static PathSegment Element(string keyField, string key, int occurrence = 1) => new(SegmentKind.Element, keyField, key, occurrence);

    public static PathSegment Item(string value) => new(SegmentKind.Item, "", value, 0);

    public static PathSegment Entry(string key) => new(SegmentKind.Entry, "", key, 0);

    public bool Equals(PathSegment? other) =>
        other is not null && Kind == other.Kind && string.Equals(_text, other._text, StringComparison.OrdinalIgnoreCase);

    public override bool Equals(object? obj) => Equals(obj as PathSegment);

    public override int GetHashCode() => HashCode.Combine(Kind, _text.GetHashCode(StringComparison.OrdinalIgnoreCase));

    public override string ToString() => _text;

    private static string Escape(string text)
    {
        if (text.AsSpan().IndexOfAny(Special) < 0) return text;
        var sb = new StringBuilder(text.Length + 4);
        foreach (var c in text)
        {
            if (Special.Contains(c, StringComparison.Ordinal)) sb.Append('\\');
            sb.Append(c);
        }
        return sb.ToString();
    }
}

/// <summary>
/// Caminho de uma entrada de valor a partir da linha ou do objeto, por exemplo
/// <c>ResultTargetCommonEffect[Alias=SkillDamage_Melee].CalculationValue</c>.
/// </summary>
public sealed class ValuePath : IEquatable<ValuePath>
{
    private readonly PathSegment[] _segments;
    private readonly string _text;

    private ValuePath(PathSegment[] segments)
    {
        _segments = segments;
        var sb = new StringBuilder();
        foreach (var segment in segments)
        {
            if (segment.Kind == SegmentKind.Field && sb.Length > 0) sb.Append('.');
            sb.Append(segment);
        }
        _text = sb.ToString();
    }

    public static ValuePath Empty { get; } = new([]);

    public IReadOnlyList<PathSegment> Segments => _segments;

    public bool IsEmpty => _segments.Length == 0;

    /// <summary>Só os nomes de campo, sem as chaves de array. É assim que as regras se referem a uma coluna.</summary>
    public string FieldNames => string.Join('.', _segments.Where(s => s.Kind == SegmentKind.Field).Select(s => s.Name));

    public static ValuePath Of(params ReadOnlySpan<PathSegment> segments) => segments.Length == 0 ? Empty : new(segments.ToArray());

    public ValuePath Append(PathSegment segment) => new([.. _segments, segment]);

    /// <summary>Verdadeiro se <paramref name="other"/> está dentro deste caminho. Um caminho não está dentro de si mesmo.</summary>
    public bool Contains(ValuePath other) =>
        other._segments.Length > _segments.Length && _segments.AsSpan().SequenceEqual(other._segments.AsSpan(0, _segments.Length));

    public bool Equals(ValuePath? other) => other is not null && string.Equals(_text, other._text, StringComparison.OrdinalIgnoreCase);

    public override bool Equals(object? obj) => Equals(obj as ValuePath);

    public override int GetHashCode() => _text.GetHashCode(StringComparison.OrdinalIgnoreCase);

    public override string ToString() => _text;

    public static ValuePath Parse(string text)
    {
        var segments = new List<PathSegment>();
        var pos = 0;
        while (pos < text.Length)
        {
            switch (text[pos])
            {
                case '[':
                    pos++;
                    if (text.AsSpan(pos).StartsWith("*]"))
                    {
                        segments.Add(PathSegment.Order);
                        pos += 2;
                        break;
                    }
                    var name = Read("=");
                    var key = Read("#]");
                    var occurrence = 1;
                    if (text[pos - 1] == '#' && (!int.TryParse(Read("]"), NumberStyles.None, CultureInfo.InvariantCulture, out occurrence) || occurrence < 2))
                    {
                        throw new FormatException(Tr($"Invalid repetition in the path \"{text}\"."));
                    }
                    segments.Add(name.Length == 0 ? PathSegment.Item(key) : PathSegment.Element(name, key, occurrence));
                    break;
                case '{':
                    pos++;
                    segments.Add(PathSegment.Entry(Read("}")));
                    break;
                default:
                    if (text[pos] == '.')
                    {
                        if (segments.Count == 0) throw new FormatException(Tr($"The path \"{text}\" starts with a dot."));
                        pos++;
                    }
                    else if (segments.Count > 0)
                    {
                        throw new FormatException(Tr($"A dot is missing at position {pos} of the path \"{text}\"."));
                    }
                    segments.Add(PathSegment.Field(ReadField()));
                    break;
            }
        }
        return segments.Count == 0 ? Empty : new ValuePath([.. segments]);

        string Read(string terminators)
        {
            var sb = new StringBuilder();
            while (pos < text.Length)
            {
                var c = text[pos++];
                if (terminators.Contains(c, StringComparison.Ordinal)) return sb.ToString();
                if (c == '\\' && pos < text.Length) c = text[pos++];
                sb.Append(c);
            }
            throw new FormatException(Tr($"The path \"{text}\" ends too soon."));
        }

        string ReadField()
        {
            var sb = new StringBuilder();
            while (pos < text.Length && text[pos] is not ('.' or '[' or '{'))
            {
                var c = text[pos++];
                if (c == '\\' && pos < text.Length) c = text[pos++];
                sb.Append(c);
            }
            if (sb.Length == 0) throw new FormatException(Tr($"There's a field without a name in the path \"{text}\"."));
            return sb.ToString();
        }
    }
}

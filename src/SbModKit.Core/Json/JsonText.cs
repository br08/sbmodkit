using System.Globalization;
using System.Text;
using SbModKit.Core.Values;

namespace SbModKit.Core.Json;

/// <summary>
/// JSON embutido em célula de tabela, editável sem perder a formatação: o que não foi tocado sai
/// byte a byte igual ao original (§5.1, "regras de serialização").
/// <para>
/// A leitura segue o que o leitor da Unreal aceita, não o RFC: <c>TRUE</c>, <c>False</c> e afins são
/// válidos (o próprio vanilla usa). Texto sobrando depois da raiz ou chave repetida torna a célula
/// inválida, e então ela é tratada como texto opaco.
/// </para>
/// </summary>
public sealed class JsonText
{
    private JsonText(string leading, JsonValue root, string trailing)
    {
        Leading = leading;
        Root = root;
        Trailing = trailing;
    }

    public string Leading { get; }

    public JsonValue Root { get; private set; }

    public string Trailing { get; }

    /// <summary>Só vale a pena tentar interpretar como JSON um texto que começa com <c>[</c> ou <c>{</c>.</summary>
    public static bool LooksLikeJson(string? text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        foreach (var c in text)
        {
            if (char.IsWhiteSpace(c)) continue;
            return c is '[' or '{';
        }
        return false;
    }

    public static JsonText? TryParse(string? text) => TryParse(text, out _);

    public static JsonText? TryParse(string? text, out Message? error)
    {
        error = null;
        if (!LooksLikeJson(text)) return null;
        try
        {
            var parser = new Parser(text!);
            return parser.ParseDocument();
        }
        catch (JsonTextException e)
        {
            error = e.Reason;
            return null;
        }
    }

    /// <summary>
    /// Conserta uma lista que fecha antes da hora: <c>[a],[b]</c> e <c>[a], b]</c> viram <c>[a, b]</c>. O jogo descarta
    /// uma célula assim inteira (docs/TESTES_NO_JOGO.md, teste 6). Só vale para listas de objetos, as únicas que as
    /// tabelas usam; as de outra coisa podiam ser uma lista de listas sem os colchetes de fora.
    /// </summary>
    /// <returns>As partes numa lista só, no estilo da primeira; nulo se o texto não tem exatamente esse defeito.</returns>
    public static JsonText? JoinLists(string? text)
    {
        if (!LooksLikeJson(text)) return null;
        try
        {
            return new Parser(text!).ParseSplitList();
        }
        catch (JsonTextException)
        {
            return null;
        }
    }

    public static JsonText EmptyArray() => new("", new JsonArray(), "");

    /// <summary>Célula de texto: JSON válido vira <see cref="JsonCellNode"/>; o resto continua texto.</summary>
    public static ValueNode ToCell(string? text, object? source = null) =>
        TryParse(text) is { } json ? new JsonCellNode(text!, json.Root.ToValueNode()) { Source = source } : new ScalarNode(ScalarType.Str, text) { Source = source };

    public string Render()
    {
        var sb = new StringBuilder();
        sb.Append(Leading);
        Root.Render(sb);
        sb.Append(Trailing);
        return sb.ToString();
    }

    public override string ToString() => Render();

    private sealed class Parser(string text)
    {
        private int _pos;

        public JsonText ParseDocument()
        {
            var leading = Trivia();
            var root = ParseValue();
            var trailing = Trivia();
            if (_pos != text.Length) throw Error(Message.Of("there is text left after the end of the JSON"));
            return new JsonText(leading, root, trailing);
        }

        /// <summary>
        /// Uma lista e, separadas por vírgulas, mais partes dela: outras listas, ou elementos soltos até o colchete que
        /// devia ser o único. Nulo se não é isso.
        /// </summary>
        public JsonText? ParseSplitList()
        {
            var leading = Trivia();
            if (Peek() != '[') return null;
            var list = ParseArray();
            var items = list.Items.Select(i => i.Value).ToList();
            var trailing = Trivia();
            if (_pos == text.Length) return null;
            while (_pos < text.Length)
            {
                if (text[_pos++] != ',') return null;
                var before = Trivia();
                items.AddRange((Peek() == '[' ? ParseArray() : ParseItems(before)).Items.Select(i => i.Value));
                trailing = Trivia();
            }
            if (!items.TrueForAll(i => i is JsonObject)) return null;
            list.SetItems(items);
            return new JsonText(leading, list, trailing);
        }

        private JsonTextException Error(Message reason) => new(Message.Of($"{reason} (position {_pos})"));

        private string Trivia()
        {
            var start = _pos;
            while (_pos < text.Length && char.IsWhiteSpace(text[_pos])) _pos++;
            return text[start.._pos];
        }

        private char Peek() => _pos < text.Length ? text[_pos] : throw Error(Message.Of("the JSON ends too soon"));

        private JsonValue ParseValue()
        {
            var c = Peek();
            return c switch
            {
                '{' => ParseObject(),
                '[' => ParseArray(),
                '"' => ParseString(),
                '-' or (>= '0' and <= '9') => ParseNumber(),
                _ when char.IsAsciiLetter(c) => ParseLiteral(),
                _ => throw Error(Message.Of($"unexpected character '{c}'")),
            };
        }

        private JsonObject ParseObject()
        {
            _pos++;
            var result = new JsonObject();
            var before = Trivia();
            if (Peek() == '}')
            {
                _pos++;
                result.EmptyTrivia = before;
                return result;
            }
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (true)
            {
                if (Peek() != '"') throw Error(Message.Of("expected a field name in quotes"));
                var key = ParseString();
                if (!seen.Add(key.Value)) throw Error(Message.Of($"the field \"{key.Value}\" appears twice in the same object"));
                var beforeColon = Trivia();
                if (Peek() != ':') throw Error(Message.Of("expected ':'"));
                _pos++;
                var afterColon = Trivia();
                var value = ParseValue();
                var after = Trivia();
                result.Members.Add(new JsonMember(before, key, beforeColon, afterColon, value, after));
                var c = Peek();
                _pos++;
                if (c == '}') return result;
                if (c != ',') throw Error(Message.Of("expected ',' or '}'"));
                before = Trivia();
            }
        }

        private JsonArray ParseArray()
        {
            _pos++;
            var before = Trivia();
            if (Peek() != ']') return ParseItems(before);
            _pos++;
            return new JsonArray { EmptyTrivia = before };
        }

        /// <summary>Os elementos de uma lista, até o colchete que a fecha. O que a abre já foi lido.</summary>
        private JsonArray ParseItems(string before)
        {
            var result = new JsonArray();
            while (true)
            {
                var value = ParseValue();
                var after = Trivia();
                result.Items.Add(new JsonItem(before, value, after));
                var c = Peek();
                _pos++;
                if (c == ']') return result;
                if (c != ',') throw Error(Message.Of("expected ',' or ']'"));
                before = Trivia();
            }
        }

        private JsonScalar ParseString()
        {
            var start = _pos++;
            var sb = new StringBuilder();
            while (true)
            {
                var c = Peek();
                _pos++;
                if (c == '"') return new JsonScalar(JsonScalarKind.String, text[start.._pos], sb.ToString());
                if (c != '\\')
                {
                    sb.Append(c);
                    continue;
                }
                var escape = Peek();
                _pos++;
                switch (escape)
                {
                    case '"' or '\\' or '/': sb.Append(escape); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (_pos + 4 > text.Length
                            || !ushort.TryParse(text.AsSpan(_pos, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var code))
                        {
                            throw Error(Message.Of("invalid escape \\u"));
                        }
                        sb.Append((char)code);
                        _pos += 4;
                        break;
                    default: throw Error(Message.Of($"invalid escape '\\{escape}'"));
                }
            }
        }

        private JsonScalar ParseNumber()
        {
            var start = _pos;
            if (Peek() == '-') _pos++;
            if (Digits() == 0) throw Error(Message.Of("invalid number"));
            if (_pos < text.Length && text[_pos] == '.')
            {
                _pos++;
                if (Digits() == 0) throw Error(Message.Of("invalid number"));
            }
            if (_pos < text.Length && text[_pos] is 'e' or 'E')
            {
                _pos++;
                if (_pos < text.Length && text[_pos] is '+' or '-') _pos++;
                if (Digits() == 0) throw Error(Message.Of("invalid number"));
            }
            var raw = text[start.._pos];
            return new JsonScalar(JsonScalarKind.Number, raw, raw);
        }

        private int Digits()
        {
            var start = _pos;
            while (_pos < text.Length && char.IsAsciiDigit(text[_pos])) _pos++;
            return _pos - start;
        }

        private JsonScalar ParseLiteral()
        {
            var start = _pos;
            while (_pos < text.Length && char.IsAsciiLetterOrDigit(text[_pos])) _pos++;
            var raw = text[start.._pos];
            if (raw.Equals("true", StringComparison.OrdinalIgnoreCase)) return new JsonScalar(JsonScalarKind.Bool, raw, "true");
            if (raw.Equals("false", StringComparison.OrdinalIgnoreCase)) return new JsonScalar(JsonScalarKind.Bool, raw, "false");
            if (raw.Equals("null", StringComparison.OrdinalIgnoreCase)) return new JsonScalar(JsonScalarKind.Null, raw, "null");
            _pos = start;
            throw Error(Message.Of($"unknown literal \"{raw}\""));
        }
    }
}

public sealed class JsonTextException(Message reason) : Exception(reason)
{
    /// <summary>O que há de errado, num texto que pode ir para o cache.</summary>
    public Message Reason { get; } = reason;
}

/// <summary>Nó mutável da árvore sintática; guarda espaços e literais exatamente como estavam.</summary>
public abstract class JsonValue
{
    internal abstract void Render(StringBuilder sb);

    public abstract JsonValue Clone();

    public abstract ValueNode ToValueNode();

    public string ToText()
    {
        var sb = new StringBuilder();
        Render(sb);
        return sb.ToString();
    }
}

public enum JsonScalarKind { String, Number, Bool, Null }

public sealed class JsonScalar(JsonScalarKind kind, string raw, string value) : JsonValue
{
    public JsonScalarKind Kind { get; } = kind;

    /// <summary>O literal como está no texto, com aspas e escapes.</summary>
    public string Raw { get; } = raw;

    /// <summary>O valor decodificado.</summary>
    public string Value { get; } = value;

    internal override void Render(StringBuilder sb) => sb.Append(Raw);

    public override JsonValue Clone() => this;

    public override ValueNode ToValueNode() => new ScalarNode(Kind switch
    {
        JsonScalarKind.String => ScalarType.JsonString,
        JsonScalarKind.Number => ScalarType.JsonNumber,
        JsonScalarKind.Bool => ScalarType.JsonBool,
        _ => ScalarType.JsonNull,
    }, Value) { Source = this };

    public static JsonScalar FromString(string value)
    {
        var sb = new StringBuilder("\"");
        foreach (var c in value)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                case < ' ': sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture)); break;
                default: sb.Append(c); break;
            }
        }
        return new JsonScalar(JsonScalarKind.String, sb.Append('"').ToString(), value);
    }

    public static JsonScalar FromNumber(string literal) => new(JsonScalarKind.Number, literal, literal);

    public static JsonScalar FromBool(bool value) =>
        new(JsonScalarKind.Bool, value ? "true" : "false", value ? "true" : "false");
}

public sealed class JsonMember(string before, JsonScalar key, string beforeColon, string afterColon, JsonValue value, string after)
{
    public string Before { get; internal set; } = before;
    public JsonScalar Key { get; } = key;
    public string BeforeColon { get; } = beforeColon;
    public string AfterColon { get; } = afterColon;
    public JsonValue Value { get; set; } = value;
    public string After { get; internal set; } = after;

    internal JsonMember Clone() => new(Before, Key, BeforeColon, AfterColon, Value.Clone(), After);
}

public sealed class JsonItem(string before, JsonValue value, string after)
{
    public string Before { get; internal set; } = before;
    public JsonValue Value { get; set; } = value;
    public string After { get; internal set; } = after;
}

public sealed class JsonObject : JsonValue
{
    /// <summary>Separador dominante no vanilla: <c>", "</c> entre campos e <c>":"</c> sem espaço.</summary>
    internal const string DefaultSeparator = " ";

    public List<JsonMember> Members { get; } = [];

    internal string EmptyTrivia { get; set; } = "";

    public JsonMember? Find(string name) =>
        Members.Find(m => m.Key.Value.Equals(name, StringComparison.OrdinalIgnoreCase));

    internal override void Render(StringBuilder sb)
    {
        sb.Append('{');
        if (Members.Count == 0) sb.Append(EmptyTrivia);
        for (var i = 0; i < Members.Count; i++)
        {
            if (i > 0) sb.Append(',');
            var member = Members[i];
            sb.Append(member.Before).Append(member.Key.Raw).Append(member.BeforeColon).Append(':').Append(member.AfterColon);
            member.Value.Render(sb);
            sb.Append(member.After);
        }
        sb.Append('}');
    }

    public override JsonValue Clone()
    {
        var copy = new JsonObject { EmptyTrivia = EmptyTrivia };
        copy.Members.AddRange(Members.Select(m => m.Clone()));
        return copy;
    }

    public override ValueNode ToValueNode() =>
        new StructNode("json", [.. Members.Select(m => new Member(m.Key.Value, m.Value.ToValueNode()))], isJson: true) { Source = this };

    /// <summary>Troca o valor de um campo ou o acrescenta no fim, no estilo dos campos que já existem aqui.</summary>
    public void Set(string name, JsonValue value)
    {
        if (Find(name) is { } existing)
        {
            existing.Value = value;
            return;
        }
        var key = JsonScalar.FromString(name);
        if (Members.Count == 0)
        {
            Members.Add(new JsonMember(EmptyTrivia, key, "", "", value, ""));
            return;
        }
        var separator = Members.Count > 1 ? Members[1].Before : DefaultSeparator;
        // O espaço antes do '}' continua antes do '}'.
        var last = Members[^1];
        Members.Add(new JsonMember(separator, key, Members[0].BeforeColon, Members[0].AfterColon, value, last.After));
        last.After = "";
    }

    public bool Remove(string name)
    {
        var index = Members.FindIndex(m => m.Key.Value.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (index < 0) return false;
        var removed = Members[index];
        Members.RemoveAt(index);
        if (Members.Count == 0) EmptyTrivia = "";
        else if (index == 0) Members[0].Before = removed.Before;
        else if (index == Members.Count) Members[^1].After = removed.After;
        return true;
    }
}

public sealed class JsonArray : JsonValue
{
    public List<JsonItem> Items { get; } = [];

    internal string EmptyTrivia { get; set; } = "";

    internal override void Render(StringBuilder sb)
    {
        sb.Append('[');
        if (Items.Count == 0) sb.Append(EmptyTrivia);
        for (var i = 0; i < Items.Count; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append(Items[i].Before);
            Items[i].Value.Render(sb);
            sb.Append(Items[i].After);
        }
        sb.Append(']');
    }

    public override JsonValue Clone()
    {
        var copy = new JsonArray { EmptyTrivia = EmptyTrivia };
        copy.Items.AddRange(Items.Select(i => new JsonItem(i.Before, i.Value.Clone(), i.After)));
        return copy;
    }

    public override ValueNode ToValueNode() =>
        new ListNode("json", [.. Items.Select(i => i.Value.ToValueNode())], isJson: true) { Source = this };

    /// <summary>
    /// Troca a lista de elementos mantendo o estilo do array: o espaço depois do <c>[</c>, o separador
    /// entre elementos e o espaço antes do <c>]</c>.
    /// </summary>
    public void SetItems(IReadOnlyList<JsonValue> values)
    {
        if (values.Count == Items.Count && values.Zip(Items).All(p => ReferenceEquals(p.First, p.Second.Value))) return;

        var open = Items.Count > 0 ? Items[0].Before : EmptyTrivia;
        var close = Items.Count > 0 ? Items[^1].After : "";
        var separator = Items.Count > 1 ? Items[1].Before : JsonObject.DefaultSeparator;
        Items.Clear();
        for (var i = 0; i < values.Count; i++)
        {
            Items.Add(new JsonItem(i == 0 ? open : separator, values[i], i == values.Count - 1 ? close : ""));
        }
        if (Items.Count == 0) EmptyTrivia = "";
    }
}

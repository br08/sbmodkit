using System.Globalization;
using System.Text;

namespace SbModKit.Scanner;

internal enum LuaTokenKind
{
    Name,
    Keyword,
    Number,
    String,
    Symbol,
    End,
}

/// <param name="Text">O nome, a palavra, o símbolo ou o número como está escrito; num texto, o conteúdo dele, já sem as aspas.</param>
/// <param name="Start">Onde começa no arquivo, em caracteres.</param>
internal sealed record LuaToken(LuaTokenKind Kind, string Text, int Line, int Start)
{
    public bool Is(string symbolOrKeyword) => Kind is LuaTokenKind.Symbol or LuaTokenKind.Keyword && Text == symbolOrKeyword;
}

/// <param name="Trailing">Há código antes dele na mesma linha.</param>
internal sealed record LuaComment(int FirstLine, int LastLine, string Text, bool Trailing);

internal sealed class LuaSyntaxException(string message, int line) : Exception(message)
{
    public int Line { get; } = line;
}

/// <summary>
/// Separa um arquivo Lua em palavras, sem executar nada. Os comentários ficam à parte, com as linhas, para virar a
/// descrição das configurações.
/// </summary>
internal sealed class LuaLexer
{
    private static readonly HashSet<string> Keywords =
    [
        "and", "break", "do", "else", "elseif", "end", "false", "for", "function", "goto", "if", "in", "local", "nil", "not", "or",
        "repeat", "return", "then", "true", "until", "while",
    ];

    private static readonly string[] LongSymbols = ["...", "..", "==", "~=", "<=", ">=", "//", "::", "<<", ">>"];

    private readonly string _text;
    private int _position;
    private int _line = 1;
    private int _lastTokenLine;

    private LuaLexer(string text) => _text = text;

    public List<LuaToken> Tokens { get; } = [];

    public List<LuaComment> Comments { get; } = [];

    /// <exception cref="LuaSyntaxException">Um texto ou comentário que não termina.</exception>
    public static LuaLexer Read(string text)
    {
        var lexer = new LuaLexer(text);
        lexer.Run();
        return lexer;
    }

    private char Peek(int ahead = 0) => _position + ahead < _text.Length ? _text[_position + ahead] : '\0';

    private void Run()
    {
        // A primeira linha pode ser um "#!" de script.
        if (_text.StartsWith("#!", StringComparison.Ordinal)) SkipLine();
        while (true)
        {
            SkipSpace();
            if (_position >= _text.Length) break;
            var start = _position;
            var line = _line;
            var c = Peek();
            if (c == '-' && Peek(1) == '-')
            {
                ReadComment(line);
                continue;
            }
            if (char.IsAsciiLetter(c) || c == '_')
            {
                while (char.IsAsciiLetterOrDigit(Peek()) || Peek() == '_') _position++;
                var word = _text[start.._position];
                Add(Keywords.Contains(word) ? LuaTokenKind.Keyword : LuaTokenKind.Name, word, line, start);
            }
            else if (char.IsAsciiDigit(c) || (c == '.' && char.IsAsciiDigit(Peek(1))))
            {
                ReadNumber();
                Add(LuaTokenKind.Number, _text[start.._position], line, start);
            }
            else if (c is '"' or '\'')
            {
                Add(LuaTokenKind.String, ReadQuoted(c, line), line, start);
            }
            else if (c == '[' && LongBracketLevel() is >= 0 and var level)
            {
                Add(LuaTokenKind.String, ReadLong(level, line), line, start);
            }
            else
            {
                var symbol = LongSymbols.FirstOrDefault(s => string.CompareOrdinal(_text, _position, s, 0, s.Length) == 0) ?? c.ToString();
                _position += symbol.Length;
                Add(LuaTokenKind.Symbol, symbol, line, start);
            }
        }
        Tokens.Add(new LuaToken(LuaTokenKind.End, "", _line, _text.Length));
    }

    private void Add(LuaTokenKind kind, string text, int line, int start)
    {
        Tokens.Add(new LuaToken(kind, text, line, start));
        _lastTokenLine = _line;
    }

    private void SkipSpace()
    {
        while (_position < _text.Length && char.IsWhiteSpace(_text[_position]))
        {
            if (_text[_position] == '\n') _line++;
            _position++;
        }
    }

    private void SkipLine()
    {
        while (_position < _text.Length && _text[_position] != '\n') _position++;
    }

    private void ReadComment(int line)
    {
        var trailing = _lastTokenLine == line && Tokens.Count > 0;
        _position += 2;
        string text;
        if (Peek() == '[' && LongBracketLevel() is >= 0 and var level)
        {
            text = ReadLong(level, line);
        }
        else
        {
            var start = _position;
            SkipLine();
            text = _text[start.._position];
        }
        Comments.Add(new LuaComment(line, _line, text.Trim(), trailing));
    }

    /// <summary>O nível de um <c>[[</c> ou <c>[==[</c> na posição atual; -1 se não é um.</summary>
    private int LongBracketLevel()
    {
        var level = 0;
        while (Peek(1 + level) == '=') level++;
        return Peek(1 + level) == '[' ? level : -1;
    }

    private string ReadLong(int level, int line)
    {
        _position += level + 2;
        // Uma quebra logo depois da abertura não faz parte do texto.
        if (Peek() == '\r') _position++;
        if (Peek() == '\n')
        {
            _position++;
            _line++;
        }
        var close = "]" + new string('=', level) + "]";
        var end = _text.IndexOf(close, _position, StringComparison.Ordinal);
        if (end < 0) throw new LuaSyntaxException(Tr("a long string or comment doesn't end"), line);
        var content = _text[_position..end];
        _line += content.Count(ch => ch == '\n');
        _position = end + close.Length;
        return content;
    }

    private string ReadQuoted(char quote, int line)
    {
        _position++;
        var value = new StringBuilder();
        while (true)
        {
            if (_position >= _text.Length || Peek() == '\n') throw new LuaSyntaxException(Tr("a string doesn't end"), line);
            var c = _text[_position++];
            if (c == quote) return value.ToString();
            if (c != '\\')
            {
                value.Append(c);
                continue;
            }
            var escaped = Peek();
            _position++;
            switch (escaped)
            {
                case 'n': value.Append('\n'); break;
                case 't': value.Append('\t'); break;
                case 'r': value.Append('\r'); break;
                case 'a': value.Append('\a'); break;
                case 'b': value.Append('\b'); break;
                case 'f': value.Append('\f'); break;
                case 'v': value.Append('\v'); break;
                case '\n':
                    value.Append('\n');
                    _line++;
                    break;
                case 'z':
                    while (char.IsWhiteSpace(Peek()))
                    {
                        if (Peek() == '\n') _line++;
                        _position++;
                    }
                    break;
                case 'x' when Uri.IsHexDigit(Peek()) && Uri.IsHexDigit(Peek(1)):
                    value.Append((char)int.Parse(_text.AsSpan(_position, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                    _position += 2;
                    break;
                case var d when char.IsAsciiDigit(d):
                    var digits = d.ToString();
                    while (digits.Length < 3 && char.IsAsciiDigit(Peek())) digits += _text[_position++];
                    value.Append((char)int.Parse(digits, CultureInfo.InvariantCulture));
                    break;
                default:
                    value.Append(escaped);
                    break;
            }
        }
    }

    private void ReadNumber()
    {
        var hex = Peek() == '0' && Peek(1) is 'x' or 'X';
        if (hex) _position += 2;
        while (true)
        {
            var c = Peek();
            if ((hex ? Uri.IsHexDigit(c) : char.IsAsciiDigit(c)) || c == '.')
            {
                _position++;
            }
            else if ((hex ? c is 'p' or 'P' : c is 'e' or 'E'))
            {
                _position++;
                if (Peek() is '+' or '-') _position++;
            }
            else
            {
                break;
            }
        }
    }
}

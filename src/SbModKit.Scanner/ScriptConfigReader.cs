using System.Security.Cryptography;
using System.Text;
using SbModKit.Core.Domain;

namespace SbModKit.Scanner;

/// <summary>
/// Lê a configuração de um mod do UE4SS sem executar nenhum script: os <c>.ini</c> e <c>.cfg</c>, os arquivos Lua feitos
/// só de valores e, se não há nenhum dos dois, o topo do <c>Scripts/main.lua</c>, antes do código. Lê também as teclas.
/// </summary>
public static class ScriptConfigReader
{
    /// <summary>Um arquivo maior que isto não é lido como texto; só entra na impressão digital.</summary>
    private const int MaxText = 8 * 1024 * 1024;

    private const string EntryScript = "Scripts/main.lua";

    private static readonly string[] RegisterNames = ["RegisterKeyBind", "RegisterKeyBindAsync"];

    /// <summary>As palavras que marcam o topo de um script como configuração.</summary>
    private static readonly string[] SettingWords = ["config", "setting", "option", "opção", "opções", "ajuste"];

    /// <summary>Os nomes com pontos que contam como valor: as teclas e os modificadores do UE4SS.</summary>
    private static readonly string[] ReferenceRoots = ["Key", "ModifierKey"];

    /// <param name="files">Cada arquivo do mod: o caminho a partir da pasta dele e onde ler o conteúdo.</param>
    public static async Task<ScriptConfig> ReadAsync(IEnumerable<(string Path, string File)> files, CancellationToken cancellation = default)
    {
        var contents = new List<(string Path, byte[] Content)>();
        foreach (var (path, file) in files) contents.Add((path, await File.ReadAllBytesAsync(file, cancellation)));
        return Read(contents);
    }

    /// <param name="files">Cada arquivo do mod: o caminho a partir da pasta dele e o conteúdo.</param>
    public static ScriptConfig Read(IReadOnlyList<(string Path, byte[] Content)> files)
    {
        var sources = files
            .Select(f => new Source(f.Path.Replace('\\', '/').TrimStart('/'), f.Content))
            .OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var found = new List<Found>();
        var lua = new List<(Source Source, LuaLexer Lexed)>();
        foreach (var source in sources)
        {
            if (source.Content.Length > MaxText) continue;
            if (source.IsIni)
            {
                var settings = ReadIni(source);
                if (settings.Count > 0) source.Role = Role.Config;
                found.AddRange(settings);
            }
            else if (source.IsLua && TryLex(source) is { } lexed)
            {
                lua.Add((source, lexed));
                // O script de entrada é o que o UE4SS roda: dele, só vale o topo.
                if (IsEntry(source) || lexed.Tokens.Any(t => t.Is("function"))) continue;
                var read = new LuaReader(source, lexed, topOnly: false).Read();
                if (!read.IsValuesOnly || read.Settings.Count == 0) continue;
                source.Role = Role.Config;
                found.AddRange(read.Settings);
            }
        }

        // Sem arquivo de configuração, vale o que o autor deixou no topo do script.
        if (found.Count == 0 && lua.FirstOrDefault(l => IsEntry(l.Source)) is { Source: not null } entry)
        {
            var read = new LuaReader(entry.Source, entry.Lexed, topOnly: true).Read();
            if (read.Settings.Count > 0 && MarksSettings(entry.Lexed, read.Stop))
            {
                entry.Source.Role = Role.Top;
                entry.Source.CodeStart = read.Stop;
                found.AddRange(read.Settings);
            }
        }

        var keys = KeysFromSettings(found).ToList();
        foreach (var (source, lexed) in lua) keys.AddRange(KeysFromCalls(source, lexed, found));
        return new ScriptConfig([.. found.Select(f => f.Setting)], Distinct(keys), Fingerprint(sources));
    }

    /// <summary>
    /// Um comentário antes do código fala em configuração, como o "SETTINGS" do UltraViolenceBlood. Sem isso, o topo do
    /// script costuma ter só constantes do próprio código, como o <c>VerboseLogging</c> dos mods que vêm com o UE4SS.
    /// </summary>
    private static bool MarksSettings(LuaLexer lexed, int stop)
    {
        var line = lexed.Tokens.FirstOrDefault(t => t.Start >= stop)?.Line ?? int.MaxValue;
        return lexed.Comments.Any(c => c.FirstLine < line && SettingWords.Any(w => c.Text.Contains(w, StringComparison.OrdinalIgnoreCase)));
    }

    private static bool IsEntry(Source source) => source.Path.Equals(EntryScript, StringComparison.OrdinalIgnoreCase);

    private static LuaLexer? TryLex(Source source)
    {
        try
        {
            return LuaLexer.Read(source.Text);
        }
        catch (LuaSyntaxException)
        {
            // Um arquivo que não é Lua válido não tem o que ler; continua contando na impressão digital.
            return null;
        }
    }

    /// <summary><c>chave=valor</c>, com <c>[seção]</c> e comentários <c>;</c> e <c>#</c>.</summary>
    private static List<Found> ReadIni(Source source)
    {
        var found = new List<Found>();
        var lines = source.Text.Split('\n');
        string? section = null;
        var comments = new List<string>();
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (line.Length == 0)
            {
                comments.Clear();
            }
            else if (line[0] is ';' or '#')
            {
                comments.Add(line[1..]);
            }
            else if (line[0] == '[' && line[^1] == ']')
            {
                section = line[1..^1].Trim();
                comments.Clear();
            }
            else if (line.IndexOf('=') is > 0 and var equals)
            {
                var value = line[(equals + 1)..].Trim();
                var setting = new ScriptSetting(source.Path, i + 1, line[..equals].Trim(), value, Clean(comments), section);
                found.Add(new Found(setting, null, value));
                comments.Clear();
            }
            else
            {
                comments.Clear();
            }
        }
        return found;
    }

    /// <summary>
    /// As teclas que as configurações definem: um valor <c>Key.X</c>, com os <c>ModifierKeys</c> ao lado, e um texto que é o
    /// nome de uma tecla numa configuração com <c>Key</c> no nome, como <c>MenuKey = "F6"</c>.
    /// </summary>
    private static IEnumerable<ScriptKey> KeysFromSettings(List<Found> found)
    {
        foreach (var item in found)
        {
            var setting = item.Setting;
            if (KeyOfReference(item.Value) is { } key)
            {
                var prefix = setting.Name[..(setting.Name.LastIndexOf('.') + 1)];
                var modifiers = found.FirstOrDefault(f => f.Setting.File == setting.File
                    && (f.Setting.Name.Equals(prefix + "ModifierKeys", StringComparison.OrdinalIgnoreCase) || f.Setting.Name.Equals(prefix + "Modifiers", StringComparison.OrdinalIgnoreCase)));
                yield return new ScriptKey(key, ModifiersOf(modifiers?.Value) ?? [], setting.File, setting.Line, setting.Name);
            }
            else if (item.Text is { } text && Leaf(setting.Name).Contains("key", StringComparison.OrdinalIgnoreCase) && KeyNames.Parse(text) is { } parsed)
            {
                yield return new ScriptKey(parsed.Key, parsed.Modifiers, setting.File, setting.Line, setting.Name);
            }
        }
    }

    /// <summary>
    /// As teclas das chamadas <c>RegisterKeyBind</c> e <c>RegisterKeyBindAsync</c>: escritas direto, como <c>Key.F9</c>, ou por
    /// uma configuração lida. Uma que não dá para saber assim é escolhida pelo script ao rodar.
    /// </summary>
    private static IEnumerable<ScriptKey> KeysFromCalls(Source source, LuaLexer lexed, List<Found> found)
    {
        var tokens = lexed.Tokens;
        for (var i = 0; i < tokens.Count - 1; i++)
        {
            var token = tokens[i];
            if (token.Kind != LuaTokenKind.Name || !RegisterNames.Contains(token.Text) || !tokens[i + 1].Is("(")) continue;
            // Uma definição, como nos arquivos de tipos do UE4SS, ou um método de outra coisa.
            if (i > 0 && (tokens[i - 1].Is("function") || tokens[i - 1].Is(".") || tokens[i - 1].Is(":"))) continue;

            var (first, next) = Argument(tokens, i + 2);
            var key = ResolveKey(first, found, out var setting);
            IReadOnlyList<string>? modifiers = [];
            if (tokens[next].Is(","))
            {
                var second = next + 1;
                if (tokens[second].Is("{"))
                {
                    var (table, after) = Argument(tokens, second);
                    modifiers = tokens[after].Is(",") ? ModifiersOf(table) : [];
                }
                else if (!tokens[second].Is("function"))
                {
                    // Um nome no segundo lugar é a função, se a chamada termina nele; senão, são modificadores guardados numa variável.
                    var (name, after) = Argument(tokens, second);
                    if (tokens[after].Is(",")) modifiers = ModifiersOfSetting(name, found);
                }
            }
            if (key is null || modifiers is null)
            {
                // Uma tabela de teclas já lida, como a do Keybinds, que o script percorre ao rodar.
                if (first.Count > 0 && first[0].Kind == LuaTokenKind.Name && UsesReadKeys(first[0].Text, found)) continue;
                yield return new ScriptKey(null, [], source.Path, token.Line);
            }
            else
            {
                yield return new ScriptKey(key, modifiers, source.Path, token.Line, setting);
            }
        }
    }

    /// <summary>Os tokens de um argumento e a posição do <c>,</c> ou <c>)</c> que o termina.</summary>
    private static (List<LuaToken> Tokens, int Next) Argument(List<LuaToken> tokens, int start)
    {
        var depth = 0;
        var i = start;
        for (; i < tokens.Count - 1; i++)
        {
            var t = tokens[i];
            if (depth == 0 && (t.Is(",") || t.Is(")"))) break;
            if (t.Is("(") || t.Is("{") || t.Is("[")) depth++;
            else if (t.Is(")") || t.Is("}") || t.Is("]")) depth--;
        }
        return (tokens[start..i], i);
    }

    private static string? ResolveKey(List<LuaToken> argument, List<Found> found, out string? setting)
    {
        setting = null;
        if (DottedName(argument) is not { } name) return null;
        if (name.StartsWith("Key.", StringComparison.Ordinal) && KeyNames.IsKnown(name[4..])) return name[4..];
        var item = found.FirstOrDefault(f => f.Setting.Name == name);
        if (KeyOfReference(item?.Value) is not { } key) return null;
        setting = name;
        return key;
    }

    private static IReadOnlyList<string>? ModifiersOfSetting(List<LuaToken> argument, List<Found> found) =>
        DottedName(argument) is { } name && found.FirstOrDefault(f => f.Setting.Name == name) is { } item ? ModifiersOf(item.Value) : null;

    /// <summary>A tabela é de teclas já lidas nas configurações, como <c>Keybinds[nome].Key</c>.</summary>
    private static bool UsesReadKeys(string root, List<Found> found) =>
        found.Any(f => f.Setting.Name.StartsWith(root + ".", StringComparison.Ordinal) && KeyOfReference(f.Value) is not null);

    /// <summary><c>Key.F9</c>, <c>MENU.KEY</c>; nulo se o argumento não é só um nome com pontos.</summary>
    private static string? DottedName(List<LuaToken> tokens)
    {
        if (tokens.Count == 0 || tokens.Count % 2 == 0) return null;
        for (var i = 0; i < tokens.Count; i++)
        {
            if (i % 2 == 0 ? tokens[i].Kind != LuaTokenKind.Name : !tokens[i].Is(".")) return null;
        }
        return string.Concat(tokens.Select(t => t.Text));
    }

    /// <summary>Os modificadores de uma tabela <c>{ModifierKey.CONTROL}</c>; nulo se ela tem outra coisa.</summary>
    private static IReadOnlyList<string>? ModifiersOf(List<LuaToken> table)
    {
        if (table.Count < 2 || !table[0].Is("{") || !table[^1].Is("}")) return null;
        var names = new List<string>();
        foreach (var item in Split(table[1..^1]))
        {
            if (DottedName(item) is not { } name || !name.StartsWith("ModifierKey.", StringComparison.Ordinal) || !KeyNames.IsModifier(name[12..])) return null;
            names.Add(name[12..]);
        }
        return KeyNames.Sort(names);
    }

    private static IReadOnlyList<string>? ModifiersOf(LuaValue? value)
    {
        if (value is not LuaTable table) return null;
        var names = new List<string>();
        foreach (var field in table.Fields)
        {
            if (field.Key is not null || field.Value is not LuaReference { Path: var path } || !path.StartsWith("ModifierKey.", StringComparison.Ordinal) || !KeyNames.IsModifier(path[12..])) return null;
            names.Add(path[12..]);
        }
        return KeyNames.Sort(names);
    }

    private static IEnumerable<List<LuaToken>> Split(List<LuaToken> tokens)
    {
        var current = new List<LuaToken>();
        foreach (var token in tokens)
        {
            if (token.Is(",") || token.Is(";"))
            {
                if (current.Count > 0) yield return current;
                current = [];
            }
            else
            {
                current.Add(token);
            }
        }
        if (current.Count > 0) yield return current;
    }

    private static string? KeyOfReference(LuaValue? value) =>
        value is LuaReference { Path: var path } && path.StartsWith("Key.", StringComparison.Ordinal) && KeyNames.IsKnown(path[4..]) ? path[4..] : null;

    private static string Leaf(string name) => name[(name.LastIndexOf('.') + 1)..];

    /// <summary>A mesma tecla lida de dois jeitos fica uma vez só, de preferência com a configuração que a define.</summary>
    private static List<ScriptKey> Distinct(List<ScriptKey> keys) =>
    [
        .. keys.GroupBy(k => k.Identity)
            .Select(g => g.FirstOrDefault(k => k.Setting is not null) ?? g.First())
            .OrderBy(k => k.File, StringComparer.OrdinalIgnoreCase)
            .ThenBy(k => k.Line),
    ];

    /// <summary>
    /// A mesma da <see cref="RuntimeModScanner.FingerprintAsync"/>, sem os arquivos de configuração e, no script de onde
    /// saíram configurações, só com o código depois delas.
    /// </summary>
    private static string Fingerprint(List<Source> sources)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var source in sources.Where(s => s.Role != Role.Config))
        {
            hash.AppendData(Encoding.UTF8.GetBytes(source.Path + "\n"));
            hash.AppendData(source.Role == Role.Top ? Encoding.UTF8.GetBytes(source.Text[source.CodeStart..]) : source.Content);
        }
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    /// <summary>O comentário do autor em uma linha: sem os marcadores, as linhas de enfeite e os espaços a mais.</summary>
    internal static string? Clean(IEnumerable<string> lines)
    {
        var parts = lines
            .SelectMany(l => l.Split('\n'))
            .Select(l => l.Trim().TrimStart('-', ';', '#', '=', '*', ' ').TrimEnd('-', '=', '#', '*', ' ').Trim())
            .Where(l => l.Any(char.IsLetterOrDigit));
        var text = string.Join(' ', parts);
        return text.Length == 0 ? null : text;
    }

    private enum Role
    {
        Code,
        Config,
        Top,
    }

    private sealed class Source(string path, byte[] content)
    {
        private string? _text;

        public string Path { get; } = path;

        public byte[] Content { get; } = content;

        public Role Role { get; set; }

        /// <summary>Num script com configurações no topo, onde começa o código.</summary>
        public int CodeStart { get; set; }

        public bool IsIni => Path.EndsWith(".ini", StringComparison.OrdinalIgnoreCase) || Path.EndsWith(".cfg", StringComparison.OrdinalIgnoreCase);

        public bool IsLua => Path.EndsWith(".lua", StringComparison.OrdinalIgnoreCase);

        public string Text => _text ??= Decode(Content);

        private static string Decode(byte[] content)
        {
            var bom = content.AsSpan().StartsWith((byte[])[0xEF, 0xBB, 0xBF]) ? 3 : 0;
            return Encoding.UTF8.GetString(content, bom, content.Length - bom);
        }
    }

    /// <param name="Value">O valor lido de um arquivo Lua; nulo num INI ou se só dá para saber rodando o script.</param>
    /// <param name="Text">O texto do valor, sem aspas: o de um INI ou o de um texto em Lua.</param>
    private sealed record Found(ScriptSetting Setting, LuaValue? Value, string? Text);

    private abstract record LuaValue;

    private sealed record LuaText(string Value) : LuaValue;

    /// <param name="Text">Como está escrito: um número, <c>true</c>, <c>false</c> ou <c>nil</c>.</param>
    private sealed record LuaWord(string Text) : LuaValue;

    /// <summary>Um nome com pontos, como <c>Key.F10</c>, que fica como texto.</summary>
    private sealed record LuaReference(string Path) : LuaValue;

    /// <param name="Key">O nome do campo; nulo num campo sem nome, como os de uma lista.</param>
    private sealed record LuaField(string? Key, LuaValue Value, int Line);

    private sealed record LuaTable(IReadOnlyList<LuaField> Fields) : LuaValue
    {
        /// <summary>Todos os campos têm nome, e cada um vira uma configuração.</summary>
        public bool IsRecord => Fields.Count > 0 && Fields.All(f => f.Key is not null);
    }

    /// <summary>
    /// Lê as atribuições de valor de um arquivo Lua. Nada é executado: só textos, números, <c>true</c>, <c>false</c>,
    /// <c>nil</c>, tabelas e nomes com pontos contam como valor.
    /// </summary>
    /// <param name="topOnly">Para na primeira linha que não é uma atribuição de valor, ignorando os <c>require</c>.</param>
    private sealed class LuaReader(Source source, LuaLexer lexed, bool topOnly)
    {
        private static readonly HashSet<string> Operators =
            ["..", "+", "-", "*", "/", "//", "%", "^", "==", "~=", "<", ">", "<=", ">=", "&", "|", "~", "<<", ">>", "(", "[", ":", ".", "{", "and", "or"];

        private readonly List<LuaToken> _tokens = lexed.Tokens;
        private readonly List<Found> _settings = [];
        private readonly Dictionary<int, LuaComment> _trailing = lexed.Comments.Where(c => c.Trailing).GroupBy(c => c.FirstLine).ToDictionary(g => g.Key, g => g.First());
        private readonly Dictionary<int, LuaComment> _above = lexed.Comments.Where(c => !c.Trailing).GroupBy(c => c.LastLine).ToDictionary(g => g.Key, g => g.Last());
        private int _i;

        private LuaToken Peek(int ahead = 0) => _tokens[Math.Min(_i + ahead, _tokens.Count - 1)];

        /// <returns>
        /// As configurações; se o arquivo inteiro é só de valores; e onde começa o código, em caracteres, se parou antes do
        /// fim.
        /// </returns>
        public (List<Found> Settings, bool IsValuesOnly, int Stop) Read()
        {
            while (Peek().Kind != LuaTokenKind.End)
            {
                var start = Peek();
                if (!Statement()) return (_settings, false, start.Start);
            }
            return (_settings, true, source.Text.Length);
        }

        /// <summary>Lê uma linha de valores; falso se é código.</summary>
        private bool Statement()
        {
            var start = _i;
            if (Peek().Is(";"))
            {
                _i++;
                return true;
            }
            if (Peek().Is("local"))
            {
                _i++;
                if (Peek().Kind != LuaTokenKind.Name) return false;
                var name = Peek();
                _i++;
                // local x <const> = ...
                if (Peek().Is("<") && Peek(1).Kind == LuaTokenKind.Name && Peek(2).Is(">")) _i += 3;
                if (!Peek().Is("=")) return false;
                _i++;
                return Assign(name.Text, name.Line, start);
            }
            if (Peek().Kind == LuaTokenKind.Name)
            {
                if (IsRequire())
                {
                    SkipRequire();
                    return true;
                }
                var first = Peek();
                if (Target() is { } target && Peek().Is("="))
                {
                    _i++;
                    return Assign(target, first.Line, start);
                }
                _i = start;
                return false;
            }
            if (Peek().Is("return"))
            {
                _i++;
                // return Config
                if (Peek().Kind == LuaTokenKind.Name && (Peek(1).Kind == LuaTokenKind.End || Peek(1).Is(";")))
                {
                    _i++;
                    return true;
                }
                if (Peek().Is("{") && Value() is LuaTable table && !IsOperator(Peek()))
                {
                    // Uma lista devolvida não tem nomes para virar configurações.
                    if (table.IsRecord) Add("", table, 0);
                    return true;
                }
                _i = start;
                return false;
            }
            return false;
        }

        /// <summary><c>Config.KeyforUI</c>, <c>Keybinds["Dump"]</c>; nulo se não é um nome que recebe valor.</summary>
        private string? Target()
        {
            var name = new StringBuilder(Peek().Text);
            _i++;
            while (true)
            {
                if (Peek().Is(".") && Peek(1).Kind == LuaTokenKind.Name)
                {
                    name.Append('.').Append(Peek(1).Text);
                    _i += 2;
                }
                else if (Peek().Is("[") && Peek(1).Kind == LuaTokenKind.String && Peek(2).Is("]"))
                {
                    name.Append('.').Append(Peek(1).Text);
                    _i += 3;
                }
                else
                {
                    return name.ToString();
                }
            }
        }

        private bool Assign(string name, int line, int start)
        {
            if (IsRequire())
            {
                SkipRequire();
                return true;
            }
            var before = _i;
            var value = Value();
            if (value is null || IsOperator(Peek()))
            {
                _i = before;
                if (topOnly)
                {
                    _i = start;
                    return false;
                }
                SkipExpression();
                _settings.Add(new Found(Setting(name, line, null), null, null));
                return true;
            }
            // local Config = {}: só um lugar para guardar os valores que vêm depois.
            if (value is LuaTable { Fields.Count: 0 }) return true;
            Add(name, value, line);
            return true;
        }

        private void Add(string name, LuaValue value, int line)
        {
            if (value is LuaTable { IsRecord: true } table)
            {
                foreach (var field in table.Fields) Add(Join(name, field.Key!), field.Value, field.Line);
                return;
            }
            _settings.Add(new Found(Setting(name, line, Render(value)), value, value is LuaText text ? text.Value : null));
        }

        private static string Join(string prefix, string key) => prefix.Length == 0 ? key : key.StartsWith('[') ? prefix + key : $"{prefix}.{key}";

        private ScriptSetting Setting(string name, int line, string? value) => new(source.Path, line, name, value, CommentAt(line));

        private string? CommentAt(int line)
        {
            if (_trailing.TryGetValue(line, out var trailing)) return Clean([trailing.Text]);
            var block = new List<string>();
            var current = line - 1;
            while (_above.TryGetValue(current, out var comment))
            {
                block.Insert(0, comment.Text);
                current = comment.FirstLine - 1;
            }
            return Clean(block);
        }

        private bool IsRequire() =>
            Peek().Kind == LuaTokenKind.Name && Peek().Text == "require"
            && (Peek(1).Kind == LuaTokenKind.String || (Peek(1).Is("(") && Peek(2).Kind == LuaTokenKind.String && Peek(3).Is(")")))
            && !IsOperator(Peek(Peek(1).Kind == LuaTokenKind.String ? 2 : 4));

        private void SkipRequire() => _i += Peek(1).Kind == LuaTokenKind.String ? 2 : 4;

        private static bool IsOperator(LuaToken token) => token.Kind is LuaTokenKind.Symbol or LuaTokenKind.Keyword && Operators.Contains(token.Text);

        /// <summary>Pula uma expressão que não é valor, até a próxima linha que começa outra atribuição.</summary>
        private void SkipExpression()
        {
            var depth = 0;
            var line = Peek().Line;
            while (Peek().Kind != LuaTokenKind.End)
            {
                var t = Peek();
                if (depth == 0 && t.Line > line && (t.Kind == LuaTokenKind.Name || t.Is("local") || t.Is("return") || t.Is(";"))) return;
                if (t.Is("(") || t.Is("{") || t.Is("[")) depth++;
                else if (t.Is(")") || t.Is("}") || t.Is("]")) depth = Math.Max(0, depth - 1);
                line = t.Line;
                _i++;
            }
        }

        private LuaValue? Value()
        {
            var t = Peek();
            switch (t.Kind)
            {
                case LuaTokenKind.String:
                    _i++;
                    return new LuaText(t.Text);
                case LuaTokenKind.Number:
                    _i++;
                    return new LuaWord(t.Text);
                case LuaTokenKind.Keyword when t.Text is "true" or "false" or "nil":
                    _i++;
                    return new LuaWord(t.Text);
                case LuaTokenKind.Symbol when t.Text == "-" && Peek(1).Kind == LuaTokenKind.Number:
                    _i += 2;
                    return new LuaWord("-" + Peek(-1).Text);
                case LuaTokenKind.Name:
                    var parts = new List<string> { t.Text };
                    _i++;
                    while (Peek().Is(".") && Peek(1).Kind == LuaTokenKind.Name)
                    {
                        parts.Add(Peek(1).Text);
                        _i += 2;
                    }
                    // Um nome sozinho é outra variável; seguido de ( ou [, é uma chamada ou um índice. De outra raiz, como
                    // UEHelpers.GetPlayerController, é código.
                    if (parts.Count != 2 || !ReferenceRoots.Contains(parts[0]) || Peek().Is("(") || Peek().Is(":") || Peek().Is("[") || Peek().Is("{") || Peek().Kind == LuaTokenKind.String) return null;
                    return new LuaReference(string.Join('.', parts));
                case LuaTokenKind.Symbol when t.Text == "{":
                    return Table();
                default:
                    return null;
            }
        }

        private LuaTable? Table()
        {
            _i++;
            var fields = new List<LuaField>();
            while (!Peek().Is("}"))
            {
                var line = Peek().Line;
                string? key = null;
                if (Peek().Is("["))
                {
                    _i++;
                    var index = Peek();
                    if (index.Kind is not (LuaTokenKind.String or LuaTokenKind.Number) || !Peek(1).Is("]") || !Peek(2).Is("=")) return null;
                    key = index.Kind == LuaTokenKind.String ? index.Text : $"[{index.Text}]";
                    _i += 3;
                }
                else if (Peek().Kind == LuaTokenKind.Name && Peek(1).Is("="))
                {
                    key = Peek().Text;
                    _i += 2;
                }
                if (Value() is not { } value) return null;
                fields.Add(new LuaField(key, value, line));
                if (Peek().Is(",") || Peek().Is(";")) _i++;
                else if (!Peek().Is("}")) return null;
            }
            _i++;
            return new LuaTable(fields);
        }

        private static string Render(LuaValue value) => value switch
        {
            LuaText text => $"\"{text.Value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n")}\"",
            LuaWord word => word.Text,
            LuaReference reference => reference.Path,
            LuaTable { Fields.Count: 0 } => "{}",
            LuaTable table => "{ " + string.Join(", ", table.Fields.Select(f => f.Key is null ? Render(f.Value) : $"{f.Key} = {Render(f.Value)}")) + " }",
            _ => "",
        };
    }
}

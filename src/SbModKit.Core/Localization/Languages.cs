using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using SbModKit.Core.Json;

namespace SbModKit.Core.Localization;

/// <summary>Os idiomas que há: o inglês, que está no código, e um para cada arquivo de <c>translations/</c>.</summary>
public sealed partial class Languages
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerOptions.Web)
    {
        // Com o mesmo texto duas vezes, uma das traduções seria ignorada sem ninguém saber.
        AllowDuplicateProperties = false,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new TranslationConverter() },
    };

    private Languages(IReadOnlyList<Language> all, IReadOnlyList<Message> problems)
    {
        All = all;
        Problems = problems;
    }

    /// <summary>O inglês primeiro, e os outros pelo nome.</summary>
    public IReadOnlyList<Language> All { get; }

    /// <summary>O que há de errado com os arquivos de tradução, para dizer ao usuário.</summary>
    public IReadOnlyList<Message> Problems { get; }

    /// <param name="directory">A pasta dos arquivos; nula para a que acompanha o programa.</param>
    public static Languages Load(string? directory = null)
    {
        directory ??= Path.Combine(AppContext.BaseDirectory, "translations");
        var found = new List<Language>();
        var problems = new List<Message>();
        string[] files = Directory.Exists(directory) ? Directory.GetFiles(directory, "*.json") : [];
        foreach (var file in files.Order(StringComparer.Ordinal))
        {
            try
            {
                found.Add(Read(file, problems));
            }
            catch (Exception e) when (e is JsonTextException or JsonException or IOException or UnauthorizedAccessException)
            {
                var reason = (e as JsonTextException)?.Reason ?? Message.Raw(e.Message);
                problems.Add(Message.Of($"Couldn't read the translation file {file}, so its language isn't on the list. Fix the file, or take it out of the folder. The reason: {reason}"));
            }
        }
        return new Languages([Language.English, .. found.OrderBy(l => l.Name, StringComparer.OrdinalIgnoreCase)], problems);
    }

    /// <returns>Nulo se não há esse idioma.</returns>
    public Language? Find(string? code) => All.FirstOrDefault(l => l.Code.Equals(code?.Trim(), StringComparison.OrdinalIgnoreCase));

    private static Language Read(string file, List<Message> problems)
    {
        using var stream = File.OpenRead(file);
        var read = JsonSerializer.Deserialize<TranslationFile>(stream, Json) ?? throw new JsonTextException(Message.Of("there's nothing in it."));
        if (Filled(read.Name) is not { } name) throw new JsonTextException(Message.Of("the \"name\" is missing."));
        // Um texto vazio é um que ninguém traduziu ainda.
        var texts = (read.Texts ?? []).Where(t => Filled(t.Value.Other) is not null).ToList();
        // Um {2} que não existe no original derrubaria a tela que o mostrasse, e uma cor que não fecha, o comando do terminal.
        var wrong = texts.Where(t => !Fits(t.Key, t.Value)).Select(t => t.Key).ToList();
        if (wrong.Count > 0) problems.Add(Message.Of($"In the translation file {file}, these texts don't have the same numbers in braces, or the same colors in brackets, as the English ones. They appear in English until you fix them there: {string.Join(" | ", wrong)}"));
        var english = Language.English;
        var language = new Language(
            Path.GetFileNameWithoutExtension(file), name, Filled(read.GameTexts) ?? english.GameTexts,
            Filled(read.ShortDate) ?? english.Culture.DateTimeFormat.ShortDatePattern, Filled(read.DecimalSeparator) ?? english.Culture.NumberFormat.NumberDecimalSeparator,
            texts.Where(t => !wrong.Contains(t.Key)).ToDictionary(StringComparer.Ordinal));
        try
        {
            _ = DateTime.UnixEpoch.ToString("d", language.Culture);
        }
        catch (FormatException)
        {
            throw new JsonTextException(Message.Of($"\"{read.ShortDate}\" isn't a valid \"shortDate\"."));
        }
        return language;
    }

    private static string? Filled(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;

    private static bool Fits(string text, Translation translation)
    {
        var holes = HolesOf(text);
        // Sem chaves no original, uma solta na tradução é engano; com elas, podem ser do próprio texto, como em "expected '}'".
        var isFormat = holes.Count > 0 || translation.One is not null || text.IndexOfAny(['{', '}']) < 0;
        return new[] { translation.One, translation.Other }.OfType<string>().All(t => HolesOf(t).IsSubsetOf(holes) && (!isFormat || IsFormat(t)) && HasColorsOf(text, t));
    }

    /// <summary>Os <c>{0}</c>, <c>{1}</c>… que o texto tem.</summary>
    internal static HashSet<string> HolesOf(string text) => [.. Hole().Matches(text.Replace("{{", "", StringComparison.Ordinal)).Select(m => m.Groups[1].Value)];

    private static bool IsFormat(string text)
    {
        try
        {
            _ = System.Text.CompositeFormat.Parse(text);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>As cores podem mudar de ordem com a frase, mas nenhuma fecha antes de abrir.</summary>
    private static bool HasColorsOf(string text, string translation)
    {
        var colors = ColorsIn(translation);
        var open = 0;
        return colors.Order().SequenceEqual(ColorsIn(text).Order()) && colors.All(c => (open += c == "[/]" ? -1 : c.Length > 1 ? 1 : 0) >= 0);
    }

    /// <summary>As cores do terminal que o texto tem, como <c>[bold]</c> e <c>[/]</c>, e os colchetes que não são de nenhuma.</summary>
    private static List<string> ColorsIn(string text) => [.. Color().Matches(text).Select(m => m.Value)];

    [GeneratedRegex(@"\{(\d+)[^{}]*\}")]
    private static partial Regex Hole();

    [GeneratedRegex(@"\[(/|(bold|grey|red|green|yellow)[^\[\]]*)\]|[\[\]]")]
    private static partial Regex Color();

    /// <summary>O que há num arquivo de <c>translations/</c>. Só o nome é obrigatório; o que falta fica como em inglês.</summary>
    private sealed class TranslationFile
    {
        public string? Name { get; init; }

        /// <summary>A pasta do jogo com os textos neste idioma. O jogo não tem todos.</summary>
        public string? GameTexts { get; init; }

        public string? ShortDate { get; init; }

        public string? DecimalSeparator { get; init; }

        public Dictionary<string, Translation>? Texts { get; init; }
    }

    /// <summary>Um texto só, ou um para a quantidade 1 (<c>one</c>) e outro para as demais (<c>other</c>).</summary>
    private sealed class TranslationConverter : JsonConverter<Translation>
    {
        public override bool HandleNull => true;

        public override Translation Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType is JsonTokenType.String or JsonTokenType.Null) return new Translation(null, reader.GetString() ?? "");
            var forms = JsonSerializer.Deserialize<Dictionary<string, string?>>(ref reader, options)!;
            var one = forms.GetValueOrDefault("one");
            return forms.TryGetValue("other", out var other) ? new Translation(Filled(one), other ?? "") : throw new JsonTextException(Message.Of($"the pair with \"{one}\" has no \"other\"."));
        }

        public override void Write(Utf8JsonWriter writer, Translation value, JsonSerializerOptions options) => throw new NotSupportedException();
    }
}

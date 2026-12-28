using System.Globalization;

namespace SbModKit.Core.Localization;

/// <summary>Um idioma em que o SBModKit escreve: as traduções e o jeito de escrever datas e números.</summary>
public sealed class Language
{
    private readonly IReadOnlyDictionary<string, Translation> _texts;

    internal Language(string code, string name, string gameTexts, string shortDate, string decimalSeparator, IReadOnlyDictionary<string, Translation> texts)
    {
        Code = code;
        Name = name;
        GameTexts = gameTexts;
        _texts = texts;
        // O programa roda sem as culturas do sistema (InvariantGlobalization): o que muda de um idioma para outro é dito aqui.
        Culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        Culture.DateTimeFormat.ShortDatePattern = shortDate;
        Culture.NumberFormat.NumberDecimalSeparator = decimalSeparator;
    }

    /// <summary>O idioma em que os textos estão escritos no código. Por isso ele não tem arquivo, e nada falta nele.</summary>
    public static Language English { get; } = new("en", "English", "en", "yyyy-MM-dd", ".", new Dictionary<string, Translation>());

    /// <summary>
    /// O idioma em uso. Trocá-lo vale para os textos pedidos dali em diante. Por isso um texto não pode ficar num campo estático:
    /// ele seria sempre o do idioma do começo.
    /// </summary>
    public static Language Current { get; set; } = English;

    /// <summary>O código do idioma, que é o nome do arquivo dele em <c>translations/</c>: <c>pt-BR</c>.</summary>
    public string Code { get; }

    /// <summary>O nome do idioma escrito nele mesmo, para quem não lê outro se achar na lista.</summary>
    public string Name { get; }

    /// <summary>A pasta em que o jogo guarda os textos dele neste idioma.</summary>
    public string GameTexts { get; }

    /// <summary>Data curta (<c>d</c>), data e hora (<c>g</c>) e casas decimais deste idioma.</summary>
    public CultureInfo Culture { get; }

    /// <summary>Os textos que têm tradução, como estão escritos em inglês.</summary>
    internal IReadOnlyDictionary<string, Translation> Translations => _texts;

    /// <param name="text">
    /// O texto em inglês, que é o que volta se não há tradução. O que vem depois de <c>##</c> não é mostrado: só separa dois
    /// sentidos que em inglês se escrevem igual, e que em outro idioma não.
    /// </param>
    public string Translate(string text) => _texts.GetValueOrDefault(text)?.Other ?? Shown(text);

    /// <returns>A tradução para a quantidade; sem ela, o texto em inglês para a mesma quantidade.</returns>
    internal string Translate(int count, string one, string other)
    {
        // Em inglês e em português, só o 1 é singular; "0 mods" vai no plural.
        var isOne = count == 1;
        return _texts.TryGetValue(other, out var found) ? (isOne ? found.One : null) ?? found.Other : Shown(isOne ? one : other);
    }

    private static string Shown(string text) => text.IndexOf("##", StringComparison.Ordinal) is var end and >= 0 ? text[..end] : text;
}

/// <param name="One">O texto para a quantidade 1; nulo se ele não muda com a quantidade.</param>
/// <param name="Other">O texto para as outras quantidades, ou o único.</param>
internal sealed record Translation(string? One, string Other);

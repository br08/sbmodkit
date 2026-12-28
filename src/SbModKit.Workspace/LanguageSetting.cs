using SbModKit.Core;

namespace SbModKit.Workspace;

/// <summary>
/// Os idiomas que há e o que o usuário escolheu, que vale para a janela e para o <c>sbmod</c>. A ordem de precedência é a das
/// outras configurações: a variável de ambiente, o <c>settings.json</c> e, sem nenhum dos dois, o inglês.
/// </summary>
public sealed class LanguageSetting
{
    private readonly Languages _languages;
    private readonly string? _variable;
    private readonly Func<string> _settingsFile;

    /// <summary>O idioma pedido não está entre os que há; nulo se está, ou depois de o usuário escolher outro.</summary>
    private Message? _missing;

    private LanguageSetting(Languages languages, string? variable, Func<string> settingsFile)
    {
        _languages = languages;
        _variable = string.IsNullOrWhiteSpace(variable) ? null : variable.Trim();
        _settingsFile = settingsFile;
        var wanted = _variable ?? SavedIn(settingsFile);
        var found = languages.Find(wanted);
        Chosen = found ?? Language.English;
        if (wanted is null || found is not null) return;
        _missing = _variable is null
            ? Message.Of($"The language you chose, {wanted}, isn't among the ones in the translations folder, so everything is in English. Choose another one, or put its file back.")
            : Message.Of($"The variable SBMODKIT_LANGUAGE asks for the language {wanted}, which isn't among the ones in the translations folder, so everything is in English. Change the variable, or put the file of the language back.");
    }

    /// <summary>O inglês primeiro, e os outros pelo nome.</summary>
    public IReadOnlyList<Language> All => _languages.All;

    /// <summary>O idioma em que tudo deve aparecer ao abrir.</summary>
    public Language Chosen { get; }

    /// <summary>O que há de errado com as traduções ou com a escolha, para dizer ao usuário.</summary>
    public IReadOnlyList<Message> Problems => _missing is null ? _languages.Problems : [.. _languages.Problems, _missing];

    public static LanguageSetting Load() => Load(Languages.Load(), Environment.GetEnvironmentVariable("SBMODKIT_LANGUAGE"), () => WorkspaceOptions.SettingsPath);

    /// <param name="variable">O que há em <c>SBMODKIT_LANGUAGE</c>.</param>
    internal static LanguageSetting Load(Languages languages, string? variable, Func<string> settingsFile) => new(languages, variable, settingsFile);

    /// <inheritdoc cref="Languages.Find"/>
    public Language? Find(string code) => _languages.Find(code);

    /// <summary>Guarda a escolha para as próximas vezes, sem mexer nas outras configurações.</summary>
    /// <returns>Um aviso, se a variável de ambiente pede outro idioma, que é o que vale da próxima vez; nulo se não.</returns>
    public Message? Save(Language language)
    {
        _missing = null;
        WorkspaceOptions.Save(_settingsFile(), o => o with { Language = language.Code });
        return _variable is null || language.Code.Equals(_variable, StringComparison.OrdinalIgnoreCase)
            ? null
            : Message.Of($"The choice was saved, but the variable SBMODKIT_LANGUAGE asks for {_variable} and comes first the next time. Remove the variable for the choice to count.");
    }

    private static string? SavedIn(Func<string> settingsFile)
    {
        try
        {
            return WorkspaceOptions.ReadSettings(settingsFile())?.Language is { } code && !string.IsNullOrWhiteSpace(code) ? code.Trim() : null;
        }
        catch (Exception e) when (e.IsForUser())
        {
            // Quem abre o jogo lê o mesmo arquivo e diz o que há com ele.
            return null;
        }
    }
}

using SbModKit.Core.Domain;

namespace SbModKit.App.ViewModels;

/// <summary>Uma configuração de um script na tela: <c>Temperature = 7500</c> e o comentário do autor.</summary>
/// <param name="Caps">O atalho que ela define, como teclas; vazio se ela não é uma tecla.</param>
public sealed record ScriptSettingItem(string Text, string? Comment, IReadOnlyList<string> Caps)
{
    public bool HasComment => Comment is not null;
}

/// <summary>Um arquivo de configuração de um script, com as configurações dele.</summary>
public sealed record ScriptFileItem(string File, string Count, IReadOnlyList<ScriptSettingItem> Settings)
{
    public static IReadOnlyList<ScriptFileItem> Of(ScriptConfig? config) => config is null ? [] :
    [
        .. config.Settings.GroupBy(s => s.File).Select(g => new ScriptFileItem(
            g.Key,
            Plural(g.Count(), "{0} setting", "{0} settings"),
            [.. g.Select(s => new ScriptSettingItem((s.Section is null ? "" : $"[{s.Section}] ") + s.Text, s.Comment, CapsOf(config, s)))])),
    ];

    // Pela linha: num .ini, duas seções podem ter o mesmo nome.
    private static IReadOnlyList<string> CapsOf(ScriptConfig config, ScriptSetting setting) =>
        config.KnownKeys.FirstOrDefault(k => k.Setting == setting.Name && k.File == setting.File && k.Line == setting.Line) is { } key ? KeyboardViewModel.CapsOf(key) : [];

    /// <summary>Todas as configurações em texto, uma por linha, com o arquivo antes.</summary>
    public static string TextOf(ScriptConfig config) =>
        string.Join('\n', config.Settings.Select(s => $"{s.File}  ·  {(s.Section is null ? "" : $"[{s.Section}] ")}{s.Text}"));
}

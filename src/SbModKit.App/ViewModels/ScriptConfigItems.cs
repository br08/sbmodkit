using SbModKit.Core.Domain;

namespace SbModKit.App.ViewModels;

/// <summary>Uma configuração de um script na tela: <c>Temperature = 7500</c> e o comentário do autor.</summary>
public sealed record ScriptSettingItem(string Text, string? Comment)
{
    public bool HasComment => Comment is not null;
}

/// <summary>Um arquivo de configuração de um script, com as configurações dele.</summary>
public sealed record ScriptFileItem(string Header, IReadOnlyList<ScriptSettingItem> Settings)
{
    public static IReadOnlyList<ScriptFileItem> Of(ScriptConfig? config) => config is null ? [] :
    [
        .. config.Settings.GroupBy(s => s.File).Select(g => new ScriptFileItem(
            $"{g.Key} · {Counted.Of(g.Count(), "configuração", "configurações")}",
            [.. g.Select(s => new ScriptSettingItem((s.Section is null ? "" : $"[{s.Section}] ") + s.Text, s.Comment))])),
    ];

    /// <summary>Todas as configurações em texto, uma por linha, com o arquivo antes.</summary>
    public static string TextOf(ScriptConfig config) =>
        string.Join('\n', config.Settings.Select(s => $"{s.File}  ·  {(s.Section is null ? "" : $"[{s.Section}] ")}{s.Text}"));
}

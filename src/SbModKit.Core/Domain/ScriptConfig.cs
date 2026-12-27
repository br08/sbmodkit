using System.Text.Json.Serialization;

namespace SbModKit.Core.Domain;

/// <summary>Uma configuração que o autor de um mod do UE4SS deixa o jogador mudar.</summary>
/// <param name="File">O arquivo, a partir da pasta do mod, com <c>/</c>.</param>
/// <param name="Line">A linha, contada a partir de 1.</param>
/// <param name="Name">
/// Como está escrita no arquivo, com os níveis separados por ponto: <c>Config.KeyforUI</c>, <c>MENU.KEY</c>. Num INI, sem
/// a seção.
/// </param>
/// <param name="Value">
/// Como está escrito: <c>"red"</c>, <c>44</c>, <c>Key.F10</c>, <c>{ "Character" }</c>. Nulo se só dá para saber rodando o
/// script, como numa conta.
/// </param>
/// <param name="Comment">O comentário do autor junto dela; nulo se não há.</param>
/// <param name="Section">A seção do INI; nula nos outros formatos.</param>
public sealed record ScriptSetting(string File, int Line, string Name, string? Value, string? Comment = null, string? Section = null)
{
    /// <summary>Identifica a configuração no mod, para comparar duas versões dele.</summary>
    [JsonIgnore]
    public string Key => $"{File}|{Section}|{Name}".ToUpperInvariant();

    /// <summary><c>Temperature = 7500</c>.</summary>
    [JsonIgnore]
    public string Text => $"{Name} = {Value ?? ScriptText.Unknown}";
}

/// <summary>Uma tecla que um mod do UE4SS usa.</summary>
/// <param name="Key">O nome dela no UE4SS, como <c>F9</c> ou <c>PAGE_UP</c>; nulo se o script a escolhe ao rodar.</param>
/// <param name="Modifiers">Os modificadores, entre <c>CONTROL</c>, <c>SHIFT</c> e <c>ALT</c>, nessa ordem.</param>
/// <param name="File">O arquivo de onde ela veio, a partir da pasta do mod.</param>
/// <param name="Setting">A configuração que a define; nula se ela está escrita direto no código.</param>
public sealed record ScriptKey(string? Key, IReadOnlyList<string> Modifiers, string File, int Line, string? Setting = null)
{
    /// <summary>O script escolhe a tecla ao rodar, e não dá para saber qual é sem rodá-lo.</summary>
    [JsonIgnore]
    public bool IsRuntime => Key is null;

    /// <summary>"Ctrl+Num 6"; para uma escolhida ao rodar, diz isso.</summary>
    [JsonIgnore]
    public string Text => Key is null ? "uma tecla que o script escolhe ao rodar" : KeyNames.Describe(Key, Modifiers);

    /// <summary>A mesma tecla com os mesmos modificadores. Duas escolhidas ao rodar nunca são a mesma.</summary>
    public bool IsSameAs(ScriptKey other) => Key is not null && Key == other.Key && Modifiers.SequenceEqual(other.Modifiers);

    /// <summary>Agrupa as teclas iguais.</summary>
    [JsonIgnore]
    public string Identity => Key is null ? $"?{File}:{Line}" : $"{string.Join('+', Modifiers)}+{Key}";
}

/// <summary>O que se leu da configuração de um mod do UE4SS, sem executar nenhum script.</summary>
/// <param name="CodeFingerprint">
/// Impressão digital dos arquivos do mod sem as configurações. Se é a mesma em duas versões do mod, elas só diferem na
/// configuração.
/// </param>
public sealed record ScriptConfig(IReadOnlyList<ScriptSetting> Settings, IReadOnlyList<ScriptKey> Keys, string CodeFingerprint)
{
    /// <summary>Os arquivos de onde saíram as configurações, na ordem em que aparecem.</summary>
    [JsonIgnore]
    public IReadOnlyList<string> Files => [.. Settings.Select(s => s.File).Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>As teclas que dá para saber sem rodar o script.</summary>
    [JsonIgnore]
    public IReadOnlyList<ScriptKey> KnownKeys => [.. Keys.Where(k => !k.IsRuntime)];

    /// <summary>
    /// O que muda de <paramref name="installed"/> para esta, se só a configuração difere; nulo se algum outro arquivo é
    /// diferente.
    /// </summary>
    public IReadOnlyList<SettingChange>? ChangesFrom(ScriptConfig installed)
    {
        if (CodeFingerprint != installed.CodeFingerprint) return null;
        var mine = Settings.GroupBy(s => s.Key).ToDictionary(g => g.Key, g => g.Last());
        var theirs = installed.Settings.Select(s => s.Key).ToHashSet();
        var changes = new List<SettingChange>();
        foreach (var setting in installed.Settings.DistinctBy(s => s.Key))
        {
            if (!mine.TryGetValue(setting.Key, out var downloaded)) changes.Add(new SettingChange(setting, setting.Value, null, SettingChangeKind.OnlyInstalled));
            else if (downloaded.Value != setting.Value) changes.Add(new SettingChange(setting, setting.Value, downloaded.Value, SettingChangeKind.Changed));
        }
        changes.AddRange(Settings.DistinctBy(s => s.Key).Where(s => !theirs.Contains(s.Key)).Select(s => new SettingChange(s, null, s.Value, SettingChangeKind.OnlyDownloaded)));
        return changes;
    }
}

public enum SettingChangeKind
{
    /// <summary>Os dois têm a configuração, com valores diferentes.</summary>
    Changed,
    /// <summary>Só o instalado tem a configuração.</summary>
    OnlyInstalled,
    /// <summary>Só o baixado tem a configuração.</summary>
    OnlyDownloaded,
}

/// <summary>Uma configuração com outro valor no mod instalado e no baixado.</summary>
/// <param name="Installed">O valor no instalado; nulo se ele não a tem ou se só dá para saber rodando o script.</param>
/// <param name="Downloaded">O valor no baixado; nulo se ele não a tem ou se só dá para saber rodando o script.</param>
public sealed record SettingChange(ScriptSetting Setting, string? Installed, string? Downloaded, SettingChangeKind Kind)
{
    /// <summary>"Temperature: 7500 no instalado, 6500 no download".</summary>
    [JsonIgnore]
    public string Text => Kind switch
    {
        SettingChangeKind.OnlyDownloaded => $"{Setting.Name}: só no download, com {Downloaded ?? ScriptText.Unknown}",
        SettingChangeKind.OnlyInstalled => $"{Setting.Name}: só no instalado, com {Installed ?? ScriptText.Unknown}",
        _ => $"{Setting.Name}: {Installed ?? ScriptText.Unknown} no instalado, {Downloaded ?? ScriptText.Unknown} no download",
    };
}

/// <summary>Uma tecla que mais de um mod usa.</summary>
public sealed record KeyClash(ScriptKey Key, IReadOnlyList<ModPackage> Mods);

/// <summary>Uma tecla que um mod baixado usa e um mod ligado também.</summary>
public sealed record SharedKey(ScriptKey Key, ModPackage Mod);

/// <summary>As frases sobre a configuração dos scripts que a linha de comando e a janela dizem igual.</summary>
public static class ScriptText
{
    /// <summary>O valor de uma configuração que só se conhece rodando o script.</summary>
    public const string Unknown = "(só dá para saber rodando o script)";

    /// <summary>"13 configurações em CharacterLight.cfg"; vazio se não há nenhuma.</summary>
    public static string SummaryOf(ScriptConfig config)
    {
        if (config.Settings.Count == 0) return "";
        var files = config.Files;
        var where = files.Count <= 2 ? string.Join(" e ", files) : $"{files.Count} arquivos";
        return $"{(config.Settings.Count == 1 ? "1 configuração" : $"{config.Settings.Count} configurações")} em {where}";
    }

    /// <summary>"F9, Page Up e Ctrl+Num 6"; com as escolhidas ao rodar no fim.</summary>
    public static string KeysOf(ScriptConfig config)
    {
        var known = config.KnownKeys.DistinctBy(k => k.Identity).Select(k => k.Text).ToList();
        if (config.Keys.Any(k => k.IsRuntime)) known.Add(known.Count == 0 ? "teclas que o script escolhe ao rodar" : "outras que o script escolhe ao rodar");
        return known.Count <= 1 ? string.Concat(known) : $"{string.Join(", ", known.Take(known.Count - 1))} e {known[^1]}";
    }

    /// <summary>"F9 também é usada pelo CharacterLightControl, que está ligado".</summary>
    public static string SharedOf(SharedKey shared) => $"{shared.Key.Text} também é usada pelo {shared.Mod.Label}, que está ligado";

    /// <summary>"só a configuração muda: Enabled, Temperature e AnglePitch".</summary>
    public static string ChangesOf(IReadOnlyList<SettingChange> changes)
    {
        if (changes.Count == 0) return "só os comentários ou o formato da configuração mudam";
        var names = changes.Select(c => c.Setting.Name).ToList();
        var list = names.Count <= 1 ? string.Concat(names) : $"{string.Join(", ", names.Take(names.Count - 1))} e {names[^1]}";
        return $"só a configuração muda, em {(changes.Count == 1 ? "1 valor" : $"{changes.Count} valores")}: {list}";
    }
}

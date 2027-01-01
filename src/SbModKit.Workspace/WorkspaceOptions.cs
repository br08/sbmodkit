using System.Text.Json;
using System.Text.Json.Serialization;
using SbModKit.Core;
using SbModKit.Install;

namespace SbModKit.Workspace;

/// <summary>
/// Pastas usadas pelo programa. A ordem de precedência é: opção da linha de comando, variável de
/// ambiente, <c>settings.json</c> do usuário e, por último, detecção automática.
/// </summary>
public sealed record WorkspaceOptions
{
    public string? Game { get; init; }

    public string? Tools { get; init; }

    /// <summary>Cache local: vanilla extraído, índice e diffs. Nada daqui é distribuído.</summary>
    public string? Cache { get; init; }

    /// <summary>Onde os pacotes gerados são gravados.</summary>
    public string? Output { get; init; }

    /// <summary>Pasta de saída se nenhuma foi configurada. Na linha de comando é <c>out</c>, na pasta atual.</summary>
    [JsonIgnore]
    public string? DefaultOutput { get; init; }

    /// <summary>Pasta dos arquivos baixados: o programa mostra o que há neles e descobre por eles a data de cada mod. Só a lê.</summary>
    public string? Downloads { get; init; }

    /// <summary>
    /// Buscar no Nexus o nome dos mods baixados. Falso para o programa nunca usar a internet: aí valem os nomes que já estão
    /// no cache e, para os outros mods, os dos arquivos.
    /// </summary>
    public bool? Nexus { get; init; }

    /// <summary>Como a interface desativa os mods que saem numa instalação: a última escolha do usuário.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<DisableMethod>))]
    public DisableMethod? DisableMethod { get; init; }

    /// <summary>O código do idioma da janela e da linha de comando, como <c>pt-BR</c>: veja <see cref="LanguageSetting"/>.</summary>
    public string? Language { get; init; }

    /// <summary>O arquivo que a janela abre para iniciar o jogo, se o usuário escolheu um; sem ele, vale o <c>SB.exe</c> da pasta do jogo.</summary>
    public string? Launcher { get; init; }

    /// <summary>A última escolha guardada; sem ela, o padrão.</summary>
    public static DisableMethod SavedDisableMethod => ReadSettings()?.DisableMethod ?? Install.DisableMethod.Move;

    /// <summary>No WSL, o arquivo é o do Windows: veja <see cref="UserFolder"/>.</summary>
    public static string SettingsPath => Path.Combine(UserFolder.Location, "settings.json");

    /// <summary>
    /// Onde ficam os registros das instalações, ao lado do <c>settings.json</c>. Nunca na pasta do jogo: <c>~mods_disabled</c>
    /// é só para mods desativados.
    /// </summary>
    public static string RecordsFolder => Path.Combine(UserFolder.Location, "instalacoes");

    /// <summary>Onde ficam os perfis de mods, ao lado do <c>settings.json</c>.</summary>
    public static string ProfilesFolder => Path.Combine(UserFolder.Location, "perfis");

    /// <summary>
    /// Onde ficam os nomes que o usuário deu a mods e pacotes; nulo para o lugar de sempre, ao lado do <c>settings.json</c>.
    /// Não ficam no cache, que pode ser apagado sem perder nada que não dê para refazer.
    /// </summary>
    [JsonIgnore]
    public string? NamesFile { get; init; }

    public WorkspaceOptions Resolve()
    {
        var file = ReadSettings();
        return new WorkspaceOptions
        {
            Game = Pick(Game, "SBMODKIT_GAME", file?.Game),
            Tools = Pick(Tools, "SBMODKIT_TOOLS", file?.Tools),
            Cache = Pick(Cache, "SBMODKIT_CACHE", file?.Cache),
            Output = Pick(Output, "SBMODKIT_OUT", file?.Output) ?? DefaultOutput,
            Downloads = Pick(Downloads, "SBMODKIT_DOWNLOADS", file?.Downloads),
            Nexus = Nexus ?? (Environment.GetEnvironmentVariable("SBMODKIT_NEXUS")?.Trim() == "0" ? false : (bool?)null) ?? file?.Nexus,
            NamesFile = NamesFile ?? Path.Combine(UserFolder.Location, "nomes.json"),
        };
    }

    /// <summary>Guarda a pasta do jogo escolhida pelo usuário, sem mexer nas outras configurações.</summary>
    public static void SaveGame(string folder) => Save(o => o with { Game = HostPath.ForRecord(folder) });

    /// <summary>
    /// Guarda a pasta dos pacotes gerados, sem mexer nas outras configurações. A linha de comando também a usa, se não
    /// receber --out-dir nem SBMODKIT_OUT.
    /// </summary>
    public static void SaveOutput(string folder) => Save(o => o with { Output = HostPath.ForRecord(folder) });

    /// <summary>Guarda a pasta dos arquivos baixados, sem mexer nas outras configurações. A linha de comando também a usa.</summary>
    public static void SaveDownloads(string folder) => Save(o => o with { Downloads = HostPath.ForRecord(folder) });

    /// <summary>Guarda como desativar os mods que saem, sem mexer nas outras configurações.</summary>
    public static void SaveDisableMethod(DisableMethod method) => Save(o => o with { DisableMethod = method });

    /// <summary>O que o usuário escolheu para iniciar o jogo; nulo se ele não escolheu nada.</summary>
    public static string? SavedLauncher => ReadLauncher(SettingsPath);

    /// <summary>Guarda o que inicia o jogo, sem mexer nas outras configurações; nulo para voltar ao da pasta do jogo.</summary>
    public static void SaveLauncher(string? file) => SaveLauncher(SettingsPath, file);

    internal static string? ReadLauncher(string path) => ReadSettings(path)?.Launcher is { } file && !string.IsNullOrWhiteSpace(file) ? HostPath.FromRecord(file) : null;

    internal static void SaveLauncher(string path, string? file) => Save(path, o => o with { Launcher = file is null ? null : HostPath.ForRecord(file) });

    private static void Save(Func<WorkspaceOptions, WorkspaceOptions> change) => Save(SettingsPath, change);

    internal static void Save(string path, Func<WorkspaceOptions, WorkspaceOptions> change)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(change(ReadSettings(path) ?? new WorkspaceOptions()), new JsonSerializerOptions(JsonSerializerOptions.Web) { WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull }));
    }

    private static string? Pick(string? option, string variable, string? setting)
    {
        var value = new[] { option, Environment.GetEnvironmentVariable(variable), setting }.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
        return value is null ? null : HostPath.FromUser(value);
    }

    private static WorkspaceOptions? ReadSettings() => ReadSettings(SettingsPath);

    /// <returns>Nulo se o arquivo não existe.</returns>
    internal static WorkspaceOptions? ReadSettings(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            return JsonSerializer.Deserialize<WorkspaceOptions>(File.ReadAllText(path), JsonSerializerOptions.Web);
        }
        catch (JsonException e)
        {
            throw new WorkspaceException(Tr($"{path} isn't valid JSON: {e.Message}"));
        }
    }
}

/// <summary>Problema de configuração que o usuário consegue resolver; a mensagem vai direto para a tela.</summary>
public sealed class WorkspaceException(string message) : Exception(message);

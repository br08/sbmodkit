using System.Text.Json;
using System.Text.Json.Serialization;
using SbModKit.Toolchain;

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

    /// <summary>Pasta dos arquivos baixados, usada para descobrir a data de cada mod.</summary>
    public string? Downloads { get; init; }

    public static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify), "SbModKit", "settings.json");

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
        };
    }

    /// <summary>Guarda a pasta do jogo escolhida pelo usuário, sem mexer nas outras configurações.</summary>
    public static void SaveGame(string folder)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize((ReadSettings() ?? new WorkspaceOptions()) with { Game = folder }, new JsonSerializerOptions(JsonSerializerOptions.Web) { WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull }));
    }

    private static string? Pick(string? option, string variable, string? setting)
    {
        var value = new[] { option, Environment.GetEnvironmentVariable(variable), setting }.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
        return value is null ? null : HostPath.FromUser(value);
    }

    private static WorkspaceOptions? ReadSettings()
    {
        if (!File.Exists(SettingsPath)) return null;
        try
        {
            return JsonSerializer.Deserialize<WorkspaceOptions>(File.ReadAllText(SettingsPath), JsonSerializerOptions.Web);
        }
        catch (JsonException e)
        {
            throw new WorkspaceException($"{SettingsPath} não é um JSON válido: {e.Message}");
        }
    }
}

/// <summary>Problema de configuração que o usuário consegue resolver; a mensagem vai direto para a tela.</summary>
public sealed class WorkspaceException(string message) : Exception(message);

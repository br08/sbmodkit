using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SbModKit.Install;

/// <summary>
/// Registro de uma instalação, guardado em <c>~mods_disabled</c> junto dos mods que ela tirou. É com ele que
/// ela pode ser desfeita.
/// </summary>
public sealed record InstallRecord
{
    public const string FileSuffix = ".sbmodkit.json";

    private const int CurrentFormat = 1;

    private static readonly JsonSerializerOptions Options = new(JsonSerializerOptions.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public int Format { get; init; } = CurrentFormat;

    public required string Package { get; init; }

    public required DateTimeOffset StartedAt { get; init; }

    /// <summary>Nulo se a instalação foi interrompida.</summary>
    public DateTimeOffset? FinishedAt { get; init; }

    /// <summary>Preenchido quando a instalação foi desfeita.</summary>
    public DateTimeOffset? UndoneAt { get; init; }

    public required IReadOnlyList<string> Disabled { get; init; }

    public required IReadOnlyList<InstallStep> Steps { get; init; }

    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this, Options));

    /// <exception cref="InstallException">O arquivo não é um registro de instalação.</exception>
    public static InstallRecord Load(string path)
    {
        try
        {
            var record = JsonSerializer.Deserialize<InstallRecord>(File.ReadAllText(path), Options);
            return record is { Format: CurrentFormat } ? record : throw new InstallException($"{path} não é um registro de instalação que esta versão entenda.");
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            throw new InstallException($"Não consegui ler o registro de instalação {path}: {e.Message}", e);
        }
    }
}

using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using SbModKit.Core;

namespace SbModKit.Install;

/// <summary>
/// Registro de uma instalação, guardado na pasta de registros do programa, fora da pasta do jogo, qualquer que seja o
/// <see cref="DisableMethod"/>. É com ele que ela pode ser desfeita. Os das versões anteriores ficavam em
/// <c>~mods_disabled</c>, e continuam sendo lidos de lá.
/// </summary>
public sealed record InstallRecord
{
    public const string FileSuffix = ".sbmodkit.json";

    /// <summary>
    /// 2: método de desativação, passos de zip e hash nas cópias. 3: passos que apagam a versão anterior do pacote e que
    /// a copiam para a pasta do usuário. Os de formato 1 e 2 continuam sendo lidos.
    /// </summary>
    private const int CurrentFormat = 3;

    internal static readonly JsonSerializerOptions Options = new(JsonSerializerOptions.Web)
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

    /// <summary>
    /// O arquivo baixado de onde vieram os mods; nulo na instalação de um pacote gerado pelo programa. As cópias foram feitas
    /// de arquivos extraídos para o cache, que não ficam lá.
    /// </summary>
    public string? Archive { get; init; }

    public string? ArchiveSha256 { get; init; }

    public required IReadOnlyList<string> Disabled { get; init; }

    public required IReadOnlyList<InstallStep> Steps { get; init; }

    /// <summary>
    /// O que desfazer a instalação fez, para saber depois que cópias foram guardadas. Nulo se ela não foi desfeita, se
    /// falhou e voltou atrás sozinha, ou se foi desfeita antes de isto ser anotado.
    /// </summary>
    public IReadOnlyList<InstallStep>? UndoSteps { get; init; }

    /// <summary>Como os mods saíram. Os registros de formato 1 não dizem, e neles tudo foi para <c>~mods_disabled</c>.</summary>
    public DisableMethod Method { get; init; } = DisableMethod.Move;

    /// <summary>
    /// As pastas que não existiam quando a instalação começou e que os passos dela criam. Ao desfazer, saem as que
    /// ficarem vazias. Os registros feitos antes desta lista não a têm, e com eles nenhuma pasta sai.
    /// </summary>
    public IReadOnlyList<string>? CreatedFolders { get; init; }

    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(WithPaths(HostPath.ForRecord), Options));

    /// <exception cref="InstallException">O arquivo não é um registro de instalação.</exception>
    public static InstallRecord Load(string path)
    {
        try
        {
            var record = JsonSerializer.Deserialize<InstallRecord>(File.ReadAllText(path), Options);
            return record is { Format: >= 1 and <= CurrentFormat } ? record.WithPaths(HostPath.FromRecord) : throw new InstallException(Tr($"{path} isn't an installation record that this version understands."));
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            throw new InstallException(Tr($"Couldn't read the installation record {path}: {e.Message}"), e);
        }
    }

    /// <summary>Os registros guardam os caminhos do Windows: os feitos no WSL valem na janela do programa, e os dela no WSL.</summary>
    private InstallRecord WithPaths(Func<string, string> translate) => this with
    {
        Archive = Archive is null ? null : translate(Archive),
        Steps = [.. Steps.Select(s => s.WithPaths(translate))],
        UndoSteps = UndoSteps is null ? null : [.. UndoSteps.Select(s => s.WithPaths(translate))],
        CreatedFolders = CreatedFolders is null ? null : [.. CreatedFolders.Select(translate)],
    };
}

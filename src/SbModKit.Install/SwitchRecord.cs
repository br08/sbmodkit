using System.Text.Json;
using System.Text.Json.Serialization;
using SbModKit.Core;

namespace SbModKit.Install;

/// <summary>
/// Registro de uma troca de perfil, ao lado dos das instalações. É gravado antes do primeiro passo: se a energia cair no
/// meio, é ele que diz o que desfazer. O nome termina de outro jeito, e as versões do programa que não conhecem os perfis
/// não tentam lê-lo.
/// </summary>
public sealed record SwitchRecord
{
    public const string FileSuffix = ".sbmodkit-troca.json";

    private const int CurrentFormat = 1;

    public int Format { get; init; } = CurrentFormat;

    /// <summary>O perfil que passou a valer. Vazio se o usuário só ligou ou desligou mods, ou se só mudaram as pastas deles.</summary>
    public required string Profile { get; init; }

    /// <summary>Ligou e desligou mods avulsos, sem um perfil.</summary>
    [JsonIgnore]
    public bool IsToggle => Profile.Length == 0 && !IsFolders;

    /// <summary>Só mudou o nome das pastas dos mods.</summary>
    public bool IsFolders { get; init; }

    /// <summary>A mudança de nome que pediu a da pasta; nula se não foi uma.</summary>
    public NameChange? Rename { get; init; }

    /// <summary>O que foi feito, para começar uma frase no meio: "a troca para o perfil X".</summary>
    internal string Subject => IsFolders ? Tr("the change to the folder names") : IsToggle ? Tr("the change to the active mods") : Tr($"the switch to the profile {Profile}");

    public required DateTimeOffset StartedAt { get; init; }

    /// <summary>Nulo se a troca foi interrompida.</summary>
    public DateTimeOffset? FinishedAt { get; init; }

    public DateTimeOffset? UndoneAt { get; init; }

    public required IReadOnlyList<InstallStep> Steps { get; init; }

    public required IReadOnlyList<SwitchedMod> Mods { get; init; }

    /// <summary>Os mods que ela copiou de arquivos baixados, porque faltavam. Ao desfazer, eles saem do jogo.</summary>
    public IReadOnlyList<SwitchedDownload> Downloads { get; init; } = [];

    /// <summary>As pastas que não existiam antes dela; ao desfazer, saem as que ficarem vazias.</summary>
    public IReadOnlyList<string> CreatedFolders { get; init; } = [];

    /// <summary>Por um arquivo temporário: uma queda de energia no meio da gravação deixaria um registro que ninguém lê.</summary>
    public void Save(string path)
    {
        var temp = path + Installer.TempSuffix;
        File.WriteAllText(temp, JsonSerializer.Serialize(WithPaths(HostPath.ForRecord), InstallRecord.Options));
        File.Move(temp, path, overwrite: true);
    }

    /// <exception cref="InstallException">O arquivo não é um registro de troca.</exception>
    public static SwitchRecord Load(string path)
    {
        try
        {
            var record = JsonSerializer.Deserialize<SwitchRecord>(File.ReadAllText(path), InstallRecord.Options);
            return record is { Format: CurrentFormat } ? record.WithPaths(HostPath.FromRecord) : throw new InstallException(Tr($"{path} isn't a profile switch record that this version understands."));
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            throw new InstallException(Tr($"Couldn't read the profile switch record {path}: {e.Message}"), e);
        }
    }

    /// <summary>Como em <see cref="InstallRecord"/>: os caminhos guardados são os do Windows.</summary>
    private SwitchRecord WithPaths(Func<string, string> translate) => this with
    {
        Steps = [.. Steps.Select(s => s.WithPaths(translate))],
        CreatedFolders = [.. CreatedFolders.Select(translate)],
        Downloads = [.. Downloads.Select(d => d with { Archive = translate(d.Archive) })],
    };
}

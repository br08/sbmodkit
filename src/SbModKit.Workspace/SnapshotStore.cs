using System.Text.Json;
using SbModKit.Core.Domain;

namespace SbModKit.Workspace;

/// <summary>
/// Uma pasta por build do jogo. Os snapshots antigos são guardados: depois de uma atualização, são
/// eles que dizem o que num mod é só tabela velha (§5).
/// </summary>
public sealed class SnapshotStore(string rootDirectory)
{
    private const string BuildFile = "build.json";

    public string DirectoryOf(GameBuild build) => Path.Combine(rootDirectory, build.ShortId);

    /// <summary>Anota de que build é a pasta, para reconhecê-la mesmo sem o banco do cache.</summary>
    public void Register(GameBuild build)
    {
        var file = Path.Combine(DirectoryOf(build), BuildFile);
        if (File.Exists(file)) return;
        Directory.CreateDirectory(DirectoryOf(build));
        File.WriteAllText(file, JsonSerializer.Serialize(build));
    }
}

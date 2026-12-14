using System.Text.Json;
using SbModKit.Core.Domain;

namespace SbModKit.Workspace;

/// <summary>Assets guardados de uma versão do jogo.</summary>
/// <param name="LegacyRoot">Raiz da árvore <c>SB/Content/…</c>.</param>
public sealed record GameSnapshot(GameBuild Build, string LegacyRoot)
{
    /// <summary>Caminho local de um asset desta versão; nulo se ele não foi guardado.</summary>
    /// <param name="filePath"><c>SB/Content/…/X.uasset</c>.</param>
    public string? Find(string filePath) => Path.Combine(LegacyRoot, filePath.Replace('/', Path.DirectorySeparatorChar)) is var file && File.Exists(file) ? file : null;
}

/// <summary>
/// Uma pasta por build do jogo. Os snapshots antigos são guardados: depois de uma atualização, são
/// eles que dizem o que num mod é só tabela velha (§5).
/// </summary>
public sealed class SnapshotStore(string rootDirectory)
{
    private const string BuildFile = "build.json";

    public string DirectoryOf(GameBuild build) => Path.Combine(rootDirectory, build.ShortId);

    /// <summary>Anota de que build é a pasta, para reconhecê-la mesmo sem o banco do cache.</summary>
    /// <returns>Verdadeiro se este build ainda não tinha sido visto.</returns>
    public bool Register(GameBuild build)
    {
        var file = Path.Combine(DirectoryOf(build), BuildFile);
        if (File.Exists(file)) return false;
        Directory.CreateDirectory(DirectoryOf(build));
        File.WriteAllText(file, JsonSerializer.Serialize(build));
        return true;
    }

    /// <summary>Versões anteriores à dada, da mais nova para a mais antiga.</summary>
    public IReadOnlyList<GameSnapshot> Before(GameBuild build)
    {
        if (!Directory.Exists(rootDirectory)) return [];
        var found = new List<GameSnapshot>();
        foreach (var directory in Directory.EnumerateDirectories(rootDirectory))
        {
            if (Read(Path.Combine(directory, BuildFile)) is { } other && other.Id != build.Id && other.CompiledAt < build.CompiledAt) found.Add(new GameSnapshot(other, Path.Combine(directory, "legacy")));
        }
        return [.. found.OrderByDescending(s => s.Build.CompiledAt)];
    }

    private static GameBuild? Read(string file)
    {
        try
        {
            return File.Exists(file) ? JsonSerializer.Deserialize<GameBuild>(File.ReadAllText(file)) : null;
        }
        catch (JsonException)
        {
            // Pasta estranha ou arquivo cortado: é como se o snapshot não existisse.
            return null;
        }
    }
}

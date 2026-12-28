using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SbModKit.Toolchain;

/// <summary>Erro de ferramenta externa: binário ausente, hash diferente, saída inesperada.</summary>
public sealed class ToolchainException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Ferramentas de terceiros com versão fixada em <c>tools/versions.json</c>. Um binário com hash
/// diferente do registrado não é usado: trocar de versão é uma decisão explícita.
/// </summary>
public sealed class ToolSet
{
    public const string ManifestName = "versions.json";

    private ToolSet(string directory, IReadOnlyDictionary<string, ToolEntry> entries)
    {
        Directory = directory;
        Entries = entries;
    }

    public string Directory { get; }

    /// <summary>Entradas do manifesto: vão para o manifesto de cada pacote gerado.</summary>
    public IReadOnlyDictionary<string, ToolEntry> Entries { get; }

    public string Retoc => PathOf("retoc");

    public string Repak => PathOf("repak");

    public string Usmap => PathOf("usmap");

    public string PathOf(string name) => Entries.TryGetValue(name, out var entry)
        ? Path.Combine(Directory, entry.File)
        : throw new ToolchainException(Tr($"\"{name}\" isn't in {Path.Combine(Directory, ManifestName)}."));

    public static ToolSet Load(string directory)
    {
        var manifestPath = Path.Combine(directory, ManifestName);
        if (!File.Exists(manifestPath)) throw new ToolchainException(Tr($"Couldn't find {manifestPath}."));

        var manifest = JsonSerializer.Deserialize<ToolManifest>(File.ReadAllText(manifestPath), JsonSerializerOptions.Web)
            ?? throw new ToolchainException(Tr($"{manifestPath} is empty."));

        var problems = new List<string>();
        foreach (var (name, entry) in manifest.Tools)
        {
            var path = Path.Combine(directory, entry.File);
            if (!File.Exists(path))
            {
                problems.Add(Tr($"{entry.File} ({name} {entry.Version}) isn't in {directory}"));
                continue;
            }
            using var stream = File.OpenRead(path);
            var hash = Convert.ToHexStringLower(SHA256.HashData(stream));
            if (!hash.Equals(entry.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                problems.Add(Tr($"{entry.File} has the hash {hash[..12]}…, but {ManifestName} pins {entry.Sha256[..12]}… ({name} {entry.Version})"));
            }
        }
        if (problems.Count > 0)
        {
            throw new ToolchainException(Tr($"The tools don't match {manifestPath}:") + "\n  - " + string.Join("\n  - ", problems));
        }
        return new ToolSet(directory, manifest.Tools);
    }

    /// <summary>Procura a pasta <c>tools/</c> subindo a partir dos diretórios informados.</summary>
    public static string? FindDirectory(params IEnumerable<string> startingPoints)
    {
        foreach (var start in startingPoints)
        {
            for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, "tools");
                if (File.Exists(Path.Combine(candidate, ManifestName))) return candidate;
            }
        }
        return null;
    }

    private sealed record ToolManifest(Dictionary<string, ToolEntry> Tools);
}

public sealed record ToolEntry(
    string Version,
    string File,
    string Sha256,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Use = null);

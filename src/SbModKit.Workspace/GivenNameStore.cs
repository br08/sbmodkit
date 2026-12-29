using System.Text.Encodings.Web;
using System.Text.Json;
using SbModKit.Core.Domain;
using SbModKit.Install;

namespace SbModKit.Workspace;

/// <summary>
/// Guarda os nomes que o usuário deu a mods e pacotes: um JSON com o nome do arquivo de cada um e, ao lado, o nome dado.
/// </summary>
/// <param name="path">O arquivo, que só passa a existir quando o primeiro nome é dado.</param>
public sealed class GivenNameStore(string path)
{
    /// <summary>Mais longo que os das páginas do Nexus; além disso, as listas e as frases ficariam ilegíveis.</summary>
    public const int MaxLength = 120;

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Quando um nome foi dado ou tirado pela última vez.</summary>
    public DateTime SavedAt => File.GetLastWriteTimeUtc(path);

    /// <exception cref="WorkspaceException">O arquivo não é um JSON de nomes.</exception>
    public GivenNames Load() => new(Read());

    /// <summary>Todos os nomes, como ficariam com este. Não grava nada.</summary>
    /// <param name="file">O nome dos arquivos do mod ou do pacote, sem extensão.</param>
    /// <param name="name">Nulo para tirar o nome dado antes.</param>
    /// <exception cref="WorkspaceException">O nome é longo demais, ou o arquivo de agora não pode ser lido.</exception>
    public GivenNames With(string file, string? name) => new(Change(file, name).Names);

    /// <summary>Guarda um nome.</summary>
    /// <param name="file">O nome dos arquivos do mod ou do pacote, sem extensão.</param>
    /// <param name="name">Nulo para tirar o nome dado antes.</param>
    /// <returns>Todos os nomes, como ficaram.</returns>
    /// <exception cref="WorkspaceException">O nome é longo demais, ou o arquivo de agora não pode ser lido. Ele não é trocado.</exception>
    public GivenNames Save(string file, string? name)
    {
        var (names, changes) = Change(file, name);
        if (changes)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            // Por um arquivo temporário: uma gravação interrompida não estraga os nomes que já estavam lá.
            var temp = path + Installer.TempSuffix;
            File.WriteAllText(temp, JsonSerializer.Serialize(names, Options));
            File.Move(temp, path, overwrite: true);
        }
        return new GivenNames(names);
    }

    /// <summary>O nome numa linha só, sem espaços sobrando; nulo se não resta nada.</summary>
    public static string? Clean(string? name) =>
        string.Join(' ', (name ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) is { Length: > 0 } clean ? clean : null;

    private (SortedDictionary<string, string> Names, bool HasChanged) Change(string file, string? name)
    {
        if (name?.Length > MaxLength) throw new WorkspaceException(Tr($"The name has {name.Length} characters, and the maximum is {MaxLength}."));
        var names = Read();
        var changes = names.Remove(file, out var previous) ? previous != name : name is not null;
        if (name is not null) names[file] = name;
        return (names, changes);
    }

    private SortedDictionary<string, string> Read()
    {
        var names = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(path)) return names;
        try
        {
            // Quem edita o arquivo à mão pode deixar um nome em branco, ou o mesmo mod duas vezes.
            foreach (var (file, name) in JsonSerializer.Deserialize<Dictionary<string, string?>>(File.ReadAllText(path)) ?? [])
            {
                if (Clean(name) is { } clean) names[file] = clean;
            }
        }
        catch (JsonException e)
        {
            throw new WorkspaceException(Tr($"{path}, which keeps the names you gave to the mods, isn't valid JSON: {e.Message}"));
        }
        return names;
    }
}

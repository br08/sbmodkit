namespace SbModKit.Core.Domain;

/// <summary>
/// Como chamar, nas frases, os mods de que só se tem o ID, como os de um plano ou de um registro: pelo nome que o usuário
/// deu, pelo da página do Nexus ou, sem nenhum dos dois, pelo do arquivo.
/// </summary>
public sealed class ModNames
{
    /// <summary>Nenhum mod conhecido: todos são chamados pelo nome do arquivo.</summary>
    public static ModNames None { get; } = new([]);

    private readonly Dictionary<string, ModPackage> _byId = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ModPackage?> _byFile = new(StringComparer.OrdinalIgnoreCase);

    private readonly GivenNames _given;

    /// <param name="mods">Se dois têm o mesmo ID, vale o primeiro.</param>
    /// <param name="given">Os nomes dados pelo usuário, que valem também para um pacote que não está instalado.</param>
    public ModNames(IEnumerable<ModPackage> mods, GivenNames? given = null)
    {
        _given = given ?? GivenNames.None;
        foreach (var mod in mods)
        {
            _byId.TryAdd(mod.Id, mod);
            // Dois mods de páginas diferentes com o mesmo nome de arquivo: por ele, não se sabe qual é.
            if (!_byFile.TryAdd(mod.Name, mod) && _byFile[mod.Name]?.KnownName != mod.KnownName) _byFile[mod.Name] = null;
        }
    }

    public string Of(string id) => Find(id)?.Label ?? OfPackage(FileNameOf(id));

    /// <summary>O nome que o usuário deu ao mod ou pacote com este nome de arquivo; nulo se nenhum foi dado.</summary>
    public string? GivenTo(string file) => _given.Of(file);

    /// <summary>Como chamar um pacote gerado pelo programa: pelo nome que o usuário deu ou pelo do arquivo.</summary>
    public string OfPackage(string package) => GivenTo(package) ?? package;

    /// <summary>Os mesmos mods, com o nome que um pacote vai ter e que ainda não foi guardado.</summary>
    /// <param name="package">O nome dos arquivos dele.</param>
    public ModNames With(string package, string name)
    {
        var given = _given.With(package, name);
        return new ModNames(given.ApplyTo(_byId.Values), given);
    }

    /// <summary>Na ordem dada, com os de mesmo nome juntos: "Cabelos (Azul_P, Rosa_P)", "Traje".</summary>
    public IReadOnlyList<string> ListOf(IEnumerable<string> ids) =>
    [
        .. ids.Select(id => (Id: id, Name: Find(id)?.KnownName))
            .GroupBy(m => m.Name ?? m.Id, StringComparer.OrdinalIgnoreCase)
            .SelectMany(g => g.First().Name is { } name && g.Count() > 1
                ? [$"{name} ({string.Join(", ", g.Select(m => FileNameOf(m.Id)))})"]
                : g.Select(m => Of(m.Id))),
    ];

    /// <summary>
    /// Diz de cada mod se o nome dado pelo usuário, ou o da página, basta para saber qual é: não basta quando outro, com
    /// outro nome de arquivo, tem o mesmo, como os que vieram da mesma página.
    /// </summary>
    public static IReadOnlyList<ModPackage> Distinguish(IReadOnlyList<ModPackage> mods)
    {
        var alone = mods.Where(m => m.KnownName is not null)
            .GroupBy(m => m.KnownName!, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Select(m => m.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1)
            .Select(g => g.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. mods.Select(m => m with { IsOnlyOfName = m.KnownName is { } name && alone.Contains(name) })];
    }

    /// <summary>O ID de um mod dentro de um download, ou de um que mudou de pasta, não é o do instalado; o nome do arquivo é.</summary>
    private ModPackage? Find(string id) => _byId.GetValueOrDefault(id) ?? _byFile.GetValueOrDefault(FileNameOf(id));

    private static string FileNameOf(string id) => id[(id.LastIndexOf('/') + 1)..];
}

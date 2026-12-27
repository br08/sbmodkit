namespace SbModKit.Core.Domain;

/// <summary>
/// Como chamar, nas frases, os mods de que só se tem o ID, como os de um plano ou de um registro: pelo nome na página do
/// Nexus, se ele é conhecido, ou pelo do arquivo.
/// </summary>
public sealed class ModNames
{
    /// <summary>Nenhum mod conhecido: todos são chamados pelo nome do arquivo.</summary>
    public static ModNames None { get; } = new([]);

    private readonly Dictionary<string, ModPackage> _byId = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ModPackage?> _byFile = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="mods">Se dois têm o mesmo ID, vale o primeiro.</param>
    public ModNames(IEnumerable<ModPackage> mods)
    {
        foreach (var mod in mods)
        {
            _byId.TryAdd(mod.Id, mod);
            // Dois mods de páginas diferentes com o mesmo nome de arquivo: por ele, não se sabe qual é.
            if (!_byFile.TryAdd(mod.Name, mod) && _byFile[mod.Name]?.PageName != mod.PageName) _byFile[mod.Name] = null;
        }
    }

    public string Of(string id) => Find(id)?.Label ?? FileNameOf(id);

    /// <summary>Na ordem dada, com os da mesma página juntos: "Cabelos (Azul_P, Rosa_P)", "Traje".</summary>
    public IReadOnlyList<string> ListOf(IEnumerable<string> ids) =>
    [
        .. ids.Select(id => (Id: id, Page: Find(id)?.PageName))
            .GroupBy(m => m.Page ?? m.Id, StringComparer.OrdinalIgnoreCase)
            .SelectMany(g => g.First().Page is { } page && g.Count() > 1
                ? [$"{page} ({string.Join(", ", g.Select(m => FileNameOf(m.Id)))})"]
                : g.Select(m => Of(m.Id))),
    ];

    /// <summary>
    /// Diz de cada mod se o nome da página basta para saber qual é: não basta quando outro, com outro nome de arquivo, veio
    /// da mesma página.
    /// </summary>
    public static IReadOnlyList<ModPackage> Distinguish(IReadOnlyList<ModPackage> mods)
    {
        var alone = mods.Where(m => m.PageName is not null)
            .GroupBy(m => m.PageName!, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Select(m => m.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1)
            .Select(g => g.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. mods.Select(m => m.PageName is { } page && alone.Contains(page) ? m with { IsOnlyOfPage = true } : m)];
    }

    /// <summary>O ID de um mod dentro de um download, ou de um que mudou de pasta, não é o do instalado; o nome do arquivo é.</summary>
    private ModPackage? Find(string id) => _byId.GetValueOrDefault(id) ?? _byFile.GetValueOrDefault(FileNameOf(id));

    private static string FileNameOf(string id) => id[(id.LastIndexOf('/') + 1)..];
}

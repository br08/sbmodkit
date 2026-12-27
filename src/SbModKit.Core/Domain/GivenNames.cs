namespace SbModKit.Core.Domain;

/// <summary>Os nomes que o usuário deu a mods e pacotes, para vê-los assim no programa e na pasta de cada um. Os arquivos continuam com os deles.</summary>
/// <param name="names">O nome dado a cada um, pelo nome do arquivo: ele continua o mesmo se o mod muda de pasta ou é desligado.</param>
public sealed class GivenNames(IEnumerable<KeyValuePair<string, string>> names)
{
    public static GivenNames None { get; } = new([]);

    private readonly Dictionary<string, string> _byFile = new(names, StringComparer.OrdinalIgnoreCase);

    /// <summary>O nome dado ao mod ou pacote com este nome de arquivo; nulo se nenhum foi dado.</summary>
    public string? Of(string file) => _byFile.GetValueOrDefault(file);

    /// <summary>Os mesmos nomes e mais este, no lugar do que o mod ou pacote tinha.</summary>
    public GivenNames With(string file, string name) => new(_byFile.Where(n => !n.Key.Equals(file, StringComparison.OrdinalIgnoreCase)).Append(new(file, name)));

    /// <summary>Os mesmos mods, com os nomes dados e a conta de quais deles bastam para saber qual é.</summary>
    public IReadOnlyList<ModPackage> ApplyTo(IEnumerable<ModPackage> mods) => ModNames.Distinguish([.. mods.Select(m => m with { CustomName = Of(m.Name) })]);
}

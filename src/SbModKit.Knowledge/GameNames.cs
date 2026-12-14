namespace SbModKit.Knowledge;

/// <summary>
/// Nomes que o próprio jogo mostra ao jogador, tirados dos textos traduzidos da instalação. A chave
/// de cada texto segue uma convenção por tabela, anotada em <c>knowledge/tables.yaml</c>.
/// </summary>
/// <param name="texts">Texto por chave, como <c>Item_BS_102_Name</c>.</param>
public sealed class GameNames(Catalog catalog, IReadOnlyDictionary<string, string> texts)
{
    private readonly Dictionary<string, string> _texts = new(texts, StringComparer.OrdinalIgnoreCase);

    /// <summary>Nome do que a linha representa, como "Traje de Pele" para <c>BS_102</c>; nulo se o jogo não o nomeia.</summary>
    public string? OfRow(string table, string row)
    {
        foreach (var key in catalog.Table(table)?.RowNames ?? [])
        {
            if (OfValue(key.Replace("{0}", row, StringComparison.Ordinal)) is { } name) return name;
        }
        return null;
    }

    /// <summary>Texto que tem o próprio valor como chave, como os dos atributos (<c>ActorStatType_Shield</c>).</summary>
    public string? OfValue(string value) => _texts.TryGetValue(value, out var text) && text.Trim() is { Length: > 0 } name ? name : null;
}

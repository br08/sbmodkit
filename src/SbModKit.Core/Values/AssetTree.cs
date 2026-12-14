namespace SbModKit.Core.Values;

/// <summary>Conteúdo de um asset em forma de árvore de valores, pronto para comparar.</summary>
/// <param name="ClassName">Classe do asset principal: <c>DataTable</c>, <c>SBShowData</c>…</param>
/// <param name="OpaqueReason">Por que o asset não pode ser comparado por dentro; nulo se pode.</param>
public sealed record AssetTree(string ClassName, TableTree? Table, string? OpaqueReason)
{
    /// <summary>Esquisitices do arquivo que o usuário deve conhecer.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    public static AssetTree Opaque(string className, string reason) => new(className, null, reason);
}

/// <summary>
/// Linhas de uma DataTable. Cada linha é montada só quando alguém pede, porque as tabelas grandes
/// têm milhares de linhas e o mod costuma mudar poucas.
/// </summary>
public sealed class TableTree
{
    private readonly Dictionary<string, Func<StructNode>> _rows;

    /// <param name="rowStruct">Struct que define as colunas.</param>
    /// <param name="rows">Nome e leitor de cada linha. Nomes repetidos são erro de quem chama.</param>
    /// <param name="properties">Propriedades da própria tabela, fora das linhas.</param>
    public TableTree(string rowStruct, IEnumerable<KeyValuePair<string, Func<StructNode>>> rows, StructNode? properties = null)
    {
        RowStruct = rowStruct;
        Properties = properties ?? new StructNode("DataTable", []);
        var names = new List<string>();
        _rows = new Dictionary<string, Func<StructNode>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, read) in rows)
        {
            _rows.Add(name, read);
            names.Add(name);
        }
        RowNames = names;
    }

    public string RowStruct { get; }

    /// <summary>Propriedades da tabela em si, como as colunas que o jogo indexa. A struct das linhas fica de fora.</summary>
    public StructNode Properties { get; }

    /// <summary>Na ordem em que aparecem no arquivo.</summary>
    public IReadOnlyList<string> RowNames { get; }

    public bool Contains(string row) => _rows.ContainsKey(row);

    public StructNode? this[string row] => _rows.TryGetValue(row, out var read) ? read() : null;
}

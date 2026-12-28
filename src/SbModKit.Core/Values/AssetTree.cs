namespace SbModKit.Core.Values;

/// <summary>Conteúdo de um asset em forma de árvore de valores, pronto para comparar.</summary>
/// <param name="ClassName">Classe do asset principal: <c>DataTable</c>, <c>SBShowData</c>…</param>
/// <param name="Table">As linhas, se for uma tabela.</param>
/// <param name="OpaqueReason">Por que o asset não pode ser comparado por dentro; nulo se pode.</param>
public sealed record AssetTree(string ClassName, TableTree? Table, Message? OpaqueReason)
{
    /// <summary>Os objetos, se não for uma tabela.</summary>
    public ObjectTree? Objects { get; init; }

    /// <summary>Esquisitices do arquivo que o usuário deve conhecer.</summary>
    public IReadOnlyList<Message> Warnings { get; init; } = [];

    public static AssetTree Opaque(string className, Message reason) => new(className, null, reason);

    /// <summary>Uma linha ou um objeto, com o nome na grafia do arquivo; nulo se não existe.</summary>
    public (string Name, StructNode Value)? Find(string container)
    {
        if (Table?[container] is { } row) return (Table.RowNames.First(r => r.Equals(container, StringComparison.OrdinalIgnoreCase)), row);
        return Objects?.Nodes.FirstOrDefault(n => n.Path.Equals(container, StringComparison.OrdinalIgnoreCase)) is { } node ? (node.Path, node.Properties) : null;
    }
}

/// <summary>Um objeto dentro de um asset, como uma chave na linha do tempo de um show de skill.</summary>
/// <param name="Path">Caminho dentro do pacote: <c>P_Eve_X.SBShowTimeScaleKey_3</c>.</param>
/// <param name="Rest">
/// Resumo do que o objeto tem fora das propriedades. Se ele difere, comparar só as propriedades esconderia
/// uma diferença.
/// </param>
public sealed record ObjectNode(string Path, string ClassName, StructNode Properties, string Rest);

/// <summary>Os objetos de um asset e tudo a que ele pode se referir.</summary>
/// <param name="References">Caminhos dos objetos próprios e dos importados.</param>
public sealed record ObjectTree(IReadOnlyList<ObjectNode> Nodes, IReadOnlySet<string> References);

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

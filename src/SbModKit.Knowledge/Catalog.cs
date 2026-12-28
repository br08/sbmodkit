using System.IO.Enumeration;

namespace SbModKit.Knowledge;

/// <summary>O que se sabe sobre uma tabela do jogo.</summary>
public sealed class TableInfo
{
    public string Title { get => Language.Current.Translate(field); init; } = "";

    public string About { get => Language.Current.Translate(field); init; } = "";

    public IReadOnlyList<string> Tags { get => [.. field.Select(Language.Current.Translate)]; init; } = [];

    /// <summary>Falso se o jogo ignora linhas que não existiam nesta tabela.</summary>
    public bool NewRows { get; init; } = true;

    /// <summary>Chaves, nos textos traduzidos do jogo, do nome de uma linha; <c>{0}</c> é a linha.</summary>
    public IReadOnlyList<string> RowNames { get; init; } = [];

    /// <summary>Descrição por coluna, em inglês, como está no arquivo; a chave pode ter curingas. Para mostrar, <see cref="Catalog.Column"/>.</summary>
    public IReadOnlyDictionary<string, string> Columns { get; init; } = new Dictionary<string, string>();
}

/// <summary>Significado de tabelas, colunas e valores (<c>knowledge/tables.yaml</c>).</summary>
/// <param name="classes">O mesmo que <paramref name="tables"/>, para as classes de objetos de arquivos que não são tabelas.</param>
public sealed class Catalog(IReadOnlyDictionary<string, TableInfo> tables, IReadOnlyDictionary<string, TableInfo> classes, IReadOnlyDictionary<string, string> values)
{
    private readonly Dictionary<string, TableInfo> _tables = new(tables.Concat(classes), StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _values = new(values, StringComparer.OrdinalIgnoreCase);

    internal IEnumerable<string> Tables => tables.Keys;

    /// <param name="table">Nome da tabela ou da classe do objeto (<see cref="Core.Domain.EntryPath.Scope"/>).</param>
    public TableInfo? Table(string table) => _tables.GetValueOrDefault(table);

    /// <summary>Descrição da coluna; a de um campo interno sem descrição é a da coluna que o contém.</summary>
    /// <param name="column">Nomes dos campos separados por ponto.</param>
    public string? Column(string table, string column)
    {
        if (Table(table) is not { } info) return null;
        while (true)
        {
            if (info.Columns.TryGetValue(column, out var exact)) return Language.Current.Translate(exact);
            if (info.Columns.FirstOrDefault(c => FileSystemName.MatchesSimpleExpression(c.Key, column)).Value is { } similar) return Language.Current.Translate(similar);
            var parent = column.LastIndexOf('.');
            if (parent < 0) return null;
            column = column[..parent];
        }
    }

    /// <summary>Texto de um valor conhecido, com <c>{0}</c> no lugar do argumento; nulo se não há.</summary>
    public string? Value(string value) => _values.GetValueOrDefault(value) is { } text ? Language.Current.Translate(text) : null;

    public bool AcceptsNewRows(string table) => Table(table)?.NewRows ?? true;
}

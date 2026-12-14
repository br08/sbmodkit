using System.Security.Cryptography;
using System.Text;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Core.Values;

namespace SbModKit.Knowledge;

/// <summary>Citação do nome de uma linha dentro de outra.</summary>
/// <param name="Column">Coluna que cita, com os campos separados por ponto.</param>
/// <param name="Name">Nome citado.</param>
/// <param name="Tables">Tabelas em que o nome pode estar.</param>
public sealed record RowReference(string Column, string Name, IReadOnlyList<string> Tables)
{
    private static readonly string[] CheckWords = ["Check", "Filter", "Immune", "Required", "Unlock", "ConditionGroup"];

    /// <summary>
    /// A coluna só consulta a outra linha, para saber se ela está ativa ou se uma exigência foi
    /// cumprida, em vez de acioná-la. É uma ligação fraca: um efeito pode verificar dezenas de outros
    /// sem ter nada a ver com eles.
    /// </summary>
    public bool IsCheck =>
        Field.StartsWith("Condition_", StringComparison.OrdinalIgnoreCase)
        || Field.StartsWith("ConditionActive_", StringComparison.OrdinalIgnoreCase)
        || Field.EndsWith("Condition", StringComparison.OrdinalIgnoreCase)
        || CheckWords.Any(w => Field.Contains(w, StringComparison.OrdinalIgnoreCase));

    /// <summary>A coluna encerra a outra linha, em vez de acioná-la.</summary>
    public bool IsDispel => Field.Contains("Dispel", StringComparison.OrdinalIgnoreCase);

    /// <summary>A coluna aciona a outra linha: é por aqui que uma mecânica anda de uma linha para a outra.</summary>
    public bool IsTrigger => !IsCheck && !IsDispel;

    private string Field => Column[(Column.LastIndexOf('.') + 1)..];

    public IEnumerable<RowId> Targets => Tables.Select(t => new RowId(t, Name));

    public bool SameTarget(RowReference other) => string.Equals(Name, other.Name, StringComparison.OrdinalIgnoreCase);
}

/// <summary>Acha citações usando a lista de colunas de <c>knowledge/references.yaml</c>.</summary>
public sealed class ReferenceFinder
{
    private readonly Dictionary<string, Dictionary<string, IReadOnlyList<string>>> _columns;

    /// <param name="columns">Por tabela e coluna, as tabelas citadas.</param>
    public ReferenceFinder(IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyList<string>>> columns)
    {
        _columns = new(StringComparer.OrdinalIgnoreCase);
        foreach (var (table, rules) in columns) _columns[table] = new(rules, StringComparer.OrdinalIgnoreCase);
        Version = ComputeVersion(columns);
    }

    /// <summary>Muda quando as regras mudam, para invalidar o que foi calculado com as antigas.</summary>
    public string Version { get; }

    internal IEnumerable<string> Tables => _columns.Keys;

    internal IEnumerable<string> ColumnsOf(string table) => _columns.TryGetValue(table, out var rules) ? rules.Keys : [];

    /// <summary>Falso se nenhuma coluna da tabela cita outras linhas.</summary>
    public bool Knows(string table) => _columns.ContainsKey(table);

    /// <summary>Todas as citações dentro de um valor que fica em <paramref name="path"/> na tabela.</summary>
    public IEnumerable<RowReference> In(string table, ValuePath path, ValueNode? value) =>
        value is null || !_columns.TryGetValue(table, out var rules) ? [] : Walk(rules, path.FieldNames, value);

    /// <summary>
    /// Citações que a mudança põe, tira ou ajusta. O que não mudou fica de fora; as chaves do caminho
    /// entram, porque mudar <c>[Alias=X].Valor</c> é mexer no uso de <c>X</c>.
    /// </summary>
    public IReadOnlyList<RowReference> Touched(Change change)
    {
        var table = GamePath.ShortName(change.Path.Asset);
        if (change.Path.Row is null || !_columns.TryGetValue(table, out var rules)) return [];
        var found = FromPath(rules, change.Path.Field).ToList();
        var before = In(table, change.Path.Field, change.Vanilla).ToList();
        var after = In(table, change.Path.Field, change.Value).ToList();
        // Numa linha inteira nova ou removida, um dos lados é vazio e a diferença é a linha toda.
        found.AddRange(after.Where(a => !before.Any(a.SameTarget)));
        found.AddRange(before.Where(b => !after.Any(b.SameTarget)));
        return [.. found.DistinctBy(r => (r.Column.ToLowerInvariant(), r.Name.ToLowerInvariant()))];
    }

    private static IEnumerable<RowReference> FromPath(Dictionary<string, IReadOnlyList<string>> rules, ValuePath path)
    {
        var column = "";
        foreach (var segment in path.Segments)
        {
            switch (segment.Kind)
            {
                case SegmentKind.Field:
                    column = Join(column, segment.Name);
                    break;
                case SegmentKind.Item when rules.TryGetValue(column, out var tables):
                    yield return new RowReference(column, segment.Key, tables);
                    break;
                case SegmentKind.Element when rules.TryGetValue(Join(column, segment.Name), out var tables):
                    yield return new RowReference(Join(column, segment.Name), segment.Key, tables);
                    break;
            }
        }
    }

    private static IEnumerable<RowReference> Walk(Dictionary<string, IReadOnlyList<string>> rules, string column, ValueNode value)
    {
        switch (value)
        {
            case StructNode node:
                return node.Members.SelectMany(m => Walk(rules, Join(column, m.Name), m.Value));
            case ListNode list:
                return list.Items.SelectMany(i => Walk(rules, column, i));
            case JsonCellNode cell:
                return Walk(rules, column, cell.Root);
            case MapNode map:
                return map.Entries.SelectMany(e => Walk(rules, column, e.Value));
            case ScalarNode { Type: ScalarType.Name or ScalarType.Str or ScalarType.JsonString } scalar
                when scalar.Text is not ("" or "None") && rules.TryGetValue(column, out var tables):
                return [new RowReference(column, scalar.Text, tables)];
            default:
                return [];
        }
    }

    private static string ComputeVersion(IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyList<string>>> columns)
    {
        var text = string.Join('\n', columns.SelectMany(t => t.Value.Select(c => $"{t.Key}.{c.Key}:{string.Join(',', c.Value)}")).Order(StringComparer.Ordinal));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..12];
    }

    private static string Join(string column, string field) => column.Length == 0 ? field : $"{column}.{field}";
}

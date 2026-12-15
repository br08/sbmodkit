using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Core.Values;

namespace SbModKit.Knowledge;

/// <summary>Citação de um asset do jogo, pelo caminho, dentro de uma célula de tabela.</summary>
/// <param name="Column">Coluna que cita, com os campos separados por ponto.</param>
/// <param name="Text">O valor como está na célula.</param>
/// <param name="GamePath">Caminho de jogo do pacote citado, sem o nome do objeto.</param>
/// <param name="IsShow">A coluna cita shows de skill.</param>
public sealed record AssetReference(string Column, string Text, string GamePath, bool IsShow);

/// <summary>Acha citações de assets usando as regras de <c>knowledge/assets.yaml</c>.</summary>
public sealed class AssetReferenceFinder
{
    /// <summary>Pasta dos shows de skill, a partir da qual as colunas de show são lidas.</summary>
    public const string ShowFolder = "/Game/Art/Show/";

    private readonly Dictionary<string, IReadOnlyList<(NamePattern Column, string Root)>> _rules;

    /// <param name="rules">Por tabela, o padrão da coluna e a pasta que completa um valor relativo.</param>
    public AssetReferenceFinder(IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> rules)
    {
        _rules = new(StringComparer.OrdinalIgnoreCase);
        foreach (var (table, columns) in rules) _rules[table] = [.. columns.Select(c => (new NamePattern(c.Key), c.Value))];
    }

    internal IEnumerable<string> Tables => _rules.Keys;

    internal IEnumerable<string> ColumnsOf(string table) => _rules.TryGetValue(table, out var rules) ? rules.Select(r => r.Column.Text) : [];

    /// <summary>Falso se nenhuma coluna da tabela cita assets.</summary>
    public bool Knows(string table) => _rules.ContainsKey(table);

    /// <summary>Todas as citações dentro de um valor que fica em <paramref name="path"/> na tabela.</summary>
    /// <param name="table">Nome curto da tabela.</param>
    public IEnumerable<AssetReference> In(string table, ValuePath path, ValueNode? value) =>
        value is null || !_rules.TryGetValue(table, out var rules) ? [] : Walk(rules, path.FieldNames, value);

    /// <summary>Citações que a mudança põe no lugar: as do valor novo.</summary>
    public IReadOnlyList<AssetReference> Added(Change change) => change.Path.Row is null
        ? []
        : [.. In(GamePath.ShortName(change.Path.Asset), change.Path.Field, change.Value)];

    /// <summary>
    /// Caminho de jogo do pacote que o valor cita, ou nulo se o valor não é um caminho que se possa
    /// conferir: vazio, sem pasta, fora de <c>/Game/</c> ou uma pasta.
    /// </summary>
    /// <param name="root">Pasta que completa um valor relativo, como <see cref="ShowFolder"/>.</param>
    public static string? Resolve(string text, string root)
    {
        var value = text.Trim();
        // Invólucro de classe, como em SBShowData'/Game/Art/Show/X.X'.
        var quote = value.IndexOf('\'');
        if (quote > 0 && value.Length > quote + 1 && value[^1] == '\'') value = value[(quote + 1)..^1];
        // Um nome solto, sem pasta, não é um caminho: pode ser o "None" de uma célula vazia.
        if (!value.Contains('/')) return null;
        var path = value.StartsWith('/') ? value : root + value;
        if (!path.StartsWith("/Game/", StringComparison.OrdinalIgnoreCase) || path.EndsWith('/')) return null;
        // O nome do objeto (".X", ".X_C" ou ":Sub") não faz parte do pacote.
        var cut = path.IndexOfAny(['.', ':'], path.LastIndexOf('/') + 1);
        return cut < 0 ? path : path[..cut];
    }

    /// <summary>Caminho para mostrar ao usuário: o de um show, a partir da pasta dos shows, como as tabelas o escrevem.</summary>
    public static string Display(string gamePath) =>
        gamePath.StartsWith(ShowFolder, StringComparison.OrdinalIgnoreCase) ? gamePath[ShowFolder.Length..] : gamePath;

    private static IEnumerable<AssetReference> Walk(IReadOnlyList<(NamePattern Column, string Root)> rules, string column, ValueNode value)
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
            case ScalarNode { Type: ScalarType.Name or ScalarType.Str or ScalarType.JsonString or ScalarType.SoftPath or ScalarType.Object } scalar:
                foreach (var (pattern, root) in rules)
                {
                    if (!pattern.Matches("", column)) continue;
                    return Resolve(scalar.Text, root) is { } path ? [new AssetReference(column, scalar.Text, path, root.Equals(ShowFolder, StringComparison.OrdinalIgnoreCase))] : [];
                }
                return [];
            default:
                return [];
        }
    }

    private static string Join(string column, string field) => column.Length == 0 ? field : $"{column}.{field}";
}

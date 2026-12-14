using System.Security.Cryptography;
using System.Text;

namespace SbModKit.Core.Domain;

/// <summary>
/// Como casar os elementos dos arrays (§5). Sem uma regra que diga o contrário, um array de valores
/// simples é um valor só: muitas tabelas têm colunas paralelas, em que a posição liga uma coluna à
/// outra, e casar por valor embaralharia os pares.
/// </summary>
public sealed class ArrayRules
{
    private readonly Dictionary<string, IReadOnlySet<string>> _sets;
    private readonly Dictionary<string, IReadOnlySet<string>> _positional;

    /// <param name="keys">Campos que servem de chave natural em arrays de objetos, em ordem de preferência.</param>
    /// <param name="sets">Por tabela ou classe, as colunas que são conjuntos de valores simples.</param>
    /// <param name="positional">Por tabela ou classe, as colunas em que só a posição identifica o elemento.</param>
    public ArrayRules(
        IReadOnlyList<string> keys,
        IReadOnlyDictionary<string, IReadOnlyList<string>> sets,
        IReadOnlyDictionary<string, IReadOnlyList<string>> positional)
    {
        Keys = keys;
        _sets = Index(sets);
        _positional = Index(positional);

        var text = new StringBuilder(string.Join(',', keys));
        foreach (var (title, rules) in (ReadOnlySpan<(string, Dictionary<string, IReadOnlySet<string>>)>)[("sets", _sets), ("positional", _positional)])
        {
            foreach (var (scope, columns) in rules.OrderBy(r => r.Key, StringComparer.Ordinal))
            {
                text.Append('\n').Append(title).Append(' ').Append(scope).Append(' ').AppendJoin(',', columns.Order(StringComparer.Ordinal));
            }
        }
        Version = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())).AsSpan(0, 4));
    }

    /// <summary>Só as chaves naturais comuns, sem nenhum conjunto.</summary>
    public static ArrayRules Default { get; } = new(
        ["Alias", "Effect", "CollisionGroupName"], new Dictionary<string, IReadOnlyList<string>>(), new Dictionary<string, IReadOnlyList<string>>());

    public IReadOnlyList<string> Keys { get; }

    /// <summary>Muda quando as regras mudam; diffs em cache calculados com outras regras deixam de valer.</summary>
    public string Version { get; }

    /// <param name="scope">Nome curto da tabela (<c>EffectTable</c>) ou da classe do objeto.</param>
    /// <param name="column">Nomes dos campos até o array, separados por ponto.</param>
    public bool IsSet(string scope, string column) => _sets.TryGetValue(scope, out var columns) && columns.Contains(column);

    public bool IsPositional(string scope, string column) => _positional.TryGetValue(scope, out var columns) && columns.Contains(column);

    private static Dictionary<string, IReadOnlySet<string>> Index(IReadOnlyDictionary<string, IReadOnlyList<string>> rules) =>
        rules.ToDictionary(r => r.Key, IReadOnlySet<string> (r) => r.Value.ToHashSet(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
}

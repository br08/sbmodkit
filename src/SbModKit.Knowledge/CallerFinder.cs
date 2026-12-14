using SbModKit.Core.Domain;
using SbModKit.Core.Values;

namespace SbModKit.Knowledge;

/// <summary>Levanta quem cita quem numa tabela do jogo.</summary>
public sealed class CallerFinder(ReferenceFinder references)
{
    private const int MaxExamples = 3;

    /// <summary>Aumentar sempre que o resultado mudar, para invalidar o que está em cache.</summary>
    private const int EngineVersion = 1;

    public string Version => $"{EngineVersion}-{references.Version}";

    /// <summary>Falso se nenhuma coluna da tabela cita outras linhas.</summary>
    public bool Knows(string table) => references.Knows(table);

    /// <param name="table">Nome curto da tabela.</param>
    public IReadOnlyList<RowCallers> Find(string table, TableTree rows)
    {
        var found = new Dictionary<(RowId Target, string Column), (int Count, List<string> Examples)>();
        foreach (var row in rows.RowNames)
        {
            var self = new RowId(table, row);
            foreach (var edge in references.In(table, ValuePath.Empty, rows[row]).SelectMany(r => r.Targets.Select(target => (target, r.Column))).Distinct())
            {
                // Uma linha que cita a si mesma não explica o que a dispara.
                if (edge.target.Equals(self)) continue;
                var (count, examples) = found.GetValueOrDefault(edge, (0, []));
                if (count < MaxExamples) examples.Add(row);
                found[edge] = (count + 1, examples);
            }
        }
        return [.. found.Select(f => new RowCallers(f.Key.Target.Table, f.Key.Target.Row, table, f.Key.Column, f.Value.Count, f.Value.Examples))];
    }
}

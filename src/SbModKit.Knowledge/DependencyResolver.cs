using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Core.Values;

namespace SbModKit.Knowledge;

/// <summary>Uma mudança que não pode continuar sem outra que foi desligada.</summary>
/// <param name="Reason">O que as liga, para completar "foi desfeita porque…".</param>
public sealed record Dependent(Change Change, string Reason);

/// <summary>
/// Fecho de dependências (§6): nenhuma mudança aceita pode citar uma linha que não vai existir. Desligar a
/// que cria uma linha obriga a desfazer as que passaram a citá-la, e uma linha que alguém cita não pode ser
/// tirada por outro mod.
/// </summary>
public sealed class DependencyResolver(ReferenceFinder references)
{
    /// <param name="accepted">Mudanças que continuariam ligadas.</param>
    /// <param name="rejected">Mudanças desligadas, ou que perderam um conflito.</param>
    /// <param name="keepListsWhole">
    /// Numa lista com elementos repetidos, desfaz todas as mudanças se uma for desligada. Vale ao editar um
    /// mod só; num merge, quem trata dos repetidos é o próprio conflito.
    /// </param>
    /// <returns>O que, entre as aceitas, precisa ser desfeito junto.</returns>
    public IReadOnlyList<Dependent> FindDependents(IReadOnlyCollection<Change> accepted, IReadOnlyCollection<Change> rejected, bool keepListsWhole = false)
    {
        var kept = accepted.Select(c => (Change: c, Cites: NewCitations(c.Path, from: c.Vanilla, to: c.Value).ToHashSet())).ToList();
        var repeated = RepeatedElements.ListsOf(keepListsWhole ? [.. accepted, .. rejected] : []);
        var dependents = new List<Dependent>();
        var cited = kept.SelectMany(k => k.Cites).ToHashSet();
        foreach (var (change, cites) in kept.Where(k => IsRow(k.Change, ChangeKind.Removed) && cited.Contains(RowOf(k.Change))).ToList())
        {
            kept.Remove((change, cites));
            dependents.Add(new Dependent(change, Tr($"it removes {RowOf(change)}, which another change now mentions")));
        }
        var pending = new Queue<Change>(rejected);
        while (pending.TryDequeue(out var off))
        {
            // Outro mod pode ter criado a mesma linha, e então ela continua existindo.
            RowId? missing = IsRow(off, ChangeKind.Added) && !kept.Any(k => IsRow(k.Change, ChangeKind.Added) && RowOf(k.Change).Equals(RowOf(off))) ? RowOf(off) : null;
            // Desfazer a mudança traz de volta o que o jogo citava ali, a não ser que outro mod também mude a entrada.
            var restored = kept.Any(k => k.Change.Path.Equals(off.Path) || k.Change.Path.Contains(off.Path)) ? [] : NewCitations(off.Path, from: off.Value, to: off.Vanilla).ToHashSet();
            var list = repeated.GetValueOrDefault(off);
            for (var i = kept.Count - 1; i >= 0; i--)
            {
                var (change, cites) = kept[i];
                string? reason = null;
                if (missing is not null && cites.Contains(missing.Value)) reason = Tr($"it mentions {missing}, which would no longer exist");
                else if (IsRow(change, ChangeKind.Removed) && restored.Contains(RowOf(change))) reason = Tr($"it removes {RowOf(change)}, which is mentioned again");
                else if (list is not null && list.Equals(repeated.GetValueOrDefault(change))) reason = Tr("it changes the same list, which has repeated elements");
                if (reason is null) continue;
                kept.RemoveAt(i);
                pending.Enqueue(change);
                dependents.Add(new Dependent(change, reason));
            }
        }
        return dependents;
    }

    /// <summary>
    /// Linhas que o valor novo cita e o antigo não. Algumas colunas citam linhas de mais de uma tabela;
    /// aí vale qualquer uma delas, porque na dúvida é melhor desfazer do que deixar a citação quebrada.
    /// </summary>
    private IEnumerable<RowId> NewCitations(EntryPath path, ValueNode? from, ValueNode? to)
    {
        var table = GamePath.ShortName(path.Asset);
        var before = references.In(table, path.Field, from).ToList();
        return references.In(table, path.Field, to).Where(r => !before.Any(r.SameTarget)).SelectMany(r => r.Targets);
    }

    private static bool IsRow(Change change, ChangeKind kind) => change.Kind == kind && change.Path is { Row: not null, Field.IsEmpty: true };

    private static RowId RowOf(Change change) => new(GamePath.ShortName(change.Path.Asset), change.Path.Row!);
}

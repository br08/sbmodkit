using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Diff;
using SbModKit.Edit;
using SbModKit.Knowledge;
using SbModKit.Merge;

namespace SbModKit.Workspace;

/// <summary>Compara os mods entre si e, com as decisões tomadas, fecha a lista do que entra no pacote.</summary>
internal sealed class MergePlanner(KnowledgeBase knowledge, CustomValueApplier customValues, AssetDiffer differ)
{
    /// <param name="diffs">Um por mod do pedido, na mesma ordem.</param>
    public MergePlan Plan(MergeRequest request, IReadOnlyList<ModDiff> diffs)
    {
        var ignored = new List<MergedChange>();
        var changes = new List<ModChanges>();
        foreach (var diff in request.KeepBrokenJson ? diffs.Select(d => d.WithBrokenCells()) : diffs)
        {
            var all = request.IgnoreSuspect.Contains(diff.ModId, StringComparer.OrdinalIgnoreCase);
            var suspects = diff.Changes.Where(c => all ? c.Suspicion is not null : request.Reversions.Covers(c)).ToHashSet();
            ignored.AddRange(suspects.Select(c => new MergedChange(c, [diff.ModId])));
            changes.Add(new ModChanges(diff.ModId, [.. diff.Changes.Where(c => !suspects.Contains(c))]));
        }
        var outcome = new ChangeMerger(differ).Merge(changes);
        return new MergePlan { Request = request, Diffs = diffs, Outcome = outcome, Ignored = ignored, Warnings = [.. WarningsOf(request, diffs, outcome)] };
    }

    public async Task<FinishedMerge> FinishAsync(MergePlan plan, IReadOnlyDictionary<string, Choice> choices, CancellationToken cancellation)
    {
        var resolved = MergeResolver.Resolve(plan.Outcome, choices);
        var dependents = new DependencyResolver(knowledge.References).FindDependents([.. resolved.Accepted.Select(a => a.Change)], [.. resolved.Rejected, .. plan.Ignored.Select(i => i.Change)]);
        var undone = dependents.Select(d => d.Change).ToHashSet();
        var accepted = resolved.Accepted.Where(a => !undone.Contains(a.Change)).ToList();
        var modsOf = accepted.ToDictionary(a => a.Change, a => a.Mods);
        var final = await customValues.ApplyAsync([.. accepted.Select(a => a.Change)], resolved.Custom, cancellation);
        return new FinishedMerge
        {
            Plan = plan,
            // Uma linha com valor digitado é comparada de novo com a do jogo; o que não foi digitado continua sendo do mod.
            Accepted = [.. final.Select(c => new MergedChange(c, modsOf.GetValueOrDefault(c) ?? accepted.FirstOrDefault(a => a.Change.HasSameEffect(c))?.Mods ?? []))],
            Dependents = dependents,
            Decisions =
            [
                .. plan.Outcome.Conflicts.Select(c => Describe(c, choices[c.Id])),
                .. plan.Ignored.Select(i => new Decision(i.Change.Path, DecisionKind.Stale, i.Mods[0], Note: i.Change.Suspicion?.Detail)),
                .. dependents.Select(d => new Decision(d.Change.Path, DecisionKind.Dependency, resolved.Accepted.First(a => ReferenceEquals(a.Change, d.Change)).Mods.FirstOrDefault(), Note: d.Reason)),
            ],
        };
    }

    private static Decision Describe(Conflict conflict, Choice choice) => choice.Kind switch
    {
        ChoiceKind.Mod => new Decision(conflict.Path, DecisionKind.Mod, choice.Value),
        ChoiceKind.Custom => new Decision(conflict.Path, DecisionKind.Custom, Value: choice.Value),
        _ => new Decision(conflict.Path, DecisionKind.Vanilla),
    };

    private IEnumerable<string> WarningsOf(MergeRequest request, IReadOnlyList<ModDiff> diffs, MergeOutcome outcome)
    {
        var names = new ModNames(request.Mods);
        foreach (var diff in diffs)
        {
            foreach (var asset in diff.Assets)
            {
                foreach (var warning in asset.Warnings) yield return $"{names.Of(diff.ModId)}, {GamePath.ShortName(asset.GamePath)}: {warning}";
            }
            foreach (var cell in request.KeepBrokenJson ? diff.FixedCells : []) yield return $"{names.Of(diff.ModId)}, {ChangeText.NotFixed(cell)}";
        }
        var added = outcome.Accepted.Select(a => a.Change).Where(c => c is { Kind: ChangeKind.Added, Path: { Row: not null, Field.IsEmpty: true } });
        foreach (var table in added.Select(c => GamePath.ShortName(c.Path.Asset)).Distinct().Where(t => !knowledge.Catalog.AcceptsNewRows(t)))
        {
            yield return Tr($"{table}: the game ignores new rows in this table.");
        }
    }
}

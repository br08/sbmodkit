using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Diff;
using SbModKit.Edit;
using SbModKit.Knowledge;
using SbModKit.Knowledge.Grouping;
using SbModKit.Toolchain;

namespace SbModKit.Workspace;

/// <summary>Resolve um pedido de edição: o que fica, o que sai e o que precisa sair junto (§6).</summary>
internal sealed class EditPlanner(KnowledgeBase knowledge, VanillaPaks vanilla, CustomValueApplier customValues)
{
    /// <param name="diff">Diff recém-calculado: é de onde os valores são copiados.</param>
    /// <param name="groups">Os grupos desse diff.</param>
    public async Task<EditPlan> PlanAsync(ModPackage mod, ModDiff diff, IReadOnlyList<ChangeGroup> groups, EditRequest request, CancellationToken cancellation)
    {
        // Os números, nomes e códigos do pedido são os que o diff e a janela mostram, sempre com as células malformadas
        // consertadas. Só o manifesto de um pacote feito sem o conserto aponta a célula inteira.
        List<Change> known = request.KeepBrokenJson ? [.. diff.Changes, .. diff.FixedCells.Select(f => f.AsIs)] : [.. diff.Changes];
        var byId = known.ToLookup(c => c.Id, StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<Change> off = [.. request.Off.SelectMany(query => byId[query.Trim()] is var single && single.Any() ? single : groups.Pick(query).Changes).Distinct()];
        var tables = (await vanilla.GetIndexAsync(cancellation)).FindUnder(GamePath.TablesFolder);
        var query = new EntryQuery(known, tables);
        var custom = request.Set.Select(query.ParseAssignment).ToList();
        var cells = diff.FixedCells.ToList();
        if (request.KeepBrokenJson)
        {
            if (custom.FirstOrDefault(v => cells.Any(f => f.Path.Contains(v.Path))) is { } inside)
            {
                throw new EditException(Tr($"{ChangeText.Address(inside.Path)}: the cell goes as it is in the mod, malformed, and a value inside it can't be changed. Let the cell be repaired, or give up changing this value."));
            }
            off = AsInMod(off, cells);
            groups = [.. groups.Select(g => g with { Changes = AsInMod(g.Changes, cells) })];
            diff = diff.WithBrokenCells();
        }

        var changes = diff.Changes.ToList();
        var ignored = changes.Except(off).Where(c => request.Reversions.Covers(c)).ToList();
        List<Change> rejected = [.. off, .. ignored];
        var dependents = new DependencyResolver(knowledge.References).FindDependents([.. changes.Except(rejected)], rejected, keepListsWhole: true);
        var kept = changes.Except(rejected).Except(dependents.Select(d => d.Change)).ToList();
        var accepted = await customValues.ApplyAsync(kept, custom, cancellation);
        // Uma célula digitada inteira vale como foi digitada.
        var used = cells.Where(f => accepted.Any(c => f.IsTouchedBy(c.Path)) && !custom.Any(v => v.Path.Equals(f.Path))).ToList();

        return new EditPlan
        {
            Mod = mod,
            Diff = diff,
            Groups = groups,
            Off = off,
            Ignored = ignored,
            Dependents = dependents,
            Custom = custom,
            Accepted = accepted,
            FixedCells = request.KeepBrokenJson ? [] : used,
            KeepBrokenJson = request.KeepBrokenJson,
            Warnings = [.. request.KeepBrokenJson ? used.Select(ChangeText.NotFixed) : [], .. WarningsOf(diff, groups, accepted)],
        };
    }

    /// <summary>
    /// As mesmas mudanças, com as células malformadas como estão no mod: cada uma é uma mudança só, no lugar das partes. Se
    /// as partes estão em grupos diferentes, a célula fica em todos eles.
    /// </summary>
    private static IReadOnlyList<Change> AsInMod(IEnumerable<Change> changes, IReadOnlyList<FixedCell> cells) =>
        [.. changes.Select(c => cells.FirstOrDefault(f => f.IsTouchedBy(c.Path))?.AsIs ?? c).Distinct()];

    private IEnumerable<string> WarningsOf(ModDiff diff, IReadOnlyList<ChangeGroup> groups, IEnumerable<Change> kept)
    {
        var accepted = kept.ToHashSet();
        foreach (var asset in diff.Assets)
        {
            foreach (var warning in asset.Warnings) yield return $"{GamePath.ShortName(asset.GamePath)}: {warning}";
        }
        for (var i = 0; i < groups.Count; i++)
        {
            if (groups[i].IsSuspect && groups[i].Changes.Any(accepted.Contains))
            {
                yield return Tr($"The group {i + 1} ({groups[i].Title}) is still on and {DoubtOf(groups[i].Changes)}. To keep the game's current content, turn it off too.");
            }
        }
        foreach (var table in accepted.Where(c => c is { Kind: ChangeKind.Added, Path: { Row: not null, Field.IsEmpty: true } }).Select(c => GamePath.ShortName(c.Path.Asset)).Distinct().Where(t => !knowledge.Catalog.AcceptsNewRows(t)))
        {
            yield return Tr($"{table}: the game ignores new rows in this table.");
        }
    }

    /// <summary>Por que um grupo suspeito pode não ser o que o autor do mod queria, para completar a frase.</summary>
    private static string DoubtOf(IReadOnlyList<Change> changes)
    {
        if (changes.All(c => c.Suspicion!.Reason == SuspicionReason.OffTheme)) return Tr("may be just an old table, and not what the mod intends");
        if (changes.All(c => c.Suspicion!.IsStale)) return Tr("seems to be just an old table, and not what the mod intends");
        if (changes.Any(c => c.Suspicion!.IsStale)) return Tr("doesn't seem to be what the mod intends");
        return changes.All(c => c.Suspicion!.IsMissingShow) ? Tr("mentions shows that don't exist in the game or in the mod") : Tr("mentions files that don't exist in the game or in the mod");
    }
}

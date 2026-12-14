using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Diff;
using SbModKit.Edit;
using SbModKit.Knowledge;
using SbModKit.Knowledge.Grouping;
using SbModKit.Toolchain;

namespace SbModKit.Workspace;

/// <summary>Resolve um pedido de edição: o que fica, o que sai e o que precisa sair junto (§6).</summary>
internal sealed class EditPlanner(KnowledgeBase knowledge, VanillaPaks vanilla, AssetLoader loader, AssetDiffer differ)
{
    /// <param name="diff">Diff recém-calculado: é de onde os valores são copiados.</param>
    public async Task<EditPlan> PlanAsync(ModPackage mod, ModDiff diff, IReadOnlyList<ChangeGroup> groups, EditRequest request, CancellationToken cancellation)
    {
        var changes = diff.Changes.ToList();
        var off = request.Off.SelectMany(query => Pick(query, changes, groups)).Distinct().ToList();
        var dependents = new DependencyResolver(knowledge.References).FindDependents([.. changes.Except(off)], off);
        var accepted = changes.Except(off).Except(dependents.Select(d => d.Change)).ToList();

        var tables = (await vanilla.GetIndexAsync(cancellation)).FindUnder(GamePath.TablesFolder);
        var query = new EntryQuery(changes, tables);
        var custom = request.Set.Select(query.ParseAssignment).ToList();
        foreach (var table in custom.GroupBy(c => c.Path.Asset, StringComparer.OrdinalIgnoreCase)) accepted = await SetAsync(table.Key, [.. table], accepted, cancellation);

        return new EditPlan
        {
            Mod = mod,
            Diff = diff,
            Groups = groups,
            Off = off,
            Dependents = dependents,
            Custom = custom,
            Accepted = accepted,
            Warnings = [.. WarningsOf(diff, groups, accepted)],
        };
    }

    private static IEnumerable<Change> Pick(string query, List<Change> changes, IReadOnlyList<ChangeGroup> groups)
    {
        var single = changes.Where(c => c.Id.Equals(query.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        return single.Count > 0 ? single : groups.Pick(query).Changes;
    }

    private async Task<List<Change>> SetAsync(string gamePath, IReadOnlyList<CustomValue> values, List<Change> accepted, CancellationToken cancellation)
    {
        if (values.FirstOrDefault(v => v.Path.Row is null) is { } other) throw new EditException($"{other.Path}: só dá para digitar valores de tabelas.");
        var file = await vanilla.GetAsync(gamePath, cancellation) ?? throw new EditException($"O jogo não tem {gamePath}.");
        var asset = loader.Load(file);
        if (AssetTreeReader.Read(asset).Table is not { } table) throw new EditException($"{gamePath} não é uma tabela.");
        bool IsHere(Change change) => change.Path.Asset.Equals(gamePath, StringComparison.OrdinalIgnoreCase);
        List<Change> result = [.. accepted.Where(c => !IsHere(c)), .. CustomValues.Apply(differ, gamePath, table, [.. accepted.Where(IsHere)], values)];
        asset.ReleaseRows();
        return result;
    }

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
                yield return $"O grupo {i + 1} ({groups[i].Title}) continua ligado e parece ser só tabela velha, não intenção do mod. Para ficar com o conteúdo atual do jogo, desligue-o também.";
            }
        }
        foreach (var table in accepted.Where(c => c is { Kind: ChangeKind.Added, Path: { Row: not null, Field.IsEmpty: true } }).Select(c => GamePath.ShortName(c.Path.Asset)).Distinct().Where(t => !knowledge.Catalog.AcceptsNewRows(t)))
        {
            yield return $"{table}: o jogo ignora linhas novas nesta tabela.";
        }
    }
}

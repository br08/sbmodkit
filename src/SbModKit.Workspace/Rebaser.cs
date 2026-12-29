using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Edit;
using SbModKit.Merge;

namespace SbModKit.Workspace;

/// <summary>
/// Refaz um pacote a partir do manifesto (F7). As decisões são reaproveitadas pelo endereço da entrada; o
/// que o manifesto não responde volta a ser um conflito em aberto.
/// </summary>
internal sealed class Rebaser(SbWorkspace workspace, string? downloads)
{
    /// <param name="keepReversions">Mantém as mudanças que só trazem de volta a versão anterior do jogo.</param>
    public async Task<RebasePlan> PlanAsync(BuildManifest manifest, bool keepReversions, CancellationToken cancellation)
    {
        var notes = new List<string>();
        var mods = new List<ModPackage>();
        foreach (var input in manifest.Inputs) mods.Add(await LocateAsync(input, notes, cancellation));
        // Com o snapshot da versão para a qual o pacote foi feito, dá para saber que linhas são novas no jogo.
        // Sem ele, toda linha que falta num mod é tratada como nova: apagá-la do jogo atual seria pior.
        var hasSnapshot = manifest.Game.Id == workspace.Build.Id || workspace.Snapshots.Before(workspace.Build).Any(s => s.Build.Id == manifest.Game.Id);
        var reversions = keepReversions ? Reversions.Keep : hasSnapshot ? Reversions.IgnoreProven : Reversions.IgnoreProvenAndMissingRows;
        return manifest.Kind == PackageKind.Edit
            ? await PlanEditAsync(manifest, mods[0], reversions, notes, cancellation)
            : await PlanMergeAsync(manifest, mods, reversions, notes, cancellation);
    }

    private async Task<RebasePlan> PlanEditAsync(BuildManifest manifest, ModPackage mod, Reversions reversions, List<string> notes, CancellationToken cancellation)
    {
        var diff = await workspace.Differ.DiffAsync(mod, cancellation: cancellation);
        if (manifest.KeepBrokenJson) diff = diff.WithBrokenCells();
        var changes = diff.Changes.DistinctBy(c => c.Id).ToDictionary(c => c.Id);
        // Uma entrada que era uma mudança só pode hoje aparecer em partes, como uma célula malformada que agora é
        // consertada: desligada antes, continua desligada inteira.
        var off = manifest.Decisions.Where(d => d.Kind is DecisionKind.Off or DecisionKind.Dependency)
            .Select(d => (Decision: d, Changes: changes.ContainsKey(d.Path.Id) ? [d.Path.Id] : changes.Values.Where(c => d.Path.Contains(c.Path)).Select(c => c.Id).ToList())).ToList();
        var request = new EditRequest
        {
            Off = [.. off.SelectMany(o => o.Changes).Distinct()],
            Set = [.. manifest.Decisions.Where(d => d.Kind == DecisionKind.Custom).Select(d => $"{d.Path}={d.Value}")],
            Reversions = reversions,
            KeepBrokenJson = manifest.KeepBrokenJson,
        };
        try
        {
            var plan = await workspace.PlanEditAsync(mod, request, cancellation);
            return new RebasePlan { Manifest = manifest, Edit = plan, Unused = [.. off.Where(o => o.Changes.Count == 0).Select(o => o.Decision)], Reverted = plan.Ignored, Notes = notes };
        }
        catch (EditException e)
        {
            // Um valor digitado numa linha que a atualização tirou, por exemplo.
            throw new EditException(Tr($"One of the decisions of {manifest.Package} no longer applies to this version of the game. {e.Message} Make the edit again with sbmod edit."));
        }
    }

    private async Task<RebasePlan> PlanMergeAsync(BuildManifest manifest, List<ModPackage> mods, Reversions reversions, List<string> notes, CancellationToken cancellation)
    {
        // Um mod pode ter mudado de pasta, e o ID dele é o caminho.
        var ids = manifest.Inputs.Zip(mods).ToDictionary(p => p.First.Mod, p => p.Second.Id, StringComparer.OrdinalIgnoreCase);
        var plan = await workspace.PlanMergeAsync(
            new MergeRequest { Mods = mods, IgnoreSuspect = [.. manifest.IgnoreSuspect.Select(m => ids.GetValueOrDefault(m, m))], Reversions = reversions, KeepBrokenJson = manifest.KeepBrokenJson }, cancellation);

        var conflicts = plan.Outcome.Conflicts.ToDictionary(c => c.Id);
        var choices = new Dictionary<string, Choice>();
        var unused = new List<Decision>();
        foreach (var decision in manifest.Decisions.Where(d => d.Kind is DecisionKind.Mod or DecisionKind.Vanilla or DecisionKind.Custom))
        {
            var choice = decision.Kind switch
            {
                DecisionKind.Mod => Choice.Of(ids.GetValueOrDefault(decision.Mod!, decision.Mod!)),
                DecisionKind.Vanilla => Choice.Vanilla,
                _ => Choice.Typed(decision.Value!),
            };
            var applies = conflicts.TryGetValue(decision.Path.Id, out var conflict)
                && (choice.Kind != ChoiceKind.Mod || conflict.Sides.Any(s => s.Mods.Contains(choice.Value!, StringComparer.OrdinalIgnoreCase)))
                && (choice.Kind != ChoiceKind.Vanilla || conflict.CanKeepVanilla);
            if (applies) choices[decision.Path.Id] = choice;
            else unused.Add(decision);
        }
        return new RebasePlan { Manifest = manifest, Merge = plan, Choices = choices, Unused = unused, Reverted = [.. plan.Ignored.Select(i => i.Change).Where(c => reversions.Covers(c))], Notes = notes };
    }

    /// <summary>Acha um mod do manifesto, de preferência exatamente o mesmo arquivo.</summary>
    private async Task<ModPackage> LocateAsync(ManifestInput input, List<string> notes, CancellationToken cancellation)
    {
        var installed = (await workspace.ScanAsync(cancellation: cancellation)).Mods.Where(m => m.IsMergeable).ToList();
        if (installed.FirstOrDefault(m => m.Fingerprint == input.Fingerprint) is { } same) return await workspace.OpenAsync(same, cancellation);

        // Um pacote gerado aqui também pode ser entrada de outro, e aí ele precisa estar em dia.
        if (workspace.FindPackages().FirstOrDefault(p => !p.IsInstalled && p.Manifest.Package.Equals(ModReference.NameOf(input.Mod), StringComparison.OrdinalIgnoreCase)) is { } generated)
        {
            if (!generated.IsCurrent) throw new WorkspaceException(Tr($"{generated.Manifest.Package} is part of this package and was also made for the previous version of the game. Rebuild it first: sbmod rebase {generated.Manifest.Package}"));
            notes.Add(Tr($"{generated.Manifest.Package} has been built again since then."));
            return await workspace.FindModAsync(generated.Directory, cancellation);
        }
        // O arquivo baixado que o trouxe, ou um em que ele foi desativado, pela instalação ou pelo próprio usuário.
        var archives = ZippedCopies(workspace.Game, ModReference.NameOf(input.Mod));
        if (input.Archive is not null && downloads is not null && Path.Combine(downloads, input.Archive) is var downloaded && File.Exists(downloaded)) archives = archives.Prepend(downloaded);
        foreach (var archive in archives)
        {
            if (await workspace.FindInArchiveAsync(archive, input.Fingerprint, cancellation) is { } found) return found;
        }
        if (installed.FirstOrDefault(m => m.Id.Equals(input.Mod, StringComparison.OrdinalIgnoreCase)) is { } updated)
        {
            notes.Add(Tr($"{input.Mod} is no longer the same file: it was updated or replaced. Check the result."));
            return await workspace.OpenAsync(updated, cancellation);
        }
        throw new WorkspaceException(Tr($"Couldn't find {input.Mod}, which is part of {input.Archive ?? Tr("an installed mod")}. Put it back in ~mods or in ~mods_disabled, loose or compressed with its own name, or in the downloads folder."));
    }

    /// <summary>
    /// Arquivos compactados em <c>~mods</c> e <c>~mods_disabled</c> com o nome do mod, como os que a instalação faz ao
    /// compactar um: <c>Nome_P.zip</c>, ou <c>Nome_P (2).zip</c> se o nome estava ocupado. Os de nome exato vêm primeiro.
    /// </summary>
    internal static IEnumerable<string> ZippedCopies(GameLayout game, string name) =>
        new[] { game.Mods, game.DisabledMods }
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            .Where(file => GameLayout.IsArchive(file) && IsCopyOf(Path.GetFileNameWithoutExtension(file), name))
            .OrderBy(file => !Path.GetFileNameWithoutExtension(file).Equals(name, StringComparison.OrdinalIgnoreCase))
            .ThenBy(file => file, StringComparer.OrdinalIgnoreCase);

    private static bool IsCopyOf(string file, string name) =>
        file.Equals(name, StringComparison.OrdinalIgnoreCase)
        || (file.StartsWith(name + " (", StringComparison.OrdinalIgnoreCase) && file.EndsWith(')') && int.TryParse(file[(name.Length + 2)..^1], out _));
}

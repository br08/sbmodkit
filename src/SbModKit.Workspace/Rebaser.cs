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
            throw new EditException($"Uma das decisões de {manifest.Package} não se aplica mais a esta versão do jogo. {e.Message} Faça a edição de novo com sbmod edit.");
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
            if (!generated.IsCurrent) throw new WorkspaceException($"{generated.Manifest.Package} faz parte deste pacote e também foi feito para a versão anterior do jogo. Refaça-o antes: sbmod rebase {generated.Manifest.Package}");
            notes.Add($"{generated.Manifest.Package} foi gerado de novo desde então.");
            return await workspace.FindModAsync(generated.Directory, cancellation);
        }
        if (input.Archive is not null && downloads is not null && Path.Combine(downloads, input.Archive) is var zip && File.Exists(zip))
        {
            var downloaded = await workspace.FindModAsync(zip, cancellation);
            if (downloaded.Fingerprint == input.Fingerprint) return downloaded;
        }
        // Desativado num zip, pela instalação ou pelo próprio usuário.
        foreach (var copy in ZippedCopies(workspace.Game, ModReference.NameOf(input.Mod)))
        {
            try
            {
                var zipped = await workspace.FindModAsync(copy, cancellation);
                if (zipped.Fingerprint == input.Fingerprint) return zipped;
            }
            catch (Exception e) when (e is WorkspaceException or IOException or InvalidDataException)
            {
                // Um zip com outro mod, com mais de um ou estragado: não é este.
            }
        }
        if (installed.FirstOrDefault(m => m.Id.Equals(input.Mod, StringComparison.OrdinalIgnoreCase)) is { } updated)
        {
            notes.Add($"{input.Mod} não é mais o mesmo arquivo: foi atualizado ou trocado. Confira o resultado.");
            return await workspace.OpenAsync(updated, cancellation);
        }
        throw new WorkspaceException($"Não achei {input.Mod}, que faz parte de {input.Archive ?? "um mod instalado"}. Ponha-o de volta em ~mods ou em ~mods_disabled, solto ou num zip com o nome dele, ou na pasta de downloads.");
    }

    /// <summary>
    /// Zips em <c>~mods</c> e <c>~mods_disabled</c> com o nome do mod, como os que a instalação faz ao compactar um
    /// mod: <c>Nome_P.zip</c>, ou <c>Nome_P (2).zip</c> se o nome estava ocupado. Os de nome exato vêm primeiro.
    /// </summary>
    internal static IEnumerable<string> ZippedCopies(GameLayout game, string name) =>
        new[] { game.Mods, game.DisabledMods }
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*.zip", new EnumerationOptions { RecurseSubdirectories = true, MatchCasing = MatchCasing.CaseInsensitive }))
            .Where(zip => IsCopyOf(Path.GetFileNameWithoutExtension(zip), name))
            .OrderBy(zip => !Path.GetFileNameWithoutExtension(zip).Equals(name, StringComparison.OrdinalIgnoreCase))
            .ThenBy(zip => zip, StringComparer.OrdinalIgnoreCase);

    private static bool IsCopyOf(string file, string name) =>
        file.Equals(name, StringComparison.OrdinalIgnoreCase)
        || (file.StartsWith(name + " (", StringComparison.OrdinalIgnoreCase) && file.EndsWith(')') && int.TryParse(file[(name.Length + 2)..^1], out _));
}

using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Toolchain;

namespace SbModKit.Workspace;

/// <param name="Notes">Uma frase por aviso, para qualquer tela; vazio se não há o que dizer.</param>
/// <param name="HasConflict">Um dos mods que mudam e outro que o jogo carrega trazem o mesmo arquivo com outro conteúdo.</param>
public sealed record ToggleAdvice(IReadOnlyList<string> Notes, bool HasConflict);

/// <summary>
/// O que o usuário precisa saber antes de ligar, desligar ou instalar mods: quem fica sem um arquivo de que precisa, quem passa a
/// valer nos arquivos que mais de um mod traz, e o que já está dentro de um pacote. Só lê.
/// </summary>
/// <param name="gameIndex">Os pacotes do jogo.</param>
/// <param name="open">Prepara um mod desligado para ser lido, com a lista do que ele traz.</param>
/// <param name="importsOf">Os pacotes que um mod usa e não traz.</param>
public sealed class ToggleAdvisor(
    GameLayout game,
    Func<CancellationToken, Task<IPackageIndex>> gameIndex,
    Func<ModPackage, CancellationToken, Task<ModPackage>> open,
    Func<ModPackage, CancellationToken, Task<IReadOnlySet<ulong>>> importsOf)
{
    /// <summary>Cada mod ainda não lido é um processo do retoc.</summary>
    private const int Parallelism = 8;

    /// <param name="plan">Um plano de ligar e desligar mods.</param>
    /// <param name="mods">Todos os mods da instalação, como estão antes dele.</param>
    /// <returns>Uma frase por aviso, para qualquer tela; vazio se não há o que dizer.</returns>
    public async Task<IReadOnlyList<string>> FindNotesAsync(SwitchPlan plan, IReadOnlyList<ModPackage> mods, CancellationToken cancellation = default) => (await AdviseAsync(plan, mods, cancellation)).Notes;

    /// <summary>Os avisos de <see cref="FindNotesAsync"/> e se um dos mods que mudam disputa um arquivo com outro.</summary>
    public async Task<ToggleAdvice> AdviseAsync(SwitchPlan plan, IReadOnlyList<ModPackage> mods, CancellationToken cancellation = default)
    {
        var targets = plan.Moves.ToDictionary(m => m.Source, m => m.Target, StringComparer.OrdinalIgnoreCase);
        var notes = new List<string>();
        var (entering, leaving, staying, off) = (new List<ModPackage>(), new List<ModPackage>(), new List<ModPackage>(), new List<ModPackage>());
        foreach (var mod in mods)
        {
            var target = mod.Files.Where(f => Path.GetExtension(GameLayout.ActiveName(f)).Equals(".pak", StringComparison.OrdinalIgnoreCase)).Select(targets.GetValueOrDefault).FirstOrDefault(t => t is not null);
            // Lido na varredura e sem a lista do que traz, ele pode mudar outros mods sem que se saiba.
            if (target is not null && mod.Detail is { } reason) notes.Add(Unknown(mod, reason.ToString()));
            if (target is null) (mod.Enabled ? staying : off).Add(mod);
            else if (GameLayout.IsDisabledName(target)) leaving.Add(mod);
            else entering.Add(await EnterAsync(mod, target));
        }
        // Os de LogicMods também trazem e usam arquivos.
        List<ModPackage> after = [.. staying, .. entering];
        var provided = after.SelectMany(PackagesOf).ToHashSet();

        notes.AddRange(await FindStrandedAsync(leaving, after, provided, cancellation));
        notes.AddRange(await FindNeedsAsync(entering, off, provided, cancellation));
        notes.AddRange(DescribePackages(entering, leaving, staying, off));
        notes.AddRange(entering.SelectMany(m => DescribeRivals(m, after)));
        // Os avisos não falam de um mod que parece desligado e o jogo ainda carrega, nem de quem passa a valer no lugar do que sai.
        List<ModPackage> loaded = [.. staying, .. off.Where(m => m.IsStillLoaded)];
        return new ToggleAdvice(notes, HasConflict(leaving, loaded) || HasConflict(entering, loaded));

        static string Unknown(ModPackage mod, string reason) => Tr($"Couldn't see what's in {mod.Label}, so there's no way to tell which other mods change with it: {reason}");

        async Task<ModPackage> EnterAsync(ModPackage mod, string target)
        {
            var opened = mod;
            try
            {
                // Um mod com .disabled no nome só tem a lista se o programa já o leu alguma vez.
                if (mod.Assets.Count == 0) opened = await open(mod, cancellation);
            }
            catch (Exception e) when (e is ToolchainException or WorkspaceException or IOException)
            {
                notes.Add(Unknown(mod, e.Message));
            }
            // No lugar em que ele vai ficar, que é o que decide quem vale.
            return mod with { Id = IdOf(game, target), Enabled = true, Assets = opened.Assets };
        }
    }

    /// <summary>
    /// Um dos mods que mudam e um dos que o jogo carrega e que ficam trazem o mesmo arquivo com outro conteúdo. Os arquivos são
    /// comparados sem passar pelo ID: duas versões no mesmo lugar de <c>~mods</c> e de <c>~mods_disabled</c> têm o mesmo.
    /// </summary>
    private static bool HasConflict(IReadOnlyList<ModPackage> changed, IReadOnlyList<ModPackage> loaded)
    {
        var others = loaded.SelectMany(m => m.Assets).ToLookup(a => a.GamePath, a => a.ContentHash, StringComparer.OrdinalIgnoreCase);
        // Sem o hash de um dos dois, não dá para dizer que são iguais.
        return changed.SelectMany(m => m.Assets).Any(a => others[a.GamePath].Any(hash => hash is null || hash != a.ContentHash));
    }

    /// <summary>Os avisos de instalar mods baixados.</summary>
    /// <param name="entering">Os que entram, com o ID do lugar em que vão ficar e os arquivos já extraídos.</param>
    /// <param name="leaving">Os instalados que o usuário mandou desligar.</param>
    /// <param name="asked">Os que continuam ligados e aparecem à parte, para o usuário escolher: deles, não é preciso avisar.</param>
    /// <param name="mods">Todos os mods da instalação, como estão agora.</param>
    public async Task<IReadOnlyList<string>> FindInstallNotesAsync(
        IReadOnlyList<ModPackage> entering, IReadOnlyList<ModPackage> leaving, IReadOnlyList<ModPackage> asked, IReadOnlyList<ModPackage> mods, CancellationToken cancellation = default)
    {
        var gone = leaving.Select(m => m.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var staying = mods.Where(m => m.Enabled && !gone.Contains(m.Id)).ToList();
        var off = mods.Where(m => !m.Enabled).ToList();
        List<ModPackage> after = [.. staying, .. entering];
        var provided = after.SelectMany(PackagesOf).ToHashSet();
        var others = after.Where(m => !asked.Contains(m, ReferenceEqualityComparer.Instance)).ToList();
        return
        [
            .. await FindStrandedAsync(leaving, after, provided, cancellation),
            .. await FindNeedsAsync(entering, off, provided, cancellation),
            .. DescribePackages(entering, leaving, staying, off),
            .. entering.SelectMany(m => DescribeRivals(m, others)),
        ];
    }

    /// <summary>
    /// Em que arquivos deixa de valer o mesmo mod quando as pastas mudam de nome: entre mods com o mesmo final, vale o que
    /// vem primeiro em ordem alfabética, e a pasta conta antes do nome do arquivo.
    /// </summary>
    /// <param name="mods">Todos os mods da instalação, como estão antes do plano.</param>
    public static IReadOnlyList<string> FindFolderNotes(GameLayout game, SwitchPlan plan, IReadOnlyList<ModPackage> mods)
    {
        var targets = plan.Moves.ToDictionary(m => m.Source, m => m.Target, StringComparer.OrdinalIgnoreCase);
        var before = mods.Where(m => m.Enabled && m.Assets.Count > 0).ToList();
        var after = before.Select(m => m.Files.Select(targets.GetValueOrDefault).FirstOrDefault(t => t is not null) is { } target ? m with { Id = IdOf(game, target) } : m).ToList();
        var original = after.Zip(before).ToDictionary<(ModPackage First, ModPackage Second), object, ModPackage>(p => p.First, p => p.Second, ReferenceEqualityComparer.Instance);
        var winners = Inventory.OverlapsOf(before).ToDictionary(e => e.GamePath, e => LoadOrder.Of(e).Winner, StringComparer.OrdinalIgnoreCase);
        var overlaps = Inventory.OverlapsOf(after);
        var (lossesBefore, lossesAfter) = (LoadOrder.LossesOf(Inventory.OverlapsOf(before)), LoadOrder.LossesOf(overlaps));
        var changes = overlaps.Where(e => !IsSame(e)).Select(e => (Before: winners[e.GamePath], After: LoadOrder.Of(e)))
            .Where(c => c.Before is not null && (c.After.Winner is null || !ReferenceEquals(original[c.After.Winner], c.Before))).ToList();
        return
        [
            .. from change in changes
               group change by (change.Before, change.After.Winner, change.After.Doubt) into same
               orderby same.Count() descending, same.Key.Before!.Label
               let loser = after.Find(m => ReferenceEquals(original[m], same.Key.Before))!
               let isIdle = lossesAfter.GetValueOrDefault(loser.Id)?.HasNoEffect == true && lossesBefore.GetValueOrDefault(same.Key.Before!.Id)?.HasNoEffect != true
               select same.Key.Winner is { } winner
                   ? Plural(
                       same.Count(), "For {0} file, the game now uses {1} instead of {2}, because of the order of the folders.",
                       "For {0} files, the game now uses {1} instead of {2}, because of the order of the folders.", winner.Label, loser.Label) + (isIdle ? " " + Tr($"{loser.Label} no longer has any effect in the game.") : "")
                   : Plural(
                       same.Count(), "For {0} file, there's no longer a way to tell whether the game uses {1}: {2}.",
                       "For {0} files, there's no longer a way to tell whether the game uses {1}: {2}.", loser.Label, same.Key.Doubt),
        ];
    }

    /// <summary>O ID de um mod em <c>~mods</c>, pelo lugar de um dos arquivos dele.</summary>
    private static string IdOf(GameLayout game, string file) => Path.ChangeExtension(GameLayout.RelativeTo(game.Mods, file), null).Replace('\\', '/');

    /// <summary>Os mods que continuam ligados e usam um arquivo que só um dos que saem traz.</summary>
    private async Task<IReadOnlyList<string>> FindStrandedAsync(IReadOnlyList<ModPackage> leaving, IReadOnlyList<ModPackage> after, HashSet<ulong> provided, CancellationToken cancellation)
    {
        if (leaving.Count == 0) return [];
        var index = await gameIndex(cancellation);
        // O que o jogo também tem só volta a ser o do jogo, que é o que se quer ao desligar um mod.
        var lost = leaving.Select(m => (Mod: m, Packages: PackagesOf(m).Where(p => !provided.Contains(p) && index.FilePathOf(p) is null).ToHashSet())).Where(l => l.Packages.Count > 0).ToList();
        if (lost.Count == 0) return [];
        var used = new IReadOnlySet<ulong>[after.Count];
        await Parallel.ForEachAsync(Enumerable.Range(0, after.Count), new ParallelOptions { MaxDegreeOfParallelism = Parallelism, CancellationToken = cancellation }, async (i, token) => used[i] = await ImportsOfAsync(after[i], token));
        var notes = new List<string>();
        foreach (var (mod, packages) in lost)
        {
            var users = after.Where((_, i) => used[i].Overlaps(packages)).Select(m => m.Label).ToList();
            if (users.Count == 0) continue;
            notes.Add(Plural(
                users.Count, "{2}, which is still on, uses files from {1} that the game doesn't have. Without them, it may look broken.",
                "{0} mods that are still on use files from {1} that the game doesn't have: {2}. Without them, they may look broken.", mod.Label, ToggleText.Some(users)));
        }
        return notes;
    }

    /// <summary>
    /// Os mods desligados de que um dos que entram precisa. Se ninguém tem o arquivo, não há o que dizer: vários trajes citam
    /// uma física que o autor não incluiu, e é assim que eles sempre funcionaram.
    /// </summary>
    private async Task<IReadOnlyList<string>> FindNeedsAsync(IReadOnlyList<ModPackage> entering, IReadOnlyList<ModPackage> off, HashSet<ulong> provided, CancellationToken cancellation)
    {
        var notes = new List<string>();
        foreach (var mod in entering)
        {
            var missing = (await ImportsOfAsync(mod, cancellation)).Where(p => !provided.Contains(p)).ToHashSet();
            if (missing.Count == 0) continue;
            var index = await gameIndex(cancellation);
            missing.RemoveWhere(p => index.FilePathOf(p) is not null);
            var owners = off.Select(o => (Name: o.Label, Packages: PackagesOf(o).Where(missing.Contains).ToHashSet())).Where(o => o.Packages.Count > 0).ToList();
            if (owners.Count == 0) continue;
            // Duas versões do mesmo mod trazem os mesmos arquivos, e basta uma.
            var found = owners.SelectMany(o => o.Packages).ToHashSet();
            var enough = owners.Where(o => o.Packages.Count == found.Count).ToList();
            var names = (enough.Count > 0 ? enough : owners).Select(o => o.Name).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
            notes.Add(names.Count == 1 ? Tr($"{mod.Label} uses files from {names[0]}, which is off. Turn {names[0]} on too, or {mod.Label} may look broken.")
                : enough.Count > 0 ? Tr($"{mod.Label} uses files from one of these mods, which are off: {AnyOf(names)}. Without one of them, it may look broken.")
                : Tr($"{mod.Label} uses files from other mods, which are off: {ListOf(names)}. Without them, it may look broken."));
        }
        return notes;
    }

    /// <summary>Um pacote do SBModKit traz as mudanças dos mods de que foi feito: com os dois ligados, elas não se somam.</summary>
    private static IEnumerable<string> DescribePackages(IReadOnlyList<ModPackage> entering, IReadOnlyList<ModPackage> leaving, IReadOnlyList<ModPackage> staying, IReadOnlyList<ModPackage> off)
    {
        foreach (var mod in leaving)
        {
            if (InputsOf(mod) is not { } inputs || staying.Concat(entering).Any(m => inputs.Contains(m.Fingerprint))) continue;
            var parts = off.Where(m => inputs.Contains(m.Fingerprint)).Select(m => m.Label).ToList();
            if (parts.Count == 0) continue;
            yield return Plural(
                parts.Count, "{1} has the changes of {2}, and without it they no longer apply either. To use that mod on its own, turn it on.",
                "{1} has the changes of {2}, and without it they no longer apply either. To use those mods separately, turn them on.", mod.Label, ToggleText.Some(parts));
        }
        if (entering.Count == 0) yield break;
        foreach (var mod in entering)
        {
            if (InputsOf(mod) is not { } inputs) continue;
            var parts = staying.Concat(entering).Where(m => inputs.Contains(m.Fingerprint)).Select(m => m.Label).ToList();
            if (parts.Count == 0) continue;
            yield return Plural(
                parts.Count, "{1} already has the changes of {2}. With both on, they don't add up: turn off the separate mod.",
                "{1} already has the changes of {2}. With all of them on, they don't add up: turn off the separate mods.", mod.Label, ToggleText.Some(parts));
        }
        foreach (var package in staying)
        {
            if (InputsOf(package) is not { } inputs) continue;
            foreach (var part in entering.Where(m => inputs.Contains(m.Fingerprint))) yield return Tr($"{part.Label} is already part of {package.Label}, which is on. With both on, the changes don't add up.");
        }
    }

    /// <summary>Quem vai valer nos arquivos que o mod e outro ligado trazem com conteúdo diferente.</summary>
    private static IEnumerable<string> DescribeRivals(ModPackage mod, IReadOnlyList<ModPackage> after)
    {
        var files = mod.Assets.Select(a => a.GamePath).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        var entries = Inventory.OverlapsOf(after.Where(m => m.Assets.Count > 0)).Where(e => e.ProvidedBy.Contains(mod, ReferenceEqualityComparer.Instance)).Select(e => (Entry: e, LoadOrder.Of(e).Winner)).ToList();
        var lost = entries.Where(e => e.Winner is not null && !ReferenceEquals(e.Winner, mod)).ToList();
        if (files > 0 && lost.Count == files)
        {
            yield return Plural(
                files, "{1} won't have any effect: for its only file, the game uses {2}.", "{1} won't have any effect: for all of its {0} files, the game uses {2}.", mod.Label, Winners(lost.Select(l => l.Winner!)));
            yield break;
        }
        // Com o mesmo conteúdo nos dois, tanto faz qual deles vale.
        entries.RemoveAll(e => IsSame(e.Entry));
        lost.RemoveAll(e => IsSame(e.Entry));
        if (lost.Count > 0) yield return Tr($"For {lost.Count} of the {files} files in {mod.Label}, the game keeps using {Winners(lost.Select(l => l.Winner!))}.");
        var won = entries.Where(e => ReferenceEquals(e.Winner, mod)).ToList();
        if (won.Count > 0)
        {
            var replaced = won.SelectMany(e => e.Entry.ProvidedBy.Where(m => !ReferenceEquals(m, mod)) is var others && LoadOrder.Of([.. others], [e.Entry.GamePath]).Winner is { } previous ? [previous] : others);
            yield return Plural(
                won.Count, "For {0} file, the game now uses {1} instead of another mod: {2}.", "For {0} files, the game now uses {1} instead of another mod: {2}.", mod.Label, ToggleText.Some(replaced.Select(m => m.Label)));
        }
        var unsure = entries.Count(e => e.Winner is null);
        if (unsure == 0) yield break;
        yield return Plural(
            unsure, "For {0} file that another active mod also has, there's no way to tell whether the game will use {1}.",
            "For {0} files that another active mod also has, there's no way to tell whether the game will use {1}.", mod.Label);
    }

    private static string Winners(IEnumerable<ModPackage> winners)
    {
        var names = winners.Select(w => w.Label).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return names.Count == 1 ? Tr($"{names[0]}##the mod") : ToggleText.Some(names);
    }

    private static bool IsSame(AssetEntry entry)
    {
        var hashes = entry.ProvidedBy.Select(m => m.Assets.First(a => a.GamePath.Equals(entry.GamePath, StringComparison.OrdinalIgnoreCase)).ContentHash).Distinct().ToList();
        return hashes is [not null];
    }

    private static IEnumerable<ulong> PackagesOf(ModPackage mod) => mod.Assets.Select(a => a.PackageId).OfType<ulong>();

    private async Task<IReadOnlySet<ulong>> ImportsOfAsync(ModPackage mod, CancellationToken cancellation)
    {
        try
        {
            return mod.Kind is ModKind.Zen or ModKind.LogicMod ? await importsOf(mod, cancellation) : new HashSet<ulong>();
        }
        catch (Exception e) when (e is ToolchainException or WorkspaceException or IOException)
        {
            // A lista de mods já diz que este não pôde ser lido; ele não esconde o aviso sobre os outros.
            return new HashSet<ulong>();
        }
    }

    /// <summary>As impressões digitais dos mods de que o pacote foi feito; nulo se o mod não é um pacote do SBModKit.</summary>
    private static HashSet<string>? InputsOf(ModPackage mod)
    {
        var file = new[] { "", GameLayout.DisabledSuffix }.Select(s => Path.Combine(mod.Folder, BuildManifest.FileName + s)).FirstOrDefault(File.Exists);
        if (file is null) return null;
        try
        {
            var manifest = BuildManifest.Load(file);
            return manifest.Package.Equals(mod.Name, StringComparison.OrdinalIgnoreCase) ? [.. manifest.Inputs.Select(i => i.Fingerprint)] : null;
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            // Outro programa também pode ter um manifest.json; não é um pacote daqui.
            return null;
        }
    }
}

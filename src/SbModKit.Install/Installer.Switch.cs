using System.Globalization;
using SbModKit.Core;
using SbModKit.Core.Domain;

namespace SbModKit.Install;

/// <summary>
/// A troca de perfil: deixa <c>~mods</c> como ela estava quando o perfil foi guardado. Cada mod é achado pelo conteúdo e
/// volta para o lugar exato que tinha; o que está ligado e não é do perfil vai para <c>~mods_disabled</c>. Só move
/// arquivos. O que não é um mod em pak, como um zip, um texto ou uma imagem, fica onde está. Se o usuário mandou procurar
/// nos downloads os mods que faltam, os achados são copiados para o lugar deles na mesma troca.
/// </summary>
public sealed partial class Installer
{
    /// <summary>O papel do manifesto de um pacote entre os arquivos dele; o dos outros é a extensão.</summary>
    private const string ManifestRole = "manifesto";

    /// <summary>Um mod em pak e os arquivos que andam com ele, pelo papel de cada um.</summary>
    private sealed record Unit(ModPackage Mod, bool IsInMods, IReadOnlyDictionary<string, string> Files)
    {
        /// <summary>O jogo o carrega: o .pak não tem o final que o esconde. O manifesto não conta, porque o jogo não o lê.</summary>
        public bool IsLoaded => !GameLayout.IsDisabledName(Files[".pak"]);
    }

    /// <summary>Guarda como <c>~mods</c> está agora.</summary>
    /// <param name="mods">Todos os mods do inventário, lidos agora.</param>
    public ModProfile Capture(string name, IReadOnlyList<ModPackage> mods)
    {
        EnsureNothingInterrupted();
        return new ModProfile
        {
            Name = name.Trim(),
            SavedAt = DateTimeOffset.Now,
            Mods = [.. UnitsOf(mods, FilesPresent()).Where(u => u.IsInMods)
                .Select(u => new ProfileMod(u.Mod.Id, u.Mod.Fingerprint, [.. u.Files.Values.Select(InMods).Order(StringComparer.Ordinal)]))
                .OrderBy(m => m.Id, StringComparer.OrdinalIgnoreCase)],
            EmptyFolders = Directory.Exists(game.Mods)
                ? [.. Directory.GetDirectories(game.Mods, "*", SearchOption.AllDirectories).Where(d => !Directory.EnumerateFileSystemEntries(d).Any()).Select(InMods).Order(StringComparer.Ordinal)]
                : [],
        };
    }

    /// <summary>O que é preciso mover para <c>~mods</c> ficar como o perfil guardou. Não toca em nada.</summary>
    /// <param name="mods">Todos os mods do inventário, lidos agora.</param>
    /// <param name="downloaded">Mods de arquivos baixados que entram no lugar dos que faltam. Um que não falta mais é deixado de lado.</param>
    /// <exception cref="InstallException">
    /// Uma troca ou uma instalação foi interrompida, ou há outro arquivo no lugar de um dos mods.
    /// </exception>
    public SwitchPlan PlanSwitch(ModProfile profile, IReadOnlyList<ModPackage> mods, IReadOnlyList<DownloadedMod>? downloaded = null)
    {
        EnsureNothingInterrupted();
        var present = FilesPresent();
        var units = UnitsOf(mods, present);
        var (found, changed, missing) = Match(profile, units);
        var kept = found.Select(f => f.Unit).ToHashSet<Unit>(ReferenceEqualityComparer.Instance);

        var steps = new List<InstallStep>();
        var switched = new List<SwitchedMod>();
        // Quem sai, sai antes: um mod que entra pode ir para o lugar dele.
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var unit in units.Where(u => u.IsInMods && u.Mod.Enabled && !kept.Contains(u)))
        {
            steps.AddRange(Disable(unit.Mod.Id, [.. unit.Files.Values], DisableMethod.Move, taken, hashes: null, present.Contains));
            switched.Add(new SwitchedMod(unit.Mod.Id, SwitchChange.Leaves));
        }

        var vacated = steps.Select(s => s.Source).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var last = new List<InstallStep>();
        foreach (var (mod, unit) in found)
        {
            var moves = TargetsOf(profile, mod, unit.Files).Where(t => !t.Target.Equals(t.Source, StringComparison.OrdinalIgnoreCase)).ToList();
            foreach (var (source, target) in moves) AddMove(mod.Id, source, target, steps, last, vacated, present);
            if (moves.Count > 0) switched.Add(new SwitchedMod(mod.Id, (unit.Mod.Enabled, mod.IsOn) switch { (false, true) => SwitchChange.Enters, (true, false) => SwitchChange.Leaves, _ => SwitchChange.Moves }));
        }
        steps.AddRange(last);
        // As cópias por último: o lugar de cada uma já está livre, e, se uma falhar, só há movimentos a desfazer.
        var arriving = (downloaded ?? []).Where(d => missing.Remove(d.Source.Mod)).ToList();
        // Se as pastas ganharam o nome dos mods depois que o perfil foi guardado, as cópias não trazem de volta as de antes.
        var isRenamed = found.Any(f => !profile.Mods.Contains(f.Mod));
        foreach (var (source, title, files, _) in arriving)
        {
            foreach (var file in files.Keys) game.EnsureOutside(file);
            var mod = profile.Mods.First(m => m.IsOn && m.Id == source.Mod);
            var places = TargetsOf(profile, isRenamed ? InNewFolder(mod, title, steps, present) : mod, files.Keys.ToDictionary(RoleOf));
            steps.AddRange(places.Select(p => new InstallStep(StepKind.Copy, source.Mod, p.Source, p.Target, files[p.Source])));
            switched.Add(new SwitchedMod(source.Mod, SwitchChange.Enters));
        }
        if (FirstOccupied(steps, present) is { } blocked) throw new InstallException(Tr($"Can't switch to the profile {profile.Name}: there's already another file in {blocked.Target}. Move it out of there first."));

        var stay = profile.EmptyFolders.Select(f => FullPath(profile, f));
        return new SwitchPlan
        {
            Profile = profile.Name, Steps = steps, Mods = switched, Missing = missing, Changed = changed, Downloads = [.. arriving.Select(d => d.Source)],
            EmptyFolders = WillBeEmpty([.. FoldersLeftBy(steps).Except(stay, StringComparer.OrdinalIgnoreCase)], steps),
        };
    }

    /// <summary>Acrescenta a um plano o passo que leva um arquivo ao lugar dele.</summary>
    /// <param name="last">Os passos que vão para o fim do plano.</param>
    /// <param name="vacated">Os lugares de que os passos já tiraram o arquivo.</param>
    private static void AddMove(string mod, string source, string target, List<InstallStep> steps, List<InstallStep> last, HashSet<string> vacated, HashSet<string> present)
    {
        if (vacated.Contains(target) || !present.Contains(target))
        {
            steps.Add(new InstallStep(StepKind.Move, mod, source, target));
        }
        else
        {
            // O lugar é de um mod que ainda vai sair dali, talvez para o lugar deste: ele espera com um nome que o jogo não lê.
            steps.Add(new InstallStep(StepKind.Move, mod, source, target + TempSuffix));
            last.Add(new InstallStep(StepKind.Move, mod, target + TempSuffix, target));
        }
        vacated.Add(source);
    }

    /// <summary>Executa a troca. Se algo falhar no meio, devolve tudo ao lugar.</summary>
    /// <param name="confirmation">O código do plano (<see cref="SwitchPlan.Code"/>), dado pelo usuário.</param>
    /// <returns>Caminho do registro, com que a troca pode ser desfeita.</returns>
    public string Switch(SwitchPlan plan, string confirmation)
    {
        if (plan.IsUndo) throw new InvalidOperationException(Tr($"A plan from {nameof(PlanSwitchBack)} is executed by {nameof(SwitchBack)}."));
        if (confirmation != plan.Code) throw new InstallException(Tr("The confirmation doesn't match this plan. Check the plan and confirm again."));
        if (plan.Steps.Count == 0) throw new InstallException(plan.IsFolders ? Tr("There's nothing to move: each mod's folder already has its name.") : plan.IsToggle ? Tr("There's nothing to move: the mods are already as you asked.") : Tr($"There's nothing to move: the active mods are already the ones in the profile {plan.Profile}."));
        var what = plan.IsFolders ? Tr("Changing the folder names") : plan.IsToggle ? Tr("Turning mods on and off") : Tr("Switching profiles");
        var started = DateTimeOffset.Now;
        Directory.CreateDirectory(recordsFolder);
        var path = Free(Path.Combine(recordsFolder, $"{started.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture)} {(plan.IsFolders ? "pastas" : plan.IsToggle ? "ligar e desligar" : plan.Profile)}"), SwitchRecord.FileSuffix);
        var record = new SwitchRecord { Profile = plan.Profile, IsFolders = plan.IsFolders, Rename = plan.Rename, StartedAt = started, Steps = plan.Steps, Mods = plan.Mods, Downloads = plan.Downloads, CreatedFolders = FoldersCreatedBy(plan.Steps) };
        // Antes do primeiro passo: se a energia cair no meio, o registro diz o que desfazer.
        record.Save(path);
        if (RunAll(plan.Steps) is ({ } e, var stuck))
        {
            if (stuck is not null) throw new InstallException(Tr($"{what} failed ({e.Message}), and not everything could be put back ({stuck.Message}). Close the game and undo it."), e);
            (record with { UndoneAt = DateTimeOffset.Now }).Save(path);
            RemoveEmptyFolders(record.CreatedFolders);
            throw new InstallException(Tr($"{what} failed and was undone: {e.Message} If the game is open, close it and try again."), e);
        }
        RemoveEmptyFolders(plan.EmptyFolders);
        (record with { FinishedAt = DateTimeOffset.Now }).Save(path);
        return path;
    }

    /// <summary>As trocas de perfil, os mods avulsos ligados e desligados e as pastas que mudaram de nome neste jogo, da mais nova para a mais antiga.</summary>
    public IReadOnlyList<(string Path, SwitchRecord Record)> Switches() => Directory.Exists(recordsFolder)
        ? [.. Directory.GetFiles(recordsFolder, "*" + SwitchRecord.FileSuffix).Select(f => (Path: f, Record: SwitchRecord.Load(f)))
            .Where(s => s.Record.Steps.Any(t => game.Contains(t.Target)))
            .OrderByDescending(s => s.Record.StartedAt)]
        : [];

    /// <summary>
    /// A última troca que não foi desfeita; nula se não há. Uma que parou antes do primeiro passo, ou que voltou inteira e
    /// só não chegou a anotar o fim, não mexeu em nada, e não conta.
    /// </summary>
    public (string Path, SwitchRecord Record)? LastSwitch() =>
        Switches().Where(s => s.Record.UndoneAt is null && (s.Record.FinishedAt is not null || CountDone(s.Record) != 0)).Select(s => ((string, SwitchRecord)?)s).FirstOrDefault();

    /// <summary>
    /// O que desfazer uma troca faria: cada arquivo volta para onde estava. Só vale para a mais recente, porque as outras já
    /// foram mexidas por ela; para voltar a um conjunto mais antigo, troca-se para o perfil dele. Serve também para uma
    /// que foi interrompida: só o que ela chegou a mover volta. O que ela copiou de um download sai do jogo, se o arquivo
    /// baixado ainda o guarda.
    /// </summary>
    /// <param name="readsArchives">Confere o conteúdo dos arquivos baixados. Eles podem ser grandes: para só mostrar a última troca numa lista, basta que existam.</param>
    public SwitchPlan PlanSwitchBack(string recordPath, bool readsArchives = true)
    {
        var record = SwitchRecord.Load(recordPath);
        if (record.UndoneAt is not null) throw new InstallException(Tr($"This switch was already undone on {record.UndoneAt:yyyy-MM-dd HH:mm}."));
        EnsureNoInterruptedInstall();
        if (LastSwitch()?.Path is { } latest && !Path.GetFullPath(recordPath).Equals(Path.GetFullPath(latest), StringComparison.OrdinalIgnoreCase))
        {
            throw new InstallException(Tr("Only the last change to the active mods can be undone. To go back to an older set, switch to its profile."));
        }
        // Um registro editado à mão não consegue apontar outra pasta.
        if (record.Steps.Any(s => !IsModFile(s.Target) || !(s.Kind == StepKind.Move ? IsModFile(s.Source) : s.Kind == StepKind.Copy && record.Downloads.Any(d => d.Mod == s.Mod)))) throw new InstallException(Tr($"{recordPath} points outside the mod folders."));
        if (CountDone(record) is not { } done) throw new InstallException(Tr($"Can't undo {record.Subject}: the mods' files were moved after it. Turn the mods you want on and off, or switch profiles."));
        if (done == 0) throw new InstallException(Tr("There's nothing to undo: the files are already where they were."));
        List<InstallStep> steps = [.. record.Steps.Take(done).Reverse().Select(Undoing)];
        var touched = steps.Select(s => s.Mod).ToHashSet(StringComparer.Ordinal);
        var copied = record.Downloads.Where(d => steps.Any(s => s.Kind == StepKind.Delete && s.Mod == d.Mod)).ToList();
        if (copied.DistinctBy(d => d.Archive).FirstOrDefault(d => !(readsArchives ? IsSame(d.Archive, d.ArchiveSha256) : File.Exists(d.Archive))) is { } lost)
        {
            var reason = Tr($"Can't undo {record.Subject}: {lost.Mod[(lost.Mod.LastIndexOf('/') + 1)..]} came from {lost.Archive}, which is no longer there as it was, and undoing would delete the only copy of it from the game.");
            throw new InstallException($"{reason} {(record.FinishedAt is null ? Tr("Put the file back.") : Tr("Put the file back, or switch profiles: then the mod goes to ~mods_disabled."))}");
        }
        return new SwitchPlan
        {
            Profile = record.Profile, IsFolders = record.IsFolders, Rename = record.Rename is { } name ? name with { From = name.To, To = name.From } : null, IsUndo = true, Steps = steps, Downloads = copied, EmptyFolders = WillBeEmpty(record.CreatedFolders, steps),
            Mods = [.. record.Mods.Where(m => touched.Contains(m.Mod)).Select(m => m with { Change = m.Change switch { SwitchChange.Leaves => SwitchChange.Enters, SwitchChange.Enters => SwitchChange.Leaves, var same => same } })],
        };
    }

    /// <param name="confirmation">O código do plano de <see cref="PlanSwitchBack"/>.</param>
    public void SwitchBack(string recordPath, string confirmation)
    {
        var plan = PlanSwitchBack(recordPath);
        if (confirmation != plan.Code) throw new InstallException(Tr("The confirmation doesn't match this plan. Check the plan and confirm again."));
        var created = FoldersCreatedBy(plan.Steps);
        var record = SwitchRecord.Load(recordPath);
        // Desfeita pela metade, a troca fica como uma que parou no mesmo ponto. O registro diz isso antes do primeiro
        // passo: se a energia cair no meio, desfazer de novo continua de onde parou.
        (record with { FinishedAt = null }).Save(recordPath);
        if (RunAll(plan.Steps) is ({ } e, var stuck))
        {
            if (stuck is not null) throw new InstallException(Tr($"Couldn't undo {record.Subject} ({e.Message}) or go back to how things were before ({stuck.Message}). Close the game and try to undo it again."), e);
            record.Save(recordPath);
            RemoveEmptyFolders(created);
            throw new InstallException(Tr($"Couldn't undo {record.Subject}, and nothing changed: {e.Message} If the game is open, close it and try again."), e);
        }
        // Todas as cópias do registro, e não só as do plano: uma queda de energia pode ter deixado uma pela metade, na ida, ou
        // escondida, na volta.
        FinishDeletes(record.Steps.Where(s => s.Kind == StepKind.Copy).Select(Undoing));
        foreach (var step in record.Steps.Where(s => s.Kind == StepKind.Copy)) DeleteTemp(step.Target + TempSuffix);
        (record with { UndoneAt = DateTimeOffset.Now }).Save(recordPath);
        RemoveEmptyFolders(record.CreatedFolders);
    }

    private static void DeleteTemp(string file)
    {
        try
        {
            if (File.Exists(file)) File.Delete(file);
        }
        catch (Exception e) when (IsFileProblem(e))
        {
            // Fica onde está: o jogo não o lê.
        }
    }

    /// <summary>
    /// O passo que desfaz um de uma troca: um movimento volta, e uma cópia sai do jogo. Ela não vai para <c>~mods_disabled</c>,
    /// que é só para mods desativados: antes da troca, o mod não estava no jogo.
    /// </summary>
    private static InstallStep Undoing(InstallStep step) => step.Kind == StepKind.Copy ? new InstallStep(StepKind.Delete, step.Mod, step.Target, "", step.Sha256) : Reversed(step);

    /// <summary>
    /// Que mod de agora é cada um do perfil. Primeiro os que não saíram do lugar, depois os de mesmo conteúdo, onde quer
    /// que estejam. Só então, para um que não existe mais com o conteúdo guardado, o de mesmo nome: foi atualizado.
    /// </summary>
    private (List<(ProfileMod Mod, Unit Unit)> Found, List<string> Changed, List<string> Missing) Match(ModProfile profile, IReadOnlyList<Unit> units)
    {
        // O mesmo mod pode estar em mais de um lugar, e cada cópia só serve uma vez.
        var free = units.ToList();
        var found = new List<(ProfileMod Mod, Unit Unit)>();
        // Os ligados primeiro: se só resta uma cópia de um mod que o perfil tem também desativado, ela é a ligada.
        var wanted = profile.Mods.OrderByDescending(m => m.IsOn).ToList();
        Take(m => free.Find(u => IsSame(m, u) && TargetsOf(profile, InNamedFolder(m, u), u.Files).All(t => t.Target.Equals(t.Source, StringComparison.OrdinalIgnoreCase))));
        // Antes um desativado que um ligado: este pode ser de outro mod do perfil, ou sairia à toa.
        Take(m => free.Where(u => IsSame(m, u)).OrderBy(u => u.IsInMods).ThenBy(u => u.Mod.Enabled).ThenBy(u => !IsAtSamePlace(m, u)).FirstOrDefault());

        // Um que estava desativado e não existe mais não faz falta a ninguém.
        wanted.RemoveAll(m => !m.IsOn);
        var changed = new List<string>();
        foreach (var mod in wanted.ToList())
        {
            var named = free.FindAll(u => u.Mod.Name.Equals(mod.Name, StringComparison.OrdinalIgnoreCase));
            if ((named.Find(u => u.Mod.Enabled && IsAtSamePlace(mod, u)) ?? named.Find(u => IsAtSamePlace(mod, u)) ?? (named.Count == 1 ? named[0] : null)) is not { } unit) continue;
            free.Remove(unit);
            wanted.Remove(mod);
            changed.Add(mod.Id);
            // Um que já está ligado fica onde o usuário o pôs; o lugar guardado era o da outra versão.
            found.Add((unit.Mod.Enabled ? mod with { Files = [.. unit.Files.Values.Select(InMods)] } : mod, unit));
        }
        return ([.. found.Select(f => (InNamedFolder(f.Mod, f.Unit), f.Unit))], changed, [.. wanted.Select(m => m.Id)]);

        void Take(Func<ProfileMod, Unit?> find)
        {
            foreach (var mod in wanted.ToList())
            {
                if (find(mod) is not { } unit) continue;
                free.Remove(unit);
                wanted.Remove(mod);
                found.Add((mod, unit));
            }
        }

        static bool IsSame(ProfileMod mod, Unit unit) => unit.Mod.Fingerprint == mod.Fingerprint;

        static bool IsAtSamePlace(ProfileMod mod, Unit unit) => unit.Mod.Id.Equals(mod.Id, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Para onde vai cada arquivo de um mod, para ele ficar como o perfil o guardou.</summary>
    /// <param name="files">Onde está cada arquivo dele agora, pelo papel.</param>
    private IEnumerable<(string Source, string Target)> TargetsOf(ModProfile profile, ProfileMod mod, IReadOnlyDictionary<string, string> files)
    {
        var places = mod.Files.GroupBy(RoleOf).ToDictionary(g => g.Key, g => FullPath(profile, g.First()));
        // Um arquivo que o perfil não conhece, como o .ucas de uma versão nova, fica com os outros.
        var pak = places.FirstOrDefault(p => p.Key != ManifestRole).Value ?? throw new InstallException(Tr($"The profile {profile.Name} doesn't say where the files of {mod.Id} go."));
        var active = GameLayout.ActiveName(pak);
        var stem = active[..^Path.GetExtension(active).Length];
        // O .pak por último: sem ele, o jogo não monta o resto do mod.
        foreach (var (role, source) in files.OrderBy(f => f.Key == ".pak"))
        {
            yield return (source, places.GetValueOrDefault(role) ?? (role == ManifestRole ? Path.Combine(Path.GetDirectoryName(pak)!, BuildManifest.FileName) : stem + role + (mod.IsOn ? "" : GameLayout.DisabledSuffix)));
        }
    }

    /// <summary>
    /// Os mods em pak de <c>~mods</c> e <c>~mods_disabled</c>. Os de LogicMods e os que não são paks não entram numa troca, nem
    /// os trios incompletos: o jogo não os carrega, e eles ficam onde estão.
    /// </summary>
    private List<Unit> UnitsOf(IReadOnlyList<ModPackage> mods, HashSet<string> present)
    {
        var units = new List<Unit>();
        foreach (var mod in mods.Where(m => m.IsMergeable && m.Files.Count > 0))
        {
            // Os arquivos de um mod em pak estão sempre na mesma pasta.
            var isInMods = GameLayout.IsIn(game.Mods, mod.Files[0]);
            if (!isInMods && !GameLayout.IsIn(game.DisabledMods, mod.Files[0])) continue;
            var files = mod.Files.GroupBy(RoleOf).ToDictionary(g => g.Key, g => g.First());
            if (!files.ContainsKey(".pak") || files.ContainsKey(".utoc") != files.ContainsKey(".ucas")) continue;
            if (ManifestOf(mod, present.Contains) is { } manifest) files[ManifestRole] = manifest;
            units.Add(new Unit(mod, isInMods, files));
        }
        return units;
    }

    /// <summary>
    /// Todos os arquivos das duas pastas, lidos de uma vez. No Windows, perguntar por um de cada vez leva segundos, e a tela
    /// de perfis planeja uma troca para cada um. Quem executa a troca confere de novo, arquivo por arquivo.
    /// </summary>
    private HashSet<string> FilesPresent() =>
        new[] { game.Mods, game.DisabledMods }.Where(Directory.Exists).SelectMany(f => Directory.EnumerateFiles(f, "*", SearchOption.AllDirectories)).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>O primeiro passo que poria um arquivo onde já há outro, que nenhum passo antes tira dali.</summary>
    private static InstallStep? FirstOccupied(IReadOnlyList<InstallStep> steps, HashSet<string> present)
    {
        var occupied = new HashSet<string>(present, StringComparer.OrdinalIgnoreCase);
        foreach (var step in steps)
        {
            occupied.Remove(step.Source);
            if (!occupied.Add(step.Target)) return step;
        }
        return null;
    }

    /// <summary>
    /// O manifesto de um pacote do SBModKit, que anda com ele: sozinho em <c>~mods</c>, faria o pacote parecer instalado.
    /// Nulo se o mod não é um pacote, ou se o manifesto da pasta é de outro.
    /// </summary>
    /// <param name="exists">Diz se um arquivo existe.</param>
    private static string? ManifestOf(ModPackage mod, Func<string, bool> exists)
    {
        if (mod.Files.Count == 0) return null;
        var folder = Path.GetDirectoryName(mod.Files[0])!;
        var file = new[] { "", GameLayout.DisabledSuffix }.Select(s => Path.Combine(folder, BuildManifest.FileName + s)).FirstOrDefault(exists);
        try
        {
            return file is not null && BuildManifest.Load(file).Package.Equals(mod.Name, StringComparison.OrdinalIgnoreCase) ? file : null;
        }
        catch (Exception e) when (IsFileProblem(e))
        {
            // Outro programa também pode ter um manifest.json.
            return null;
        }
    }

    private static string RoleOf(string file)
    {
        var name = GameLayout.ActiveName(Path.GetFileName(file));
        return name.Equals(BuildManifest.FileName, StringComparison.OrdinalIgnoreCase) ? ManifestRole : Path.GetExtension(name).ToLowerInvariant();
    }

    private string InMods(string path) => GameLayout.RelativeTo(game.Mods, path).Replace('\\', '/');

    /// <exception cref="InstallException">Um perfil editado à mão não consegue apontar outra pasta.</exception>
    private string FullPath(ModProfile profile, string path)
    {
        // Pelo texto, e não por GetFullPath, que no Windows iria ao disco a cada arquivo (veja OnePerFolder).
        var parts = path.Split('/');
        // O Windows tira os pontos e os espaços do fim de um nome: ".. " também voltaria uma pasta.
        return parts.All(p => p.TrimEnd('.', ' ').Length > 0 && p.IndexOfAny(['\\', ':']) < 0)
            ? Path.Combine([game.Mods, .. parts])
            : throw new InstallException(Tr($"The profile {profile.Name} points outside ~mods: {path}"));
    }

    private bool IsModFile(string path) => Path.GetDirectoryName(path) is { } folder && (GameLayout.IsIn(game.Mods, folder) || GameLayout.IsIn(game.DisabledMods, folder));

    /// <summary>
    /// Quantos passos de uma troca foram feitos, pelos arquivos que estão em cada lugar. Eles são feitos em ordem, então
    /// basta achar depois de qual deles a pasta estaria como está agora. Olhar um passo de cada vez enganaria: o destino de
    /// um mod pode estar ocupado por outro, que ainda não tinha saído.
    /// </summary>
    /// <returns>Nulo se a pasta não está como a troca a deixou.</returns>
    private static int? CountDone(SwitchRecord record)
    {
        // Como era antes: existia o que algum passo tira sem que outro o tenha posto ali.
        var places = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var step in record.Steps)
        {
            // A origem de uma cópia fica no cache, que é limpo depois da troca: ela não diz nada.
            if (step.Kind == StepKind.Move) places.TryAdd(step.Source, true);
            places.TryAdd(step.Target, false);
        }
        var now = places.Keys.ToDictionary(p => p, File.Exists, StringComparer.OrdinalIgnoreCase);
        var wrong = places.Count(p => p.Value != now[p.Key]);
        if (wrong == 0 && record.FinishedAt is null) return 0;
        for (var i = 0; i < record.Steps.Count; i++)
        {
            if (record.Steps[i].Kind == StepKind.Move) Change(record.Steps[i].Source, false);
            Change(record.Steps[i].Target, true);
            if (wrong == 0 && (record.FinishedAt is null || i == record.Steps.Count - 1)) return i + 1;
        }
        return null;

        void Change(string path, bool exists)
        {
            if (places[path] == exists) return;
            places[path] = exists;
            wrong += exists == now[path] ? -1 : 1;
        }
    }

    /// <summary>Com uma troca pela metade, nada mais pode mexer nos mods: o que ela moveu deixaria de poder voltar.</summary>
    private void EnsureNoInterruptedSwitch()
    {
        // Só a última pode estar assim, porque ela impede as seguintes. O registro de uma mais antiga que não chegou a mover
        // nada pode casar, por acaso, com o que outra deixou.
        if (LastSwitch()?.Record is { FinishedAt: null } interrupted && CountDone(interrupted) is { } done && done < interrupted.Steps.Count)
        {
            var subject = char.ToUpperInvariant(interrupted.Subject[0]) + interrupted.Subject[1..];
            throw new InstallException(Tr($"{subject}, from {interrupted.StartedAt:yyyy-MM-dd HH:mm}, was interrupted halfway. Undo it first."));
        }
    }

    /// <summary>Por que nenhuma troca pode ser feita agora: algo foi interrompido no meio. Nulo se está tudo certo.</summary>
    public string? FindInterruption()
    {
        try
        {
            EnsureNothingInterrupted();
            return null;
        }
        catch (InstallException e)
        {
            return e.Message;
        }
    }

    private void EnsureNothingInterrupted()
    {
        EnsureNoInterruptedSwitch();
        EnsureNoInterruptedInstall();
    }

    private void EnsureNoInterruptedInstall()
    {
        // Um pacote copiado pela metade pode parecer um mod inteiro. Um registro sem nada mais a desfazer não atrapalha.
        var install = Records().Select(r => r.Record).FirstOrDefault(r => r is { FinishedAt: null, UndoneAt: null } && StepsToUndo(r, backup: null).Steps.Count > 0);
        if (install is not null) throw new InstallException(Tr($"The installation of {install.Package}, from {install.StartedAt:yyyy-MM-dd HH:mm}, was interrupted halfway. Undo it first: {RollbackCommand(install.Package)}"));
    }

    /// <summary>
    /// O pacote de uma instalação, ou um dos mods de um download, que está desativado porque uma troca de perfil o tirou de
    /// <c>~mods</c>, e a pasta em que ele está; nulo se tudo está no lugar ou não existe mais.
    /// </summary>
    private (string Mod, string Folder)? FindSwitchedOff(InstallRecord record) => FindAllSwitchedOff(record).Select(f => ((string, string)?)f).FirstOrDefault();

    /// <summary>O mesmo, para todos os mods dela que estão assim.</summary>
    private IEnumerable<(string Mod, string Folder)> FindAllSwitchedOff(InstallRecord record) => record.FinishedAt is null ? []
        : Copies(record).Where(c => IsForGame(c.Target)).GroupBy(c => c.Mod, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Mod: g.Key, Folder: FindSwitchedOff([.. g]))).Where(f => f.Folder is not null).Select(f => (f.Mod, f.Folder!));

    private string? FindSwitchedOff(IReadOnlyList<InstallStep> copies)
    {
        if (copies.Any(c => File.Exists(c.Target))) return null;
        var name = Path.GetFileName(copies[0].Target) + GameLayout.DisabledSuffix;
        var folders = new[] { game.Mods, game.DisabledMods }.Where(Directory.Exists).SelectMany(f => Directory.GetFiles(f, name, SearchOption.AllDirectories)).Select(f => Path.GetDirectoryName(f)!);
        // Todos os arquivos: o .pak que o SBModKit gera é igual em todo pacote.
        return folders.FirstOrDefault(f => copies.All(c => IsSame(Path.Combine(f, Path.GetFileName(c.Target)) + GameLayout.DisabledSuffix, c.Sha256)));
    }
}

using SbModKit.Core;
using SbModKit.Core.Domain;

namespace SbModKit.Install;

/// <summary>O nome que o usuário deu a um mod ou pacote muda.</summary>
/// <param name="File">O nome dos arquivos dele, sem extensão.</param>
/// <param name="From">O nome dado antes; nulo se nenhum.</param>
/// <param name="To">O nome dado agora; nulo para voltar ao da página do Nexus ou ao do arquivo.</param>
public sealed record NameChange(string File, string? From, string? To);

/// <summary>
/// A pasta de cada mod tem o nome com que ele aparece no programa. Mudar o nome da pasta é uma troca como a de perfil: só
/// move arquivos, nenhum deles muda de nome, é executada por <see cref="Switch"/> e desfeita por
/// <see cref="PlanSwitchBack"/>.
/// </summary>
public sealed partial class Installer
{
    /// <summary>Um arquivo dentro de uma das pastas de mods.</summary>
    /// <param name="Root"><c>~mods</c>, <c>~mods_disabled</c> ou a pasta que separa as cópias dentro dela.</param>
    /// <param name="Path">O resto do caminho, com <c>/</c>.</param>
    private readonly record struct Spot(string Root, string Path)
    {
        public string FullPath => System.IO.Path.Combine([Root, .. Path.Split('/')]);

        /// <summary>O mesmo arquivo com outra primeira pasta; um que está solto ganha uma.</summary>
        public Spot In(string folder) => this with { Path = $"{folder}/{(ModFolder.TopOf(Path) is { } top ? Path[(top.Length + 1)..] : Path)}" };
    }

    /// <summary>O programa pode dar à pasta deste mod o nome dele, e ela ainda tem outro.</summary>
    public static bool IsInOtherFolder(ModPackage mod)
    {
        var files = mod.Files.Select(RoleOf).ToHashSet();
        return mod.IsMergeable && files.Contains(".pak") && files.Contains(".utoc") == files.Contains(".ucas") && !ModFolder.Is(WithoutCopyFolder(mod.Id), mod.Title);
    }

    /// <summary>
    /// O que é preciso mover para a pasta de cada mod, ligado ou desligado, ter o nome dele. As subpastas continuam, e os
    /// outros arquivos da pasta, como um texto de instruções, vão junto se todos os mods dela vão para o mesmo lugar. Não
    /// toca em nada.
    /// </summary>
    /// <param name="mods">Todos os mods do inventário, lidos agora, com o nome que cada um tem ou vai ter.</param>
    /// <param name="rename">A mudança de nome que pede a da pasta: só os mods com este nome de arquivo se movem.</param>
    /// <exception cref="InstallException">Uma troca ou uma instalação foi interrompida.</exception>
    public SwitchPlan PlanFolders(IReadOnlyList<ModPackage> mods, NameChange? rename = null)
    {
        EnsureNothingInterrupted();
        var present = FilesPresent();
        var units = UnitsOf(mods, present).Select(u => (Unit: u, Files: u.Files.OrderBy(f => f.Key == ".pak").Select(f => SpotOf(f.Value)).ToList())).ToList();
        var moving = units.Where(u => (rename is null || u.Unit.Mod.Name.Equals(rename.File, StringComparison.OrdinalIgnoreCase)) && !ModFolder.Is(u.Files[0].Path, u.Unit.Mod.Title)).ToList();

        // O lugar de quem se move fica livre.
        var leaving = moving.SelectMany(u => u.Files).Select(f => f.FullPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var occupied = present.Where(f => !leaving.Contains(f)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var targets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var folders = new Dictionary<Unit, string>(ReferenceEqualityComparer.Instance);
        // Os que dividem uma pasta e têm o mesmo nome continuam juntos.
        foreach (var group in moving.OrderBy(u => u.Unit.Mod.Id, StringComparer.OrdinalIgnoreCase)
                     .GroupBy(u => (Root: u.Files[0].Root.ToUpperInvariant(), Top: ModFolder.TopOf(u.Files[0].Path)?.ToUpperInvariant(), Name: ModFolder.NameFor(u.Unit.Mod.Title).ToUpperInvariant())))
        {
            var files = group.SelectMany(u => u.Files).ToList();
            var name = ModFolder.NameFor(group.First().Unit.Mod.Title);
            for (var n = 1; ; n++)
            {
                var folder = ModFolder.Numbered(name, n);
                var places = files.Select(f => f.In(folder)).ToList();
                if (places.Any(p => occupied.Contains(p.FullPath))) continue;
                for (var i = 0; i < files.Count; i++) targets[files[i].FullPath] = places[i].FullPath;
                occupied.UnionWith(places.Select(p => p.FullPath));
                foreach (var (unit, _) in group) folders[unit] = folder;
                break;
            }
        }

        var steps = new List<InstallStep>();
        var last = new List<InstallStep>();
        var vacated = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (unit, files) in moving)
        {
            foreach (var file in files) AddMove(unit.Mod.Id, file.FullPath, targets[file.FullPath]);
        }
        var own = units.SelectMany(u => u.Files).Select(f => f.FullPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var companions = units.SelectMany(u => FoldersOf(u.Files[0].FullPath).Select(f => (Folder: f, u.Unit))).ToLookup(f => f.Folder, f => f.Unit, StringComparer.OrdinalIgnoreCase);
        foreach (var file in present.Where(f => !own.Contains(f)).Order(StringComparer.Ordinal))
        {
            var spot = SpotOf(file);
            // Os mods da pasta em que ele está ou, se ela não tem nenhum, os da que a contém.
            if (FoldersOf(file).Where(f => f.Length > spot.Root.Length).Select(f => companions[f].ToList()).FirstOrDefault(u => u.Count > 0) is not { } near) continue;
            if (near.Select(u => folders.GetValueOrDefault(u)).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is not [{ } folder]) continue;
            // Se dois textos têm o mesmo nome, o segundo fica onde está: nenhum arquivo muda de nome.
            var target = spot.In(folder).FullPath;
            if (occupied.Add(target)) AddMove(near[0].Mod.Id, file, target);
        }
        steps.AddRange(last);
        return new SwitchPlan
        {
            Profile = "", IsFolders = true, Rename = rename, Steps = steps, Mods = [.. moving.Select(u => new SwitchedMod(u.Unit.Mod.Id, SwitchChange.Moves))],
            EmptyFolders = WillBeEmpty(FoldersLeftBy(steps), steps),
        };

        void AddMove(string mod, string source, string target) => Installer.AddMove(mod, source, target, steps, last, vacated, present);
    }

    private Spot SpotOf(string file)
    {
        if (GameLayout.IsIn(game.Mods, file)) return new Spot(game.Mods, InMods(file));
        var path = GameLayout.RelativeTo(game.DisabledMods, file).Replace('\\', '/');
        var rest = WithoutCopyFolder(path);
        return new Spot(rest.Length == path.Length ? game.DisabledMods : Path.Combine(game.DisabledMods, path[..^(rest.Length + 1)]), rest);
    }

    /// <summary>
    /// O lugar de um mod do perfil. Se a pasta em que ele está já tem o nome dele, é ela que vale, e não a guardada: o nome
    /// pode ter mudado depois que o perfil foi guardado.
    /// </summary>
    private ProfileMod InNamedFolder(ProfileMod mod, Unit unit)
    {
        var now = SpotOf(unit.Files[".pak"]).Path;
        if (!ModFolder.Is(now, unit.Mod.Title) || ModFolder.TopOf(now)!.Equals(ModFolder.TopOf(mod.Files[0]), StringComparison.OrdinalIgnoreCase)) return mod;
        return mod with { Files = [.. mod.Files.Select(f => now[..(now.LastIndexOf('/') + 1)] + f[(f.LastIndexOf('/') + 1)..])] };
    }

    /// <summary>O lugar de um mod do perfil que ainda vai ser copiado para o jogo: o guardado, com o nome do mod na primeira pasta.</summary>
    /// <param name="steps">O que a troca faz antes da cópia.</param>
    private ProfileMod InNewFolder(ProfileMod mod, string title, List<InstallStep> steps, HashSet<string> present)
    {
        if (ModFolder.Is(mod.Files[0], title)) return mod;
        var left = steps.Select(s => s.Source).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var taken = present.Where(f => !left.Contains(f)).Concat(steps.Select(s => s.Target)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (var n = 1; ; n++)
        {
            List<Spot> files = [.. mod.Files.Select(f => new Spot(game.Mods, f).In(ModFolder.Numbered(ModFolder.NameFor(title), n)))];
            if (!files.Any(f => taken.Contains(f.FullPath))) return mod with { Files = [.. files.Select(f => f.Path)] };
        }
    }

    /// <summary>
    /// Os caminhos de um registro de instalação como estão agora. As trocas feitas depois dela, inclusive as que mudaram o
    /// nome de uma pasta, levaram os arquivos para outro lugar, e é de lá que eles saem ou voltam ao desfazê-la.
    /// </summary>
    private InstallRecord Located(InstallRecord record) => Located(record, Switches());

    /// <inheritdoc cref="Located(InstallRecord)"/>
    /// <param name="switches">As trocas de <see cref="Switches"/>, já lidas.</param>
    private InstallRecord Located(InstallRecord record, IReadOnlyList<(string Path, SwitchRecord Record)> switches)
    {
        var later = switches.Where(s => s.Record is { UndoneAt: null, FinishedAt: not null } && s.Record.StartedAt > record.StartedAt).Reverse()
            .SelectMany(s => s.Record.Steps).ToList();
        if (later.Count == 0) return record;
        // Para onde foi cada pasta com arquivos copiados: a versão anterior de um pacote estava nas mesmas.
        var folders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var created = new List<string>();
        foreach (var step in Copies(record))
        {
            if (FollowOn(step.Target) is not { } now) continue;
            folders.TryAdd(Path.GetDirectoryName(step.Target)!, Path.GetDirectoryName(now)!);
            created.AddRange(FoldersOf(now));
        }
        var steps = record.Steps.Select(Locate).ToList();
        return record with { Steps = steps, CreatedFolders = record.CreatedFolders is { } before ? [.. before.Concat(created).Distinct(StringComparer.OrdinalIgnoreCase)] : null };

        InstallStep Locate(InstallStep step)
        {
            switch (step.Kind)
            {
                case StepKind.Copy when game.Contains(step.Target):
                    return step with { Target = FollowOn(step.Target) ?? step.Target };
                case StepKind.Delete:
                    return step with { Source = FollowOn(step.Source) ?? (folders.TryGetValue(Path.GetDirectoryName(step.Source)!, out var folder) ? Path.Combine(folder, Path.GetFileName(step.Source)) : step.Source) };
                // Um mod que a instalação tirou e que o usuário ligou de novo já voltou.
                case StepKind.Move when Follow(step.Target) is { } now && IsOff(now):
                    created.AddRange(FoldersOf(now));
                    return step with { Source = HomeOf(now), Target = now };
                case StepKind.Compress when Follow(step.Target) is { } zip:
                    return step with { Source = Path.Combine(Path.GetDirectoryName(zip)!, Path.GetFileName(step.Source)), Target = zip };
                default:
                    return step;
            }
        }

        // Nulo se o arquivo continua onde a instalação o deixou.
        string? Follow(string file)
        {
            var now = later.Aggregate(file, (at, step) => at.Equals(step.Source, StringComparison.OrdinalIgnoreCase) ? step.Target : at);
            return now.Equals(file, StringComparison.OrdinalIgnoreCase) ? null : now;
        }

        // Um que foi desligado não conta: quem desfaz a instalação procura por ele e avisa.
        string? FollowOn(string file) => Follow(file) is { } now && !IsOff(now) ? now : null;

        bool IsOff(string file) => GameLayout.IsDisabledName(file) || GameLayout.IsIn(game.DisabledMods, file);
    }

    /// <summary>
    /// A pasta de um pacote em <c>~mods</c>: a da versão que já está lá, qualquer que seja o nome dela, ou uma nova, com o
    /// nome dele.
    /// </summary>
    /// <param name="name">O nome com que o pacote aparece no programa.</param>
    private string FolderOf(string package, string name)
    {
        var usual = Path.Combine(game.Mods, package);
        if (InstalledFiles(usual, package).Count > 0) return usual;
        var manifests = Directory.Exists(game.Mods) ? Directory.EnumerateFiles(game.Mods, BuildManifest.FileName, SearchOption.AllDirectories) : [];
        if (manifests.FirstOrDefault(f => package.Equals(PackageOf(f), StringComparison.OrdinalIgnoreCase)) is { } manifest) return Path.GetDirectoryName(manifest)!;
        for (var n = 1; ; n++)
        {
            var folder = Path.Combine(game.Mods, ModFolder.Numbered(ModFolder.NameFor(name), n));
            // Outro pacote pode ter o mesmo nome, e cada um tem o seu manifesto.
            if (InstalledFiles(folder, package).Count == 0 && !File.Exists(Path.Combine(folder, BuildManifest.FileName))) return folder;
        }
    }

    /// <summary>O pacote que um manifesto descreve; nulo se ele não é do SBModKit ou não pode ser lido.</summary>
    private static string? PackageOf(string manifest)
    {
        try
        {
            return BuildManifest.Load(manifest).Package;
        }
        catch (Exception e) when (IsFileProblem(e))
        {
            return null;
        }
    }

    private static string WithoutCopyFolder(string path) => IsCopyFolder(path) ? path[(path.IndexOfAny(['/', '\\']) + 1)..] : path;
}

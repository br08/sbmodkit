using SbModKit.Core;
using SbModKit.Core.Domain;

namespace SbModKit.Install;

/// <summary>Um arquivo de um mod baixado, já extraído e conferido.</summary>
/// <param name="Source">Onde ele está agora, fora da pasta do jogo.</param>
/// <param name="Path">
/// O caminho dele a partir da pasta do mod, com <c>/</c>: num script do UE4SS há subpastas; nos outros, é só o nome.
/// </param>
public sealed record ExtractedFile(string Source, string Path);

/// <param name="Id">O caminho do mod dentro do arquivo baixado, sem extensão.</param>
public sealed record ExtractedMod(string Id, string Name, ModKind Kind, IReadOnlyList<ExtractedFile> Files)
{
    /// <summary>O nome com que ele vai aparecer no programa, que é o da pasta dele; nulo para usar o do download.</summary>
    public string? Title { get; init; }
}

/// <summary>Os mods escolhidos de um arquivo baixado, prontos para copiar.</summary>
/// <param name="Archive">O arquivo baixado.</param>
/// <param name="Title">O nome do download.</param>
public sealed record ExtractedDownload(string Archive, string Sha256, string Title, IReadOnlyList<ExtractedMod> Mods);

/// <summary>
/// Instalar mods baixados, como estão. Cada tipo tem o seu lugar: os em pak, uma pasta com o nome do mod em
/// <c>~mods</c>; os Blueprints, uma em <c>LogicMods</c>, onde o UE4SS só olha o primeiro nível de pastas; os scripts, uma com
/// o nome deles entre os do UE4SS; os plugins, a pasta do CPS. O plano é executado por <see cref="Execute"/> e desfeito por
/// <see cref="Rollback"/>, como o de um pacote.
/// </summary>
public sealed partial class Installer
{
    /// <summary>Monta o plano sem tocar em nada.</summary>
    /// <param name="disable">Mods instalados que o usuário quer desligar, como outra versão de um dos que entram.</param>
    /// <param name="method">Como eles deixam de valer.</param>
    /// <exception cref="InstallException">Uma mudança foi interrompida, falta o UE4SS ou o CPS, ou o lugar de um mod está ocupado.</exception>
    public async Task<InstallPlan> PlanDownloadAsync(ExtractedDownload download, IReadOnlyList<ModPackage> disable, DisableMethod method = DisableMethod.Move, CancellationToken cancellation = default)
    {
        EnsureNothingInterrupted();
        if (download.Mods.Count == 0) throw new InstallException(Tr("No mod was chosen."));
        foreach (var file in download.Mods.SelectMany(m => m.Files)) game.EnsureOutside(file.Source);

        var steps = new List<InstallStep>();
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var mod in disable)
        {
            if (mod.Files.Any(f => !GameLayout.IsIn(game.Mods, f))) throw new InstallException(Tr($"{mod.Id} isn't in {game.Mods}, so there's nothing to remove."));
            var leaving = FilesLeaving(mod, method);
            steps.AddRange(Disable(mod.Id, leaving, method, taken, await HashesAsync(leaving, method, cancellation)));
        }

        // Quem sai, sai antes: a versão nova pode ir para o lugar da antiga.
        var vacated = steps.Select(s => s.Source).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var (mod, file, target) in PlacesOf(download, t => !vacated.Contains(t) && File.Exists(t)))
        {
            steps.Add(new InstallStep(StepKind.Copy, mod.Id, file.Source, target, await FileHasher.Instance.Sha256Async(file.Source, cancellation)));
        }
        return new InstallPlan
        {
            Package = ModFolder.NameFor(download.Title), Steps = steps, Disabled = [.. disable.Select(m => m.Id)], Method = method, EmptyFolders = WillBeEmpty(FoldersLeftBy(steps), steps),
            Archive = download.Archive, ArchiveSha256 = download.Sha256,
        };
    }

    /// <summary>O lugar de cada arquivo, na ordem em que são copiados.</summary>
    /// <param name="isTaken">Diz se já há outro arquivo num lugar.</param>
    private IEnumerable<(ExtractedMod Mod, ExtractedFile File, string Target)> PlacesOf(ExtractedDownload download, Func<string, bool> isTaken)
    {
        var places = new List<(ExtractedMod Mod, ExtractedFile File, string Target)>();
        if (download.Mods.Where(m => m.Kind == ModKind.LogicMod).GroupBy(m => m.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } twice)
        {
            throw new InstallException(Tr($"There are two Blueprints named {twice.Key}, and UE4SS would only load one. Choose one of them."));
        }
        // Os de mesmo nome, como os de uma página só, ficam na mesma pasta.
        foreach (var group in download.Mods.Where(m => m.Kind is ModKind.Zen or ModKind.LegacyPak or ModKind.LogicMod)
                     .GroupBy(m => (Root: m.Kind == ModKind.LogicMod ? game.LogicMods : game.Mods, Folder: ModFolder.NameFor(m.Title ?? download.Title).ToUpperInvariant())))
        {
            var (root, mods) = (group.Key.Root, group.ToList());
            var name = ModFolder.NameFor(mods[0].Title ?? download.Title);
            // Dois mods com o mesmo nome, em pastas diferentes do download, continuam em pastas diferentes.
            var repeated = mods.GroupBy(m => m.Name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            for (var n = 1; ; n++)
            {
                var folder = Path.Combine(root, ModFolder.Numbered(name, n));
                var found = mods.SelectMany(m => m.Files.Select(f => (m, f, Path.Combine([folder, .. repeated.Contains(m.Name) ? m.Id.Split('/')[..^1].Select(ModFolder.NameFor) : [], SafeName(f.Path)])))).ToList();
                if (found.Select(f => f.Item3).Distinct(StringComparer.OrdinalIgnoreCase).Count() < found.Count) throw new InstallException(Tr($"Two of the mods chosen in {download.Title} would go to the same place. Install one at a time."));
                // Outro mod do mesmo download pode já estar na pasta; ela só não serve se o nome de um arquivo está ocupado.
                if (found.Any(f => isTaken(f.Item3))) continue;
                places.AddRange(found);
                break;
            }
        }
        foreach (var mod in download.Mods.Where(m => m.Kind == ModKind.Ue4ssLua))
        {
            if (!Directory.Exists(game.Ue4ssMods)) throw new InstallException(Tr($"{mod.Name} needs UE4SS, and the folder {game.Ue4ssMods} wasn't found. Install UE4SS first."));
            var folder = Path.Combine(game.Ue4ssMods, ModFolder.NameFor(mod.Name));
            if (Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any()) throw new InstallException(Tr($"The folder {folder} already exists, with files in it. Move it out of there first."));
            places.AddRange(mod.Files.Select(f => (mod, f, Path.Combine([folder, .. f.Path.Split('/').Select(SafeName)]))));
        }
        foreach (var mod in download.Mods.Where(m => m.Kind == ModKind.CpsPlugin))
        {
            if (!Directory.Exists(game.CpsPlugins)) throw new InstallException(Tr($"{mod.Name} needs CPS, and the folder {game.CpsPlugins} wasn't found. Install CPS first."));
            foreach (var file in mod.Files)
            {
                var target = Path.Combine(game.CpsPlugins, SafeName(file.Path));
                if (isTaken(target)) throw new InstallException(Tr($"{target} already exists. Move it out of there first."));
                places.Add((mod, file, target));
            }
        }
        if (download.Mods.FirstOrDefault(m => places.All(p => p.Mod != m)) is { } other) throw new InstallException(Tr($"{other.Name} can't be installed here."));
        // O que faz o jogo, ou o UE4SS, carregar o mod vem por último: sem isso, um mod pela metade não vale.
        return places.OrderBy(p => Path.GetExtension(p.Target).Equals(".utoc", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(p.Target).Equals("enabled.txt", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Um dos lugares em que <see cref="PlanDownloadAsync"/> põe arquivos.</summary>
    private bool IsDownloadPlace(string file) =>
        GameLayout.IsBelow(game.Mods, file) || GameLayout.IsBelow(game.LogicMods, file) || GameLayout.IsBelow(game.Ue4ssMods, file) || GameLayout.IsBelow(game.CpsPlugins, file);

    /// <summary>
    /// Ao desfazer: cada arquivo que ainda é o que a instalação copiou existe igual dentro do arquivo baixado, se ele
    /// continua lá e é o mesmo. O resto, como uma configuração que o usuário mudou, só existe no jogo, e o plano avisa.
    /// </summary>
    private static (List<InstallStep> Steps, List<string> Unique) OfDownload(InstallRecord record, List<InstallStep> steps, List<string> unique)
    {
        var copied = record.Steps.Where(s => s.Kind == StepKind.Copy).ToDictionary(s => s.Target, StringComparer.OrdinalIgnoreCase);
        // Cada passo volta a ser do mod a que o arquivo pertence.
        steps = [.. steps.Select(s => copied.TryGetValue(s.Source, out var copy) ? s with { Mod = copy.Mod } : s)];
        if (unique.Count == 0) return (steps, unique);
        var now = steps.Where(s => s.Kind == StepKind.Delete).ToDictionary(s => s.Source, s => s.Sha256, StringComparer.OrdinalIgnoreCase);
        var changed = unique.Where(f => now[f] != copied[f].Sha256).ToList();
        return (steps, changed.Count < unique.Count && IsSame(record.Archive!, record.ArchiveSha256) ? changed : unique);
    }

    /// <summary>O nome de um arquivo tem de ficar igual ao do download; se ele sairia da pasta ou mudaria, não serve.</summary>
    private static string SafeName(string name) => name.Length > 0 && ModFolder.NameFor(name) == name
        ? name
        : throw new InstallException(Tr($"The download has a file with a name that Windows doesn't accept: \"{name}\". Nothing was installed."));
}

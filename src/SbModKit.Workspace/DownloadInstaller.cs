using System.Security.Cryptography;
using System.Text;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Scanner;
using SbModKit.Toolchain;

namespace SbModKit.Workspace;

/// <summary>Um mod em pak que continuaria ligado e que o usuário talvez queira desligar ao instalar um download.</summary>
/// <param name="Precedence">Quem valeria nos arquivos que ele e os baixados trazem; nulo se eles não têm nenhum em comum.</param>
/// <param name="IsOtherVersion">Ele tem o nome de um dos mods que entram, e outro conteúdo.</param>
public sealed record DownloadRival(ModPackage Mod, Precedence? Precedence, bool IsOtherVersion);

/// <summary>A instalação planejada de mods de um arquivo baixado e o que o usuário precisa saber antes de confirmar.</summary>
/// <param name="Mods">Os mods que entram.</param>
/// <param name="Notes">Uma frase por aviso, para qualquer tela.</param>
public sealed record DownloadPreview(InstallPlan Plan, IReadOnlyList<ModPackage> Mods, IReadOnlyList<DownloadRival> Rivals, IReadOnlyList<string> Notes)
{
    /// <summary>Como chamar os mods do plano: os do download e os já instalados.</summary>
    public ModNames Names { get; init; } = ModNames.None;
}

/// <summary>
/// Instala mods de um arquivo baixado, como estão: extrai os escolhidos para o cache, conferindo o CRC de cada arquivo, e
/// deixa o <see cref="Installer"/> copiá-los para o jogo. Só lê a pasta de downloads.
/// </summary>
/// <param name="storeDirectory">Onde ficam os arquivos extraídos até a instalação.</param>
/// <param name="inspect">Diz o que há num arquivo baixado.</param>
/// <param name="scan">Lê de novo a instalação.</param>
internal sealed class DownloadInstaller(
    GameLayout game,
    Installer installer,
    IFileHasher hasher,
    ToggleAdvisor advisor,
    string storeDirectory,
    Func<FileInfo, CancellationToken, Task<Download>> inspect,
    Func<CancellationToken, Task<Inventory>> scan,
    Action<string>? notify = null)
{
    /// <summary>
    /// Um plano de que o usuário desistiu deixa os arquivos extraídos, que podem ter centenas de MB. Eles saem no próximo
    /// plano feito depois deste tempo; se ainda fizessem falta, seriam extraídos de novo, no mesmo lugar.
    /// </summary>
    private static readonly TimeSpan LeftoverAge = TimeSpan.FromHours(1);

    /// <summary>O que há num arquivo baixado e como cada mod dele está na instalação.</summary>
    /// <exception cref="WorkspaceException">O arquivo não existe, ou não deu para lê-lo.</exception>
    public async Task<InspectedDownload> InspectAsync(string archive, CancellationToken cancellation) => (await CompareAsync(archive, cancellation)).Download;

    private async Task<(InspectedDownload Download, Inventory Inventory)> CompareAsync(string archive, CancellationToken cancellation)
    {
        var file = new FileInfo(archive);
        if (!file.Exists) throw new WorkspaceException(Tr($"{archive} is no longer in the folder. Read the downloads again."));
        var download = await inspect(file, cancellation);
        if (download.Problem is { } problem) throw new WorkspaceException(Tr($"Couldn't read \"{download.File}\": {problem}"));
        var inventory = await scan(cancellation);
        return (DownloadReport.Compare([download], inventory)[0], inventory);
    }

    /// <summary>Planeja a instalação sem tocar no jogo.</summary>
    /// <param name="mods">Os IDs dos mods escolhidos, dentro do arquivo.</param>
    /// <param name="alsoDisable">Mods instalados que devem ser desligados, como a versão antiga de um dos que entram.</param>
    /// <param name="method">Como eles deixam de valer.</param>
    /// <exception cref="WorkspaceException">Um dos mods não pode ser instalado.</exception>
    public async Task<DownloadPreview> PlanAsync(string archive, IReadOnlyCollection<string> mods, IReadOnlyList<ModPackage> alsoDisable, DisableMethod method, CancellationToken cancellation)
    {
        var (inspected, inventory) = await CompareAsync(archive, cancellation);
        if (mods.FirstOrDefault(id => inspected.Mods.All(m => m.Mod.Id != id)) is { } unknown) throw new WorkspaceException(Tr($"There's no mod \"{unknown}\" in \"{archive}\". Read the downloads again."));
        var chosen = inspected.Mods.Where(m => mods.Contains(m.Mod.Id)).ToList();
        if (chosen.Select(m => m.ObstacleFor(m.Mod.Label)).OfType<string>().ToList() is { Count: > 0 } obstacles) throw new WorkspaceException(string.Join('\n', obstacles));

        var extracted = await ExtractAsync(inspected.Download, [.. chosen.Select(m => m.Mod)], cancellation);
        DeleteLeftovers([extracted]);
        var plan = await installer.PlanDownloadAsync(extracted, alsoDisable, method, cancellation);

        // O nome da página só basta se nenhum outro mod do download, nem da instalação, veio dela. Os do download vêm antes.
        var named = ModNames.Distinguish([.. inspected.Download.Mods, .. inventory.Mods]);
        var entering = chosen.Select((m, i) => Placed(named.First(n => n.Id == m.Mod.Id), extracted.Mods[i], plan)).ToList();
        var staying = inventory.Mods.Where(m => m.Enabled && alsoDisable.All(d => !d.Id.Equals(m.Id, StringComparison.OrdinalIgnoreCase))).ToList();
        var rivals = staying.Where(m => m.IsMergeable).Select(m => new DownloadRival(m, Against(m, entering), chosen.Any(c => c.State == InstallState.Different && ReferenceEquals(c.Installed, m))))
            .Where(r => r.Precedence is not null || r.IsOtherVersion).OrderByDescending(r => r.IsOtherVersion).ToList();
        var notes = new List<string>(await advisor.FindInstallNotesAsync(entering, alsoDisable, [.. rivals.Select(r => r.Mod)], inventory.Mods, cancellation));
        notes.AddRange(DescribeRuntime(chosen));
        notes.AddRange(chosen.SelectMany(m => m.SharedKeys).DistinctBy(s => (s.Key.Identity, s.Mod.Id)).Select(s => Tr($"The key {ScriptText.SharedOf(s)}.")));
        if (DescribeExtras(inspected.Download) is { } extras) notes.Add(extras);
        return new DownloadPreview(plan, entering, rivals, notes) { Names = new ModNames(named) };
    }

    /// <summary>
    /// Acha, nos arquivos baixados, os mods que faltam num perfil, e os extrai para o cache. Vale primeiro o de mesmo
    /// conteúdo. Sem ele, o de mesmo nome, se há uma versão só e o jogo não tem nenhuma: como na troca de perfil, escolher
    /// entre duas seria adivinhar. Não toca no jogo nem na pasta de downloads.
    /// </summary>
    /// <param name="missing">Os mods do perfil que não estão no jogo.</param>
    /// <param name="report">O que há na pasta de downloads, comparado com a instalação de agora.</param>
    public async Task<MissingSearch> FindMissingAsync(IReadOnlyList<ProfileMod> missing, DownloadReport report, CancellationToken cancellation)
    {
        var mods = report.Downloads.SelectMany(d => d.Mods.Where(m => m.Mod.IsMergeable && m.IsWhole).Select(m => (d.Download, m.Mod, m.State))).ToList();
        var chosen = new List<(ProfileMod Wanted, Download Download, ModPackage Mod)>();
        var unsure = new List<UnsureMod>();
        foreach (var wanted in missing)
        {
            var found = mods.FindAll(m => m.Mod.Fingerprint == wanted.Fingerprint);
            if (found.Count == 0) found = [.. mods.Where(m => m.State == InstallState.Absent && m.Mod.Name.Equals(wanted.Name, StringComparison.OrdinalIgnoreCase)).DistinctBy(m => m.Mod.Fingerprint)];
            else found = [found[0]];
            if (found is [var only]) chosen.Add((wanted, only.Download, only.Mod));
            else if (found.Count > 1) unsure.Add(new UnsureMod(wanted.Id, [.. found.Select(f => f.Download.File)]));
        }

        var unread = report.Downloads.Where(d => d.Download.Problem is not null).Select(d => d.Download.File).ToList();
        var ready = new List<DownloadedMod>();
        var extractions = new List<ExtractedDownload>();
        foreach (var group in chosen.GroupBy(c => c.Download.File))
        {
            ExtractedDownload extracted;
            try
            {
                extracted = await ExtractAsync(group.First().Download, [.. group.Select(c => c.Mod).DistinctBy(m => m.Id)], cancellation);
            }
            catch (Exception e) when (e is ModArchiveException or WorkspaceException)
            {
                // Um arquivo estragado não impede de aproveitar os outros: os mods dele continuam faltando.
                unread.Add(group.Key);
                continue;
            }
            extractions.Add(extracted);
            foreach (var (wanted, _, mod) in group)
            {
                var files = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var file in extracted.Mods.First(m => m.Id == mod.Id).Files) files[file.Source] = await FileHasher.Instance.Sha256Async(file.Source, cancellation);
                ready.Add(new DownloadedMod(new SwitchedDownload(wanted.Id, extracted.Archive, extracted.Sha256), mod.Title, files, mod.Fingerprint != wanted.Fingerprint));
            }
        }
        DeleteLeftovers(extractions);
        // Com tudo achado, um arquivo que não abriu não interessa.
        return new MissingSearch(report.Folder, ready, unsure, ready.Count == missing.Count ? [] : unread);
    }

    /// <summary>Executa um plano que o usuário viu e confirmou, e apaga do cache o que foi extraído para ele.</summary>
    /// <returns>O caminho do registro da instalação.</returns>
    public string Execute(InstallPlan plan, string confirmation)
    {
        var record = installer.Execute(plan, confirmation);
        DeleteExtracted(plan.Steps);
        return record;
    }

    /// <summary>Apaga do cache o que foi extraído para um plano que já foi executado.</summary>
    public void DeleteExtracted(IEnumerable<InstallStep> steps)
    {
        foreach (var folder in steps.Where(s => s.Kind == StepKind.Copy && GameLayout.IsBelow(storeDirectory, s.Source)).Select(s => FolderOf(s.Source)).Distinct(StringComparer.Ordinal)) Delete(folder);
    }

    /// <summary>A pasta do cache em que está um arquivo extraído.</summary>
    private string FolderOf(string file) => Path.Combine(storeDirectory, GameLayout.RelativeTo(storeDirectory, file).Split('/', '\\')[0]);

    /// <summary>
    /// O mod como vai ficar: o lugar em <c>~mods</c> é o que decide quem vale. Os arquivos continuam sendo os extraídos, que
    /// já dá para ler.
    /// </summary>
    private ModPackage Placed(ModPackage mod, ExtractedMod extracted, InstallPlan plan)
    {
        var placed = mod with { Enabled = true, EnabledSource = null, Files = [.. extracted.Files.Select(f => f.Source)], Folder = Path.GetDirectoryName(extracted.Files[0].Source)! };
        var pak = extracted.Files.FirstOrDefault(f => f.Path.EndsWith(".pak", StringComparison.OrdinalIgnoreCase))?.Source;
        if (!(mod.IsMergeable || mod.Kind == ModKind.LogicMod) || plan.Steps.FirstOrDefault(s => s.Source == pak)?.Target is not { } target) return placed;
        // Como na lista de mods: os de LogicMods têm o nome da pasta no começo.
        return placed with { Id = Path.ChangeExtension(GameLayout.RelativeTo(mod.IsMergeable ? game.Mods : game.Paks, target), null).Replace('\\', '/') };
    }

    /// <summary>Quem valeria entre um mod ligado e os que entram, nos arquivos em comum; nulo se não há nenhum.</summary>
    private static Precedence? Against(ModPackage rival, IReadOnlyList<ModPackage> entering)
    {
        var own = rival.Assets.Select(a => a.GamePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var found = entering.Select(m => (Mod: m, Files: m.Assets.Select(a => a.GamePath).Where(own.Contains).Distinct(StringComparer.OrdinalIgnoreCase).ToList()))
            .Where(s => s.Files.Count > 0).Select(s => LoadOrder.Of([rival, s.Mod], s.Files)).ToList();
        if (found.Count == 0) return null;
        if (found.Find(p => p.Winner is null) is { } unsure) return unsure;
        return found.Select(p => ReferenceEquals(p.Winner, rival)).Distinct().Count() == 1 ? found[0] : Precedence.Unknown(Tr("the game uses it for some of these files, and one of the downloaded mods for others"));
    }

    /// <summary>O que o download traz e o programa não copia, e pode fazer falta; nulo se não há nada.</summary>
    private static string? DescribeExtras(Download download)
    {
        var extras = download.Extras.ToList();
        if (extras.Count == 0) return null;
        // Quem monta o download com as pastas do jogo já diz onde cada arquivo vai.
        var folders = extras.Where(Download.IsInGameFolder).Select(f => f.Path[..f.Path.LastIndexOf('/')]).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var note = Plural(
            extras.Count, "The download also has {1}, which isn't copied because it isn't part of any of the recognized mods. See on the mod's page whether it's needed.",
            "The download also has {1}, which aren't copied because they aren't part of any of the recognized mods. See on the mod's page whether they're needed.", ToggleText.Some(extras.Select(f => f.Name)));
        return folders.Count == 0 ? note : note + " " + Plural(extras.Count, "Inside the download, it's in {1}.", "Inside the download, they're in {1}.", ToggleText.Some(folders));
    }

    /// <summary>O que falta para o jogo carregar um mod que não é de <c>~mods</c>.</summary>
    private IEnumerable<string> DescribeRuntime(IReadOnlyList<InspectedMod> chosen)
    {
        foreach (var mod in chosen.Select(m => m.Mod).Where(m => m.Kind == ModKind.Ue4ssLua && !m.Files.Any(f => IsAtRoot(m, f, "enabled.txt"))))
        {
            yield return Tr($"{mod.Label} doesn't have an enabled.txt, and UE4SS only loads it if the line \"{mod.Name} : 1\" is in {Path.Combine(game.Ue4ssMods, "mods.txt")}.");
        }
        var blueprints = chosen.Where(m => m.Mod.Kind == ModKind.LogicMod).Select(m => m.Mod.Label).ToList();
        if (blueprints.Count > 0 && !Directory.Exists(game.Ue4ssMods))
        {
            yield return Plural(
                blueprints.Count, "{1} is a LogicMods Blueprint, which only works with UE4SS, and UE4SS isn't installed.",
                "{1} are LogicMods Blueprints, which only work with UE4SS, and UE4SS isn't installed.", ToggleText.Some(blueprints));
        }
    }

    private static bool IsAtRoot(ModPackage script, string file, string name) => PathIn(script, file).Equals(name, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// O caminho de um arquivo a partir da pasta do mod. O ID de um script é a pasta dele; de um que está solto na raiz do
    /// download, é o nome do download, e aí o caminho já é o que se quer.
    /// </summary>
    private static string PathIn(ModPackage mod, string file) => mod.Kind != ModKind.Ue4ssLua ? GameLayout.ActiveName(file[(file.LastIndexOf('/') + 1)..])
        : mod.Files.All(f => f.StartsWith(mod.Id + "/", StringComparison.OrdinalIgnoreCase)) ? file[(mod.Id.Length + 1)..] : file;

    /// <summary>
    /// Extrai os mods para uma pasta que depende só do conteúdo do arquivo e dos mods escolhidos: planejar de novo, com outra
    /// escolha do que desligar, a reaproveita, e o código do plano continua o mesmo. No disco, os arquivos ganham números no
    /// lugar dos nomes; só o instalador, que confere cada nome, usa os do download.
    /// </summary>
    private async Task<ExtractedDownload> ExtractAsync(Download download, IReadOnlyList<ModPackage> mods, CancellationToken cancellation)
    {
        var hash = await hasher.Sha256Async(download.File, cancellation);
        var folder = Path.Combine(storeDirectory, $"{hash[..16]}-{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', mods.Select(m => m.Id)))))[..8]}");
        var places = new Dictionary<string, string>(StringComparer.Ordinal);
        var extracted = new List<ExtractedMod>();
        for (var i = 0; i < mods.Count; i++)
        {
            var mod = mods[i];
            var files = new List<ExtractedFile>();
            foreach (var file in mod.Files)
            {
                // As ferramentas só leem um trio se os três arquivos têm o mesmo nome e a extensão de sempre.
                var name = mod.Kind is ModKind.Ue4ssLua or ModKind.CpsPlugin ? files.Count.ToString() : "mod" + Path.GetExtension(GameLayout.ActiveName(file)).ToLowerInvariant();
                places[file] = Path.Combine(i.ToString(), name);
                files.Add(new ExtractedFile(Path.Combine(folder, places[file]), PathIn(mod, file)));
            }
            extracted.Add(new ExtractedMod(mod.Id, mod.Name, mod.Kind, files) { Title = mod.Title });
        }

        // Sobra de uma limpeza que parou no meio.
        if (Directory.Exists(folder) && !extracted.SelectMany(m => m.Files).All(f => File.Exists(f.Source))) Delete(folder);
        if (!Directory.Exists(folder))
        {
            notify?.Invoke(Tr($"Extracting {download.Title}…"));
            using var staging = new TempDirectory(storeDirectory, "extraindo");
            await Task.Run(() => ModArchive.Extract(download.File, f => places.TryGetValue(f.Path, out var place) ? staging.Combine(place) : null, cancellation), cancellation);
            try
            {
                Directory.Move(staging.Path, folder);
            }
            catch (IOException) when (Directory.Exists(folder))
            {
                // Outra execução extraiu os mesmos mods enquanto isso.
            }
        }
        if (extracted.SelectMany(m => m.Files).FirstOrDefault(f => !File.Exists(f.Source)) is { } missing) throw new WorkspaceException(Tr($"Couldn't extract {missing.Path} from \"{download.File}\". Download it again."));
        return new ExtractedDownload(download.File, hash, download.Title, extracted);
    }

    /// <param name="current">O que foi extraído para o plano de agora, e fica.</param>
    private void DeleteLeftovers(IEnumerable<ExtractedDownload> current)
    {
        if (!Directory.Exists(storeDirectory)) return;
        var kept = current.SelectMany(d => d.Mods).SelectMany(m => m.Files).Select(f => FolderOf(f.Source)).ToHashSet(StringComparer.Ordinal);
        foreach (var folder in Directory.GetDirectories(storeDirectory).Where(d => !kept.Contains(d) && DateTime.UtcNow - Directory.GetCreationTimeUtc(d) > LeftoverAge)) Delete(folder);
    }

    private static void Delete(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Sobra no cache até a próxima instalação; o jogo não é afetado.
        }
    }
}

using System.Diagnostics;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Toolchain;

namespace SbModKit.Scanner;

/// <summary>
/// Olha dentro dos arquivos baixados, sem instalar nada: que mods há em cada um e que assets eles trazem. Só lê a pasta de
/// downloads; o que precisa ser extraído vai para uma pasta temporária.
/// </summary>
/// <param name="known">Guarda os assets de cada mod, pela impressão digital: a mesma do mod instalado.</param>
/// <param name="workDirectory">Onde criar a pasta temporária.</param>
/// <param name="notify">Recebe o andamento, de tempos em tempos.</param>
/// <param name="pages">As páginas do Nexus, que dão nome aos downloads.</param>
/// <param name="given">Os nomes que o usuário deu, que valem no lugar dos das páginas.</param>
public sealed class DownloadScanner(
    Retoc retoc, Repak repak, IPackageIndex? vanilla, IModIndex known, IArchiveIndex archives, string workDirectory, Action<string>? notify = null, INexusPages? pages = null,
    GivenNames? given = null)
{
    private const int Parallelism = 4;

    private static readonly TimeSpan NoticeInterval = TimeSpan.FromSeconds(2);

    /// <summary>Todos os zips, 7z e rars da pasta, em ordem alfabética. As subpastas não entram.</summary>
    public async Task<IReadOnlyList<Download>> ScanAsync(string directory, CancellationToken cancellation = default)
    {
        var files = ArchiveCatalog.FilesIn(directory);
        if (pages is not null) await pages.UpdateAsync(files, cancellation);
        var downloads = new Download[files.Count];
        var clock = Stopwatch.StartNew();
        var (done, noticed) = (0, TimeSpan.Zero);
        // Os maiores primeiro: um 7z de centenas de MB leva mais que todos os outros, e no fim da fila ninguém o dividiria.
        await Parallel.ForEachAsync(
            Enumerable.Range(0, files.Count).OrderByDescending(i => files[i].Length),
            new ParallelOptions { MaxDegreeOfParallelism = Parallelism, CancellationToken = cancellation },
            async (i, token) =>
            {
                downloads[i] = await ReadAsync(files[i], token);
                lock (files)
                {
                    done++;
                    if (clock.Elapsed - noticed < NoticeInterval || done == files.Count) return;
                    noticed = clock.Elapsed;
                    notify?.Invoke(Tr($"Looking at the downloaded files: {done} of {files.Count}…"));
                }
            });
        return downloads;
    }

    public async Task<Download> InspectAsync(FileInfo file, CancellationToken cancellation = default)
    {
        if (pages is not null) await pages.UpdateAsync([file], cancellation);
        return await ReadAsync(file, cancellation);
    }

    private async Task<Download> ReadAsync(FileInfo file, CancellationToken cancellation)
    {
        var content = ArchiveCatalog.Read(file, archives);
        var assets = AssetsOf(content);
        // Falta algum mod no índice: ninguém olhou este arquivo ainda, o jogo foi atualizado ou as ferramentas não leram o mod.
        // Um script do UE4SS sem configuração foi lido antes de o programa lê-la.
        if (content.Problem is null && (content.Mods is null || content.Mods.Any(m => (IsPak(m.Kind) && !assets.ContainsKey(m.Fingerprint)) || (m.Kind == ModKind.Ue4ssLua && m.Config is null))))
        {
            content = await ReadModsAsync(file, content, cancellation);
            assets = AssetsOf(content);
        }

        var archive = ArchiveCatalog.Describe(file, ArchiveCatalog.DateOf(content.Files), pages);
        var mods = content.Mods ?? [];
        var own = mods.SelectMany(m => m.Files).ToHashSet(StringComparer.Ordinal);
        return new Download
        {
            File = file.FullName,
            Size = file.Length,
            SavedAt = file.LastWriteTime,
            Title = ArchiveCatalog.TitleOf(file.Name),
            Archive = archive,
            Mods = (given ?? GivenNames.None).ApplyTo(mods.Select(m => new ModPackage
            {
                Id = m.Id,
                Name = m.Name,
                Folder = file.FullName,
                Kind = m.Kind,
                Files = m.Files,
                Fingerprint = m.Fingerprint,
                Enabled = false,
                EnabledSource = ModPackage.NotInstalled,
                Detail = m.Detail,
                Config = m.Config,
                Archive = archive,
                Assets = [.. assets.GetValueOrDefault(m.Fingerprint, []).Select(a => PakModScanner.Classify(a, known))],
            })),
            Others = [.. content.Files.Where(f => !own.Contains(f.Path))],
            Problem = content.Problem,
            Note = content.Problem is null && mods.Count == 0 ? ArchivedModFinder.DescribeOther(content.Files) : null,
        };
    }

    private Dictionary<string, IReadOnlyList<ListedAsset>> AssetsOf(ArchiveContent content) => (content.Mods ?? [])
        .Where(m => IsPak(m.Kind))
        .DistinctBy(m => m.Fingerprint)
        .Select(m => (m.Fingerprint, Assets: known.Find(m.Fingerprint)))
        .Where(m => m.Assets is not null)
        .ToDictionary(m => m.Fingerprint, m => m.Assets!);

    private static bool IsPak(ModKind kind) => kind is ModKind.Zen or ModKind.LegacyPak or ModKind.LogicMod;

    /// <summary>
    /// Extrai o que é preciso para reconhecer cada mod e calcula a impressão digital dele. Os arquivos ganham números no
    /// lugar dos nomes: nada do que está escrito num download vira caminho no disco.
    /// </summary>
    private async Task<ArchiveContent> ReadModsAsync(FileInfo file, ArchiveContent content, CancellationToken cancellation)
    {
        var found = ArchivedModFinder.Find(content.Files, ArchiveCatalog.TitleOf(file.Name));
        using var work = new TempDirectory(workDirectory, "download");
        try
        {
            var paks = Directory.CreateDirectory(work.Combine("paks")).FullName;
            var places = new Dictionary<string, string>(StringComparer.Ordinal);
            for (var i = 0; i < found.Count; i++)
            {
                foreach (var part in found[i].Files)
                {
                    if (!IsPak(found[i].Kind)) places[part.Path] = work.Combine("outros", places.Count.ToString());
                    // O retoc lista um container pelo .utoc; do .ucas, quase sempre, só olha o tamanho. O que importa tem
                    // alguns KB, e o .ucas pode ter centenas de MB.
                    else if (ExtensionOf(part) == ".ucas") HollowFile.Create(Path.Combine(paks, $"{i}.ucas"), part.Size);
                    else places[part.Path] = Path.Combine(paks, $"{i}{ExtensionOf(part)}");
                }
            }
            if (places.Count > 0) ModArchive.Extract(file.FullName, f => places.GetValueOrDefault(f.Path), cancellation);
            var read = await ScanPaksAsync(paks, cancellation);

            // Em alguns containers, o cabeçalho está comprimido, e aí o retoc precisa do .ucas de verdade.
            if (read.Unread.Count > 0)
            {
                var whole = Directory.CreateDirectory(work.Combine("inteiros")).FullName;
                var unread = read.Unread.SelectMany(i => found[int.Parse(i)].Files.Select(f => (f.Path, Target: Path.Combine(whole, i + ExtensionOf(f))))).ToDictionary(f => f.Path, f => f.Target, StringComparer.Ordinal);
                ModArchive.Extract(file.FullName, f => unread.GetValueOrDefault(f.Path), cancellation);
                read = new PakScan([.. read.Mods.Where(m => !read.Unread.Contains(m.Id)), .. (await ScanPaksAsync(whole, cancellation)).Mods], [], read.Unread);
            }

            var byNumber = read.Mods.ToDictionary(m => int.Parse(m.Id));
            var mods = new List<ArchivedMod>();
            for (var i = 0; i < found.Count; i++)
            {
                var mod = found[i];
                var scanned = byNumber.GetValueOrDefault(i);
                var script = mod.Kind == ModKind.Ue4ssLua ? mod.Files.Select(f => (f.Path[mod.Folder.Length..], places[f.Path])).ToList() : null;
                var fingerprint = scanned?.Fingerprint ?? (script is not null
                    ? await RuntimeModScanner.FingerprintAsync(script, cancellation)
                    : await FileHasher.Instance.Sha256Async(places[mod.Files[0].Path], cancellation));
                var config = script is null ? null : await ScriptConfigReader.ReadAsync(script, cancellation);
                mods.Add(new ArchivedMod(mod.Id, mod.Name, scanned is not null && PakModScanner.IsLogicMod(mod.Name, scanned.Assets) ? ModKind.LogicMod : mod.Kind, [.. mod.Files.Select(f => f.Path)], fingerprint, scanned?.Detail ?? mod.Detail, config));
            }
            content = content with { Mods = mods };
        }
        catch (ModArchiveException e)
        {
            content = content with { Problem = e.Reason };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Pode ser só por agora, como um arquivo em uso: não fica guardado, e os outros downloads continuam.
            return content with { Problem = Message.Raw(e.Message) };
        }
        archives.Save(file, content);
        return content;
    }

    private Task<PakScan> ScanPaksAsync(string folder, CancellationToken cancellation) =>
        new PakModScanner(retoc, repak, vanilla, known, Task.FromResult(ArchiveCatalog.Empty)).ScanAsync(folder, logicMods: false, enabled: true, cancellation);

    private static string ExtensionOf(ArchivedFile file) => Path.GetExtension(GameLayout.ActiveName(file.Name)).ToLowerInvariant();
}

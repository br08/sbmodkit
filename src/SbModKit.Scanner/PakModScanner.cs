using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Toolchain;

namespace SbModKit.Scanner;

/// <summary>Mods em pak: <c>~mods</c>, <c>~mods_disabled</c> e <c>LogicMods</c>.</summary>
internal sealed class PakModScanner(Retoc retoc, Repak repak, IPackageIndex? vanilla, IModIndex? known, Task<ArchiveCatalog> archives)
{
    private const int Parallelism = 16;

    /// <summary>Um stub tem cerca de 350 bytes; acima disto o .pak traz arquivos de verdade.</summary>
    private const long StubLimit = 1024;

    private static readonly string[] ContainerExtensions = [".utoc", ".ucas", ".pak"];

    /// <summary>Uma das partes de um mod em pak, ligado ou com o final que o desativa.</summary>
    public static bool IsPakFile(string name) => ContainerExtensions.Contains(Path.GetExtension(GameLayout.ActiveName(name)), StringComparer.OrdinalIgnoreCase);

    public async Task<PakScan> ScanAsync(string root, bool logicMods, bool enabled, CancellationToken cancellation)
    {
        if (!Directory.Exists(root)) return new PakScan([], [], new HashSet<string>());
        var warnings = new List<ScanWarning>();
        // Zips não entram: o jogo não os lê, e quem joga costuma desativar mods compactando-os.
        var files = FindFiles(root);
        foreach (var file in files.Where(f => !enabled && f.Extension.Equals(".pak", StringComparison.OrdinalIgnoreCase)))
        {
            warnings.Add(new ScanWarning(Relative(root, file.FullName), Message.Of("It's in ~mods_disabled without the .disabled ending. Unreal looks for .pak files in every subfolder of Paks, so the game probably still loads it.")));
        }

        // Um mod desativado no lugar, com .disabled no nome, é outro mod que o ligado de mesmo nome, se houver um.
        var groups = files
            .Where(f => IsPakFile(f.Name))
            .GroupBy(f => (Stem: Path.Combine(f.DirectoryName!, Path.GetFileNameWithoutExtension(GameLayout.ActiveName(f.Name))).ToUpperInvariant(), Renamed: GameLayout.IsDisabledName(f.Name)))
            .Select(g => new Group(Path.Combine(g.First().DirectoryName!, Path.GetFileNameWithoutExtension(GameLayout.ActiveName(g.First().Name))), [.. g.OrderBy(f => f.FullName, StringComparer.OrdinalIgnoreCase)]))
            .OrderBy(g => g.Stem, StringComparer.OrdinalIgnoreCase)
            .ThenBy(g => g.IsRenamed)
            .ToList();
        foreach (var group in groups)
        {
            if (group.Problem is { } problem) warnings.Add(new ScanWarning(IdOf(group), problem));
        }

        var options = new ParallelOptions { MaxDegreeOfParallelism = Parallelism, CancellationToken = cancellation };
        var fingerprints = new string[groups.Count];
        var contents = new IReadOnlyList<ListedAsset>?[groups.Count];
        await Parallel.ForEachAsync(Enumerable.Range(0, groups.Count), options, async (i, token) =>
        {
            fingerprints[i] = await FingerprintAsync(groups[i], token);
            contents[i] = known?.Find(fingerprints[i]);
        });

        var failures = new ConcurrentDictionary<string, Message>(StringComparer.OrdinalIgnoreCase);
        var listings = await ListContainersAsync([.. groups.Where((g, i) => contents[i] is null && !g.IsRenamed)], failures, cancellation);
        await Parallel.ForEachAsync(Enumerable.Range(0, groups.Count).Where(i => contents[i] is null), options, async (i, token) =>
        {
            // As ferramentas só abrem arquivos com o nome de sempre; um desativado é lido quando alguém pedir por ele.
            var read = groups[i].IsRenamed ? null : await ReadContentAsync(groups[i], listings.GetValueOrDefault(groups[i].Stem), failures, token);
            contents[i] = read ?? [];
            // Um mod que não pôde ser lido é tentado de novo na próxima varredura.
            if (read is not null) known?.Save(fingerprints[i], read);
        });
        warnings.AddRange(groups.Where(g => !g.IsRenamed && failures.ContainsKey(g.Stem)).Select(g => new ScanWarning(IdOf(g), failures[g.Stem])));
        var catalog = await archives;
        var generated = FindGenerated(files);
        var mods = new ModPackage[groups.Count];
        Parallel.For(0, groups.Count, options, i =>
        {
            mods[i] = Describe(groups[i], IdOf(groups[i]), logicMods, enabled, fingerprints[i], contents[i]!, groups[i].IsRenamed ? null : failures.GetValueOrDefault(groups[i].Stem), catalog);
            if (generated.GetValueOrDefault(groups[i].Stem) is { } manifest) mods[i] = mods[i] with { GeneratedAs = manifest.Kind, MadeFrom = [.. manifest.Inputs.Select(m => new PackageInput(m.Mod, m.Fingerprint, m.Archive))] };
        });
        return new PakScan(mods, warnings, groups.Where(g => !g.IsRenamed && failures.ContainsKey(g.Stem)).Select(IdOf).ToHashSet());

        string IdOf(Group group) => (logicMods ? "LogicMods/" : "") + Relative(root, group.Stem);
    }

    /// <summary>
    /// Uma subpasta por vez, em paralelo: visto do WSL, o disco do Windows leva milissegundos para
    /// responder por cada arquivo. Os <see cref="FileInfo"/> já vêm com tamanho e data.
    /// </summary>
    private static List<FileInfo> FindFiles(string root)
    {
        var top = new DirectoryInfo(root);
        return top.EnumerateDirectories()
            .AsParallel().WithDegreeOfParallelism(Parallelism)
            .SelectMany(d => d.EnumerateFiles("*", SearchOption.AllDirectories).ToList())
            .AsEnumerable()
            .Concat(top.EnumerateFiles())
            .OrderBy(f => f.FullName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// O manifesto dos pacotes gerados pelo SBModKit, pelo caminho sem extensão. Ele fica na pasta do pacote, e o de um desligado
    /// também tem o final que o desativa.
    /// </summary>
    private static Dictionary<string, BuildManifest> FindGenerated(IEnumerable<FileInfo> files)
    {
        var found = new Dictionary<string, BuildManifest>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files.Where(f => GameLayout.ActiveName(f.Name).Equals(BuildManifest.FileName, StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                var manifest = BuildManifest.Load(file.FullName);
                found.TryAdd(Path.Combine(file.DirectoryName!, manifest.Package), manifest);
            }
            catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                // Outro programa também pode ter um manifest.json; não é um pacote daqui.
            }
        }
        return found;
    }

    private sealed record Group(string Stem, IReadOnlyList<FileInfo> Files)
    {
        public FileInfo? Find(string extension) => Files.FirstOrDefault(f => ExtensionOf(f).Equals(extension, StringComparison.OrdinalIgnoreCase));

        /// <summary>Os arquivos têm o final que os esconde do jogo.</summary>
        public bool IsRenamed => Files.Any(f => GameLayout.IsDisabledName(f.Name));

        public bool HasContainer => Find(".utoc") is not null && Find(".ucas") is not null;

        public Message? Problem => (Find(".utoc"), Find(".ucas"), Find(".pak")) switch
        {
            (not null, null, _) => Message.Of("Incomplete trio: the .ucas is missing. The game doesn't load this mod."),
            (null, not null, _) => Message.Of("Incomplete trio: the .utoc is missing. The game doesn't load this mod."),
            (not null, not null, null) => Message.Of("Incomplete trio: the .pak is missing. Without it the game doesn't mount the container."),
            _ => null,
        };
    }

    /// <summary>
    /// Uma chamada do retoc por pasta, em vez de uma por mod: abrir o processo é o que custa. Se a
    /// pasta tiver algum container que o retoc não abre, ele recusa a pasta inteira; nesse caso os
    /// mods dela são lidos um a um, para um mod ruim não esconder os outros.
    /// </summary>
    /// <param name="failures">Recebe o motivo de cada container que o retoc não abriu.</param>
    private async Task<Dictionary<string, IReadOnlyList<ContainerChunk>>> ListContainersAsync(
        IReadOnlyList<Group> groups, ConcurrentDictionary<string, Message> failures, CancellationToken cancellation)
    {
        var options = new ParallelOptions { MaxDegreeOfParallelism = Parallelism, CancellationToken = cancellation };
        var result = new Dictionary<string, IReadOnlyList<ContainerChunk>>(StringComparer.OrdinalIgnoreCase);
        var single = new List<Group>();
        var folders = new List<IGrouping<string, Group>>();
        foreach (var folder in groups.Where(g => g.Find(".utoc") is not null).GroupBy(g => Path.GetDirectoryName(g.Stem)!, StringComparer.OrdinalIgnoreCase))
        {
            if (folder.All(g => g.HasContainer)) folders.Add(folder);
            else single.AddRange(folder.Where(g => g.HasContainer));
        }

        await Parallel.ForEachAsync(folders, options, async (folder, token) =>
        {
            try
            {
                var chunks = (await retoc.ListAsync(folder.Key, cancellation: token)).ToLookup(c => c.Container, StringComparer.OrdinalIgnoreCase);
                lock (result)
                {
                    foreach (var group in folder) result[group.Stem] = [.. chunks[Path.GetFileName(group.Stem)]];
                }
            }
            catch (ToolchainException)
            {
                lock (single) single.AddRange(folder);
            }
        });

        await Parallel.ForEachAsync(single, options, async (group, token) =>
        {
            try
            {
                var chunks = await retoc.ListAsync(group.Find(".utoc")!.FullName, cancellation: token);
                lock (result) result[group.Stem] = chunks;
            }
            catch (ToolchainException e)
            {
                failures[group.Stem] = Message.Of($"retoc couldn't read the container: {e.Message.Split('\n')[^1]}");
            }
        });
        return result;
    }

    /// <summary>Assets do mod; nulo se alguma ferramenta falhou.</summary>
    private async Task<IReadOnlyList<ListedAsset>?> ReadContentAsync(
        Group group, IReadOnlyList<ContainerChunk>? chunks, ConcurrentDictionary<string, Message> failures, CancellationToken cancellation)
    {
        var complete = chunks is not null || !group.HasContainer;
        var assets = new List<ListedAsset>();
        if (chunks is not null) assets.AddRange(FromContainer(chunks));

        var pak = group.Find(".pak");
        if (pak is not null && (chunks is null || pak.Length > StubLimit))
        {
            try
            {
                var seen = assets.Select(a => a.GamePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
                assets.AddRange(FromPak(await repak.ListAsync(pak.FullName, cancellation)).Where(a => seen.Add(a.GamePath)));
            }
            catch (ToolchainException e)
            {
                complete = false;
                failures.TryAdd(group.Stem, Message.Of($"repak couldn't read the pak: {e.Message.Split('\n')[^1]}"));
            }
        }
        return complete ? assets : null;
    }

    /// <param name="failure">Por que as ferramentas não conseguiram ler os assets; nulo se conseguiram.</param>
    private ModPackage Describe(
        Group group, string id, bool logicMods, bool enabled, string fingerprint, IReadOnlyList<ListedAsset> assets, Message? failure, ArchiveCatalog archives)
    {
        var name = Path.GetFileName(group.Stem);
        return new ModPackage
        {
            Id = id,
            Name = name,
            Folder = Path.GetDirectoryName(group.Stem)!,
            Kind = logicMods ? ModKind.LogicMod : group.Find(".utoc") is null && group.Find(".ucas") is null ? ModKind.LegacyPak : ModKind.Zen,
            Files = [.. group.Files.Select(f => f.FullName)],
            Fingerprint = fingerprint,
            Enabled = enabled && !group.IsRenamed && group.Problem is null,
            EnabledSource = (enabled, group.IsRenamed, group.Problem) switch
            {
                (false, _, _) => ModPackage.InDisabledFolder,
                (_, true, _) => Message.Of("with .disabled in the name"),
                (_, _, not null) => Message.Of("incomplete trio"),
                _ => null,
            },
            Detail = group.Problem ?? failure,
            Archive = archives.Match(group.Files, name, Path.GetFileName(Path.GetDirectoryName(group.Stem)!)),
            Assets = [.. assets.Select(a => Classify(a, known))],
        };
    }

    /// <summary>
    /// O mod foi feito para LogicMods: traz o Blueprint que o UE4SS carrega pelo nome do pak. Um que só traz uma cópia do
    /// Blueprint de outro mod não é um deles.
    /// </summary>
    public static bool IsLogicMod(string name, IEnumerable<ProvidedAsset> assets) =>
        assets.Any(a => a.GamePath.Equals($"/Game/Mods/{name}/ModActor", StringComparison.OrdinalIgnoreCase));

    public static ProvidedAsset Classify(ListedAsset asset, IModIndex? known)
    {
        var exact = known?.ClassOf(asset.GamePath);
        return new ProvidedAsset(
            asset.GamePath, asset.FilePath, asset.PackageId, exact ?? AssetClassifier.Guess(asset.GamePath, asset.HasBulkData), exact is null, asset.Size, asset.HasBulkData, asset.ContentHash);
    }

    private IEnumerable<ListedAsset> FromContainer(IReadOnlyList<ContainerChunk> chunks)
    {
        var bulk = chunks
            .Where(c => c.FilePath is not null && c.Type.EndsWith("BulkData", StringComparison.Ordinal))
            .ToLookup(c => GamePath.FromFilePath(c.FilePath!), StringComparer.OrdinalIgnoreCase);
        foreach (var chunk in chunks.Where(c => c.IsPackage && c.FilePath is not null).OrderBy(c => c.FilePath, StringComparer.OrdinalIgnoreCase))
        {
            var labelled = GamePath.FromFilePath(chunk.FilePath!);
            // O caminho dentro do container é só um rótulo; se o vanilla tem um pacote com este ID,
            // é ele que está sendo substituído.
            var gamePath = vanilla?.FilePathOf(chunk.PackageId!.Value) is { } original ? GamePath.FromFilePath(original) : labelled;
            var extra = bulk[labelled].ToList();
            yield return new ListedAsset(gamePath, chunk.FilePath!, chunk.PackageId, chunk.Size + extra.Sum(c => c.Size), extra.Any(c => c.Size > 0), HashOf([chunk, .. extra]));
        }
    }

    /// <summary>O container guarda o hash de cada pedaço. Um empacotador que os deixasse zerados faria tudo parecer igual.</summary>
    private static string? HashOf(IReadOnlyList<ContainerChunk> chunks) =>
        chunks.Any(c => c.ContentHash is null || c.ContentHash.All(h => h == '0'))
            ? null
            : string.Join('+', chunks.Select(c => $"{c.Type}:{c.ContentHash}").Order(StringComparer.Ordinal));

    private static IEnumerable<ListedAsset> FromPak(IReadOnlyList<string> files)
    {
        var bulk = files.Where(f => f.EndsWith(".ubulk", StringComparison.OrdinalIgnoreCase)).Select(GamePath.FromFilePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files)
        {
            // .uexp e .ubulk acompanham o .uasset.
            if (GamePath.IsAssetFile(file) && Path.GetExtension(file).ToLowerInvariant() is not (".uasset" or ".umap")) continue;
            var gamePath = GamePath.FromFilePath(file);
            yield return new ListedAsset(gamePath, file, null, 0, bulk.Contains(gamePath));
        }
    }

    private static async Task<string> FingerprintAsync(Group group, CancellationToken cancellation)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var file in group.Files)
        {
            var extension = ExtensionOf(file).ToLowerInvariant();
            hash.AppendData(Encoding.UTF8.GetBytes($"{extension}:{file.Length}\n"));
            switch (extension)
            {
                case ".utoc":
                    hash.AppendData(await File.ReadAllBytesAsync(file.FullName, cancellation));
                    break;
                case ".pak":
                {
                    // O índice, com o hash de cada arquivo, fica no fim do .pak.
                    const int tail = 64 * 1024;
                    await using var stream = file.OpenRead();
                    stream.Seek(-Math.Min(tail, stream.Length), SeekOrigin.End);
                    var buffer = new byte[Math.Min(tail, stream.Length)];
                    await stream.ReadExactlyAsync(buffer, cancellation);
                    hash.AppendData(buffer);
                    break;
                }
            }
        }
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private static string ExtensionOf(FileInfo file) => Path.GetExtension(GameLayout.ActiveName(file.Name));

    private static string Relative(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');
}

/// <param name="Unread">Os IDs dos mods cujos assets as ferramentas não conseguiram ler; o motivo está no <see cref="ModPackage.Detail"/>.</param>
internal sealed record PakScan(IReadOnlyList<ModPackage> Mods, IReadOnlyList<ScanWarning> Warnings, IReadOnlySet<string> Unread);

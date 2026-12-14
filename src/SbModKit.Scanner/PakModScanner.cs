using System.Security.Cryptography;
using System.Text;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Toolchain;

namespace SbModKit.Scanner;

/// <summary>Mods em pak: <c>~mods</c>, <c>~mods_disabled</c> e <c>LogicMods</c>.</summary>
internal sealed class PakModScanner(Retoc retoc, Repak repak, IPackageIndex? vanilla, ArchiveCatalog archives)
{
    private const int Parallelism = 16;

    /// <summary>Um stub tem cerca de 350 bytes; acima disto o .pak traz arquivos de verdade.</summary>
    private const long StubLimit = 1024;

    private static readonly string[] ContainerExtensions = [".utoc", ".ucas", ".pak"];
    private static readonly string[] ArchiveExtensions = [".zip", ".7z", ".rar"];

    public async Task<(IReadOnlyList<ModPackage> Mods, IReadOnlyList<ScanWarning> Warnings)> ScanAsync(
        string root, bool logicMods, bool enabled, CancellationToken cancellation)
    {
        if (!Directory.Exists(root)) return ([], []);
        var warnings = new List<ScanWarning>();
        var files = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).ToList();
        foreach (var file in files.Where(f => ArchiveExtensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)))
        {
            warnings.Add(new ScanWarning(Relative(root, file), "Arquivo compactado dentro da pasta de mods: o jogo não o lê."));
        }

        var groups = files
            .Where(f => ContainerExtensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            .GroupBy(f => Path.Combine(Path.GetDirectoryName(f)!, Path.GetFileNameWithoutExtension(f)), StringComparer.OrdinalIgnoreCase)
            .Select(g => new Group(g.Key, [.. g.OrderBy(f => f, StringComparer.OrdinalIgnoreCase)]))
            .OrderBy(g => g.Stem, StringComparer.OrdinalIgnoreCase)
            .ToList();
        foreach (var group in groups)
        {
            if (group.Problem is { } problem) warnings.Add(new ScanWarning(Relative(root, group.Stem), problem));
        }

        var listings = await ListContainersAsync(groups, warnings, cancellation);
        var mods = new ModPackage[groups.Count];
        await Parallel.ForEachAsync(
            Enumerable.Range(0, groups.Count),
            new ParallelOptions { MaxDegreeOfParallelism = Parallelism, CancellationToken = cancellation },
            async (i, token) => mods[i] = await DescribeAsync(groups[i], root, logicMods, enabled, listings.GetValueOrDefault(groups[i].Stem), warnings, token));
        return (mods, warnings);
    }

    private sealed record Group(string Stem, IReadOnlyList<string> Files)
    {
        public string? Find(string extension) => Files.FirstOrDefault(f => f.EndsWith(extension, StringComparison.OrdinalIgnoreCase));

        public bool HasContainer => Find(".utoc") is not null && Find(".ucas") is not null;

        public string? Problem => (Find(".utoc"), Find(".ucas"), Find(".pak")) switch
        {
            (not null, null, _) => "Trio incompleto: falta o .ucas. O jogo não carrega este mod.",
            (null, not null, _) => "Trio incompleto: falta o .utoc. O jogo não carrega este mod.",
            (not null, not null, null) => "Trio incompleto: falta o .pak. Sem ele o jogo não monta o container.",
            _ => null,
        };
    }

    /// <summary>
    /// Uma chamada do retoc por pasta, em vez de uma por mod: abrir o processo é o que custa. Se a
    /// pasta tiver algum container que o retoc não abre, ele recusa a pasta inteira; nesse caso os
    /// mods dela são lidos um a um, para um mod ruim não esconder os outros.
    /// </summary>
    private async Task<Dictionary<string, IReadOnlyList<ContainerChunk>>> ListContainersAsync(
        IReadOnlyList<Group> groups, List<ScanWarning> warnings, CancellationToken cancellation)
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
                var chunks = await retoc.ListAsync(group.Find(".utoc")!, cancellation: token);
                lock (result) result[group.Stem] = chunks;
            }
            catch (ToolchainException e)
            {
                lock (warnings) warnings.Add(new ScanWarning(Path.GetFileName(group.Stem), "O retoc não conseguiu ler o container: " + e.Message.Split('\n')[^1]));
            }
        });
        return result;
    }

    private async Task<ModPackage> DescribeAsync(
        Group group, string root, bool logicMods, bool enabled, IReadOnlyList<ContainerChunk>? chunks, List<ScanWarning> warnings, CancellationToken cancellation)
    {
        var assets = new List<ProvidedAsset>();
        if (chunks is not null) assets.AddRange(FromContainer(chunks));

        var pak = group.Find(".pak");
        if (pak is not null && (chunks is null || new FileInfo(pak).Length > StubLimit))
        {
            try
            {
                var known = assets.Select(a => a.GamePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
                assets.AddRange(FromPak(await repak.ListAsync(pak, cancellation)).Where(a => known.Add(a.GamePath)));
            }
            catch (ToolchainException e)
            {
                lock (warnings) warnings.Add(new ScanWarning(Path.GetFileName(pak), "O repak não conseguiu ler o pak: " + e.Message.Split('\n')[^1]));
            }
        }

        var name = Path.GetFileName(group.Stem);
        return new ModPackage
        {
            Id = (logicMods ? "LogicMods/" : "") + Relative(root, group.Stem),
            Name = name,
            Folder = Path.GetDirectoryName(group.Stem)!,
            Kind = logicMods ? ModKind.LogicMod : group.Find(".utoc") is null && group.Find(".ucas") is null ? ModKind.LegacyPak : ModKind.Zen,
            Files = group.Files,
            Fingerprint = await FingerprintAsync(group, cancellation),
            Enabled = enabled && group.Problem is null,
            EnabledSource = enabled ? (group.Problem is null ? null : "trio incompleto") : "~mods_disabled",
            Detail = group.Problem,
            Archive = archives.Match(group.Files, name, Path.GetFileName(Path.GetDirectoryName(group.Stem)!)),
            Assets = assets,
        };
    }

    private IEnumerable<ProvidedAsset> FromContainer(IReadOnlyList<ContainerChunk> chunks)
    {
        var bulk = chunks
            .Where(c => c.FilePath is not null && c.Type.EndsWith("BulkData", StringComparison.Ordinal))
            .GroupBy(c => GamePath.FromFilePath(c.FilePath!), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Sum(c => c.Size), StringComparer.OrdinalIgnoreCase);
        foreach (var chunk in chunks.Where(c => c.IsPackage && c.FilePath is not null).OrderBy(c => c.FilePath, StringComparer.OrdinalIgnoreCase))
        {
            var labelled = GamePath.FromFilePath(chunk.FilePath!);
            // O caminho dentro do container é só um rótulo; se o vanilla tem um pacote com este ID,
            // é ele que está sendo substituído.
            var gamePath = vanilla?.FilePathOf(chunk.PackageId!.Value) is { } original ? GamePath.FromFilePath(original) : labelled;
            var extra = bulk.GetValueOrDefault(labelled);
            yield return new ProvidedAsset(gamePath, chunk.FilePath!, chunk.PackageId, AssetClassifier.Guess(gamePath, extra > 0), true, chunk.Size + extra, extra > 0);
        }
    }

    private static IEnumerable<ProvidedAsset> FromPak(IReadOnlyList<string> files)
    {
        var bulk = files.Where(f => f.EndsWith(".ubulk", StringComparison.OrdinalIgnoreCase)).Select(GamePath.FromFilePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files)
        {
            // .uexp e .ubulk acompanham o .uasset.
            if (GamePath.IsAssetFile(file) && Path.GetExtension(file).ToLowerInvariant() is not (".uasset" or ".umap")) continue;
            var gamePath = GamePath.FromFilePath(file);
            var hasBulk = bulk.Contains(gamePath);
            yield return new ProvidedAsset(gamePath, file, null, AssetClassifier.Guess(gamePath, hasBulk), true, 0, hasBulk);
        }
    }

    private static async Task<string> FingerprintAsync(Group group, CancellationToken cancellation)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var file in group.Files)
        {
            var info = new FileInfo(file);
            hash.AppendData(Encoding.UTF8.GetBytes($"{info.Extension.ToLowerInvariant()}:{info.Length}\n"));
            switch (info.Extension.ToLowerInvariant())
            {
                case ".utoc":
                    hash.AppendData(await File.ReadAllBytesAsync(file, cancellation));
                    break;
                case ".pak":
                {
                    // O índice, com o hash de cada arquivo, fica no fim do .pak.
                    const int tail = 64 * 1024;
                    await using var stream = File.OpenRead(file);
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

    private static string Relative(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');
}

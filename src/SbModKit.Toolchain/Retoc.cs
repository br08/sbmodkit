using System.Globalization;
using System.Text.RegularExpressions;
using SbModKit.Core;

namespace SbModKit.Toolchain;

/// <summary>Um chunk listado por <c>retoc list</c>.</summary>
/// <param name="Container">Nome do .utoc, sem extensão.</param>
/// <param name="FilePath">Caminho dentro do container (<c>SB/Content/…</c>) ou nulo.</param>
/// <param name="ImportedPackages">IDs dos pacotes que este importa; vazio se não foi pedido.</param>
public sealed record ContainerChunk(
    string Container,
    string ChunkId,
    string Type,
    ulong? PackageId,
    long Size,
    string? ContentHash,
    string? FilePath,
    IReadOnlyList<ulong> ImportedPackages)
{
    /// <summary>Tipo dos chunks que contêm o asset em si; os outros são bulk data, shaders etc.</summary>
    public const string ExportBundle = "ExportBundleData";

    public bool IsPackage => Type == ExportBundle && PackageId is not null;

    public string? GamePath => FilePath is null ? null : Core.GamePath.FromFilePath(FilePath);
}

public sealed record LegacyExtraction(int Extracted, int Failed, IReadOnlyList<string> Errors);

/// <summary>Invólucro do <c>retoc</c> 0.1.5: containers IoStore (Zen) ↔ assets legacy.</summary>
public sealed partial class Retoc(ToolSet tools)
{
    public const string EngineVersion = "UE4_26";

    /// <summary>
    /// Lista o conteúdo de um <c>.utoc</c> (ou de uma pasta com vários) sem extrair nada.
    /// Numa pasta, o retoc não desce em subpastas.
    /// </summary>
    public async Task<IReadOnlyList<ContainerChunk>> ListAsync(
        string utocOrDirectory, bool includeImports = false, CancellationToken cancellation = default)
    {
        List<string> args = ["list", "--all", "--hash", "--package", "--size", "--path"];
        if (includeImports) args.Add("--store");
        args.Add(HostPath.ForTool(utocOrDirectory));
        var result = (await ToolProcess.RunAsync(tools.Retoc, args, cancellation)).EnsureSuccess();
        return ParseList(result.StdOut);
    }

    /// <summary>Converte assets Zen para legacy. Os filtros são trechos do caminho (<c>SB/Content/…</c>).</summary>
    public async Task<LegacyExtraction> ToLegacyAsync(
        string utocOrDirectory, string outputDirectory, IReadOnlyCollection<string> filters, CancellationToken cancellation = default)
    {
        Directory.CreateDirectory(outputDirectory);
        var extracted = 0;
        var failed = 0;
        var errors = new List<string>();
        foreach (var batch in Batches(filters))
        {
            List<string> args = ["to-legacy", "--no-shaders", "--no-script-objects", "--version", EngineVersion];
            foreach (var filter in batch) args.AddRange(["-f", filter]);
            args.Add(HostPath.ForTool(utocOrDirectory));
            args.Add(HostPath.ForTool(outputDirectory));
            var result = (await ToolProcess.RunAsync(tools.Retoc, args, cancellation)).EnsureSuccess();

            // O código de saída é 0 mesmo quando nada foi extraído: só os contadores dizem a verdade.
            var summary = ExtractedPattern().Match(result.StdOut);
            if (!summary.Success) throw new ToolchainException(Tr($"Unexpected output from retoc to-legacy:\n{result.Tail()}"));
            extracted += int.Parse(summary.Groups[1].ValueSpan, CultureInfo.InvariantCulture);
            failed += int.Parse(summary.Groups[2].ValueSpan, CultureInfo.InvariantCulture);
            errors.AddRange(result.StdOut.Split('\n', StringSplitOptions.TrimEntries).Where(l => l.StartsWith("Failed to convert", StringComparison.Ordinal)));
        }
        return new LegacyExtraction(extracted, failed, errors);
    }

    /// <summary>Empacota uma árvore legacy (<c>SB/Content/…</c>) no trio .utoc/.ucas/.pak.</summary>
    public async Task ToZenAsync(string legacyDirectory, string outputUtoc, CancellationToken cancellation = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputUtoc))!);
        var result = await ToolProcess.RunAsync(
            tools.Retoc,
            ["to-zen", HostPath.ForTool(legacyDirectory), HostPath.ForTool(outputUtoc), "--version", EngineVersion],
            cancellation);
        result.EnsureSuccess();
        foreach (var extension in (string[])[".utoc", ".ucas", ".pak"])
        {
            var file = Path.ChangeExtension(outputUtoc, extension);
            if (!File.Exists(file)) throw new ToolchainException(Tr($"retoc to-zen finished without errors, but didn't produce {file}:\n{result.Tail()}"));
        }
    }

    /// <summary>
    /// Confere os hashes de um container. Só vale para pacotes gerados pelo próprio retoc: outros
    /// empacotadores gravam o hash do cabeçalho de outro jeito e falham aqui mesmo estando íntegros.
    /// </summary>
    public async Task<bool> VerifyAsync(string utoc, CancellationToken cancellation = default)
    {
        var result = await ToolProcess.RunAsync(tools.Retoc, ["verify", HostPath.ForTool(utoc)], cancellation);
        return result.ExitCode == 0 && (result.StdOut + result.StdErr).Contains("verified", StringComparison.OrdinalIgnoreCase);
    }

    public async Task<ContainerInfo> InfoAsync(string utoc, CancellationToken cancellation = default)
    {
        var result = (await ToolProcess.RunAsync(tools.Retoc, ["info", HostPath.ForTool(utoc)], cancellation)).EnsureSuccess();
        var values = result.StdOut.Split('\n', StringSplitOptions.TrimEntries)
            .Select(line => line.Split(": ", 2))
            .Where(parts => parts.Length == 2)
            .GroupBy(parts => parts[0])
            .ToDictionary(g => g.Key, g => g.First()[1]);
        return new ContainerInfo(
            values.GetValueOrDefault("version") ?? throw new ToolchainException(Tr($"Unexpected output from retoc info:\n{result.Tail()}")),
            values.GetValueOrDefault("mount_point") ?? "");
    }

    public async Task UnpackRawAsync(string utoc, string outputDirectory, CancellationToken cancellation = default) =>
        (await ToolProcess.RunAsync(tools.Retoc, ["unpack-raw", HostPath.ForTool(utoc), HostPath.ForTool(outputDirectory)], cancellation)).EnsureSuccess();

    public async Task PackRawAsync(string inputDirectory, string outputUtoc, CancellationToken cancellation = default) =>
        (await ToolProcess.RunAsync(tools.Retoc, ["pack-raw", HostPath.ForTool(inputDirectory), HostPath.ForTool(outputUtoc)], cancellation)).EnsureSuccess();

    internal static IReadOnlyList<ContainerChunk> ParseList(string output)
    {
        var chunks = new List<ContainerChunk>();
        foreach (var raw in output.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.Length == 0) continue;
            // O nome do container vem primeiro e pode ter espaços; o ID hexadecimal do chunk é a âncora.
            var match = ListPattern().Match(line);
            if (!match.Success) throw new ToolchainException(Tr($"Unexpected line from retoc list: {line}"));

            var path = match.Groups["path"].Value;
            var imports = new List<ulong>();
            var store = path.IndexOf(" \"", StringComparison.Ordinal);
            if (store >= 0)
            {
                foreach (Match id in PackageIdPattern().Matches(path[store..]))
                {
                    imports.Add(ulong.Parse(id.Groups[1].ValueSpan, CultureInfo.InvariantCulture));
                }
                path = path[..store];
            }
            chunks.Add(new ContainerChunk(
                match.Groups["container"].Value.TrimEnd(),
                match.Groups["chunk"].Value,
                match.Groups["type"].Value,
                ulong.TryParse(match.Groups["package"].ValueSpan, CultureInfo.InvariantCulture, out var package) ? package : null,
                long.Parse(match.Groups["size"].ValueSpan, CultureInfo.InvariantCulture),
                match.Groups["hash"].Value,
                path == "-" ? null : GamePath.NormalizeFilePath(path),
                imports));
        }
        return chunks;
    }

    private static IEnumerable<IReadOnlyList<string>> Batches(IReadOnlyCollection<string> filters)
    {
        if (filters.Count == 0)
        {
            yield return [];
            yield break;
        }
        var batch = new List<string>();
        var length = 0;
        foreach (var filter in filters)
        {
            if (batch.Count > 0 && length + filter.Length + 6 > ToolProcess.SafeCommandLength)
            {
                yield return batch;
                batch = [];
                length = 0;
            }
            batch.Add(filter);
            length += filter.Length + 6;
        }
        yield return batch;
    }

    [GeneratedRegex(@"^(?<container>.*?)\s+(?<chunk>[0-9a-f]{24}) (?<hash>[0-9a-f]{64}) (?<package>\d+|-)\s+(?<type>\w+)\s+(?<size>\d+) (?<path>.*)$")]
    private static partial Regex ListPattern();

    [GeneratedRegex(@"FPackageId\((\d+)\)")]
    private static partial Regex PackageIdPattern();

    [GeneratedRegex(@"Extracted (\d+) \((\d+) failed\) legacy assets")]
    private static partial Regex ExtractedPattern();
}

public sealed record ContainerInfo(string TocVersion, string MountPoint);

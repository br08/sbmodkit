using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using SbModKit.Core;
using SbModKit.Core.Domain;

namespace SbModKit.Scanner;

/// <summary>
/// Liga mods instalados aos arquivos baixados. A data dos arquivos em <c>~mods</c> é a da
/// instalação; a data do mod, que decide se ele é mais velho que o jogo, só existe no download.
/// </summary>
public sealed partial class ArchiveCatalog
{
    private static readonly string[] Extensions = [".zip", ".7z", ".rar"];

    private readonly Dictionary<(string Name, long Size), List<SourceArchive>> _byContent = [];
    private readonly List<(string Key, SourceArchive Archive)> _byTitle = [];

    public static ArchiveCatalog Empty { get; } = new();

    public static ArchiveCatalog Load(string? directory)
    {
        if (directory is null || !Directory.Exists(directory)) return Empty;
        var catalog = new ArchiveCatalog();
        var files = Directory.EnumerateFiles(directory)
            .Where(f => Extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var read = files.AsParallel().AsOrdered().Select(f => (File: f, Entries: ReadEntries(f))).ToList();
        foreach (var (file, entries) in read)
        {
            var archive = Describe(Path.GetFileName(file), entries.Count > 0 ? entries.Max(e => e.Date) : null);
            catalog._byTitle.Add((Simplify(Title(archive.FileName)), archive));
            foreach (var entry in entries)
            {
                var key = (entry.Name.ToLowerInvariant(), entry.Size);
                if (!catalog._byContent.TryGetValue(key, out var list)) catalog._byContent[key] = list = [];
                list.Add(archive);
            }
        }
        return catalog;
    }

    /// <summary>
    /// Procura primeiro pelo conteúdo (nome e tamanho exatos dentro do zip) e só então pelo título.
    /// O .NET não lê .7z e .rar, então para esses só existe o título.
    /// </summary>
    public SourceArchive? Match(IReadOnlyList<FileInfo> modFiles, string modName, string modFolder)
    {
        var main = modFiles.FirstOrDefault(f => GameLayout.ActiveName(f.Name).EndsWith(".ucas", StringComparison.OrdinalIgnoreCase)) ?? modFiles.FirstOrDefault();
        if (main is { Exists: true } && _byContent.TryGetValue((GameLayout.ActiveName(main.Name).ToLowerInvariant(), main.Length), out var exact))
        {
            return exact.MaxBy(a => a.PublishedAt ?? DateTimeOffset.MinValue);
        }
        foreach (var name in (string[])[modFolder, modName])
        {
            var wanted = Simplify(name);
            if (wanted.Length < 6) continue;
            var found = _byTitle.Where(t => t.Key == wanted).Select(t => t.Archive).MaxBy(a => a.PublishedAt ?? DateTimeOffset.MinValue);
            if (found is not null) return found;
        }
        return null;
    }

    /// <summary>Interpreta os dois padrões de nome do Nexus; sem eles, usa a data dada.</summary>
    public static SourceArchive Describe(string fileName, DateTimeOffset? fallback = null)
    {
        var stem = Path.GetFileNameWithoutExtension(fileName);
        if (ClassicPattern().Match(stem) is { Success: true } classic)
        {
            return new SourceArchive(
                fileName,
                DateTimeOffset.FromUnixTimeSeconds(long.Parse(classic.Groups["time"].ValueSpan, CultureInfo.InvariantCulture)),
                int.Parse(classic.Groups["id"].ValueSpan, CultureInfo.InvariantCulture));
        }
        if (IsoPattern().Match(stem) is { Success: true } iso)
        {
            return new SourceArchive(
                fileName,
                DateTimeOffset.ParseExact(iso.Groups["time"].ValueSpan, "yyyy-MM-dd'T'HH-mm'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal),
                int.Parse(iso.Groups["id"].ValueSpan, CultureInfo.InvariantCulture));
        }
        return new SourceArchive(fileName, fallback, null);
    }

    private static string Title(string fileName)
    {
        var stem = Path.GetFileNameWithoutExtension(fileName);
        if (ClassicPattern().Match(stem) is { Success: true } classic) return classic.Groups["title"].Value;
        return IsoPattern().Match(stem) is { Success: true } iso ? iso.Groups["title"].Value : stem;
    }

    private static string Simplify(string text) => string.Concat(text.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    private static IReadOnlyList<(string Name, long Size, DateTimeOffset Date)> ReadEntries(string file)
    {
        if (!file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) return [];
        try
        {
            using var zip = ZipFile.OpenRead(file);
            return [.. zip.Entries.Where(e => e.Name.Length > 0).Select(e => (e.Name, e.Length, e.LastWriteTime))];
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            // Download incompleto ou zip com formato fora do padrão: fica só o nome do arquivo.
            return [];
        }
    }

    // Nome-<id>-<versão>-<unix>
    [GeneratedRegex(@"^(?<title>.+?)-(?<id>\d{1,6})-.*?(?<time>1\d{9})$")]
    private static partial Regex ClassicPattern();

    // Nome <id> <versão> <data ISO> <código>
    [GeneratedRegex(@"^(?<title>.+) (?<id>\d{1,6}) \S+ (?<time>\d{4}-\d{2}-\d{2}T\d{2}-\d{2}Z) \w+$")]
    private static partial Regex IsoPattern();
}

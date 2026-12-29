using System.Globalization;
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
    private readonly Dictionary<(string Name, long Size), List<SourceArchive>> _byContent = [];
    private readonly List<(string Key, SourceArchive Archive)> _byTitle = [];
    private readonly List<(string Key, SourceArchive Archive)> _byPage = [];

    public static ArchiveCatalog Empty { get; } = new();

    /// <param name="known">O que já se leu de cada arquivo; sem ele, todos são abertos.</param>
    /// <param name="pages">As páginas do Nexus; sem elas, os mods ficam só com o nome dos arquivos.</param>
    public static async Task<ArchiveCatalog> LoadAsync(string? directory, IArchiveIndex? known, INexusPages? pages, CancellationToken cancellation)
    {
        if (pages is not null && directory is not null && Directory.Exists(directory)) await pages.UpdateAsync(FilesIn(directory), cancellation);
        return Load(directory, known, pages);
    }

    /// <summary>Como <see cref="LoadAsync"/>, só com as páginas que já são conhecidas.</summary>
    public static ArchiveCatalog Load(string? directory, IArchiveIndex? known = null, INexusPages? pages = null)
    {
        if (directory is null || !Directory.Exists(directory)) return Empty;
        var catalog = new ArchiveCatalog();
        foreach (var (file, content) in FilesIn(directory).AsParallel().AsOrdered().Select(f => (File: f, Content: Read(f, known))).ToList())
        {
            var entries = content.Files;
            var archive = Describe(file, DateOf(entries), pages);
            catalog._byTitle.Add((Simplify(TitleOf(archive.FileName)), archive));
            if (archive.PageName is { } page) catalog._byPage.Add((Simplify(page), archive));
            foreach (var entry in entries)
            {
                var key = (entry.Name.ToLowerInvariant(), entry.Size);
                if (!catalog._byContent.TryGetValue(key, out var list)) catalog._byContent[key] = list = [];
                list.Add(archive);
            }
        }
        return catalog;
    }

    /// <summary>Os arquivos compactados da pasta, sem os das subpastas.</summary>
    internal static List<FileInfo> FilesIn(string directory) =>
        [.. new DirectoryInfo(directory).EnumerateFiles().Where(f => GameLayout.IsArchive(f.Name)).OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase)];

    /// <summary>
    /// O que há no arquivo. Um que não pôde ser lido, como um download incompleto, fica sem arquivos e com o motivo.
    /// </summary>
    internal static ArchiveContent Read(FileInfo file, IArchiveIndex? known)
    {
        if (known?.Find(file) is { } saved) return saved;
        ArchiveContent content;
        try
        {
            content = new ArchiveContent { Files = ModArchive.List(file.FullName) };
        }
        catch (ModArchiveException e)
        {
            content = new ArchiveContent { Files = [], Problem = e.Reason };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Pode ser só por agora, como um download em andamento: não fica guardado.
            return new ArchiveContent { Files = [], Problem = Message.Raw(e.Message) };
        }
        known?.Save(file, content);
        return content;
    }

    internal static DateTimeOffset? DateOf(IReadOnlyList<ArchivedFile> files) => files.Max(f => f.Date);

    /// <summary>
    /// Procura primeiro pelo conteúdo, o nome e o tamanho exatos dentro do arquivo baixado, e só então pelo título e, por
    /// último, pelo nome da página, que é o que o programa dá à pasta do mod.
    /// </summary>
    public SourceArchive? Match(IReadOnlyList<FileInfo> modFiles, string modName, string modFolder)
    {
        var main = modFiles.FirstOrDefault(f => GameLayout.ActiveName(f.Name).EndsWith(".ucas", StringComparison.OrdinalIgnoreCase)) ?? modFiles.FirstOrDefault();
        if (main is not null && MatchContent(main) is { } exact) return exact;
        foreach (var (name, known) in new[] { (modFolder, _byTitle), (modName, _byTitle), (modFolder, _byPage) })
        {
            var wanted = Simplify(name);
            if (wanted.Length < 6) continue;
            var found = known.Where(t => t.Key == wanted).Select(t => t.Archive).MaxBy(a => a.PublishedAt ?? DateTimeOffset.MinValue);
            if (found is not null) return found;
        }
        return null;
    }

    /// <summary>O arquivo baixado em que há um com este nome e este tamanho; de vários, o mais novo.</summary>
    public SourceArchive? MatchContent(FileInfo file) =>
        file.Exists && _byContent.TryGetValue((GameLayout.ActiveName(file.Name).ToLowerInvariant(), file.Length), out var found)
            ? found.MaxBy(a => a.PublishedAt ?? DateTimeOffset.MinValue)
            : null;

    /// <summary>O que o nome do arquivo diz dele, com a página do Nexus, se ela é conhecida.</summary>
    internal static SourceArchive Describe(FileInfo file, DateTimeOffset? fallback, INexusPages? pages)
    {
        var archive = Describe(file.Name, fallback);
        return pages?.Find(file) is { } page ? archive with { NexusId = page.Id, PageName = page.Name } : archive;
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

    /// <summary>O nome do arquivo sem o número, a versão e a data que o Nexus acrescenta.</summary>
    public static string TitleOf(string fileName)
    {
        var stem = Path.GetFileNameWithoutExtension(fileName);
        if (ClassicPattern().Match(stem) is { Success: true } classic) return classic.Groups["title"].Value;
        return IsoPattern().Match(stem) is { Success: true } iso ? iso.Groups["title"].Value : stem;
    }

    internal static string Simplify(string text) => string.Concat(text.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    // Nome-<id>-<versão>-<unix>
    [GeneratedRegex(@"^(?<title>.+?)-(?<id>\d{1,6})-.*?(?<time>1\d{9})$")]
    private static partial Regex ClassicPattern();

    // Nome <id> <versão> <data ISO> <código>
    [GeneratedRegex(@"^(?<title>.+) (?<id>\d{1,6}) \S+ (?<time>\d{4}-\d{2}-\d{2}T\d{2}-\d{2}Z) \w+$")]
    private static partial Regex IsoPattern();
}

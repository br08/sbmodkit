using System.IO.Compression;
using System.Text;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SharpCompress.Archives;
using SharpCompress.Archives.Rar;
using SharpCompress.Archives.SevenZip;
using SharpCompress.Common;
using SharpCompress.Readers;

namespace SbModKit.Scanner;

/// <summary>
/// Lê os arquivos compactados em que os mods são baixados: zip, 7z e rar. O formato vem do conteúdo, e não da extensão.
/// Nunca escreve no original.
/// </summary>
public static class ModArchive
{
    private static readonly (byte[] Signature, Format Format)[] Signatures =
    [
        ([0x50, 0x4B], Format.Zip), // PK
        ([0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C], Format.SevenZip), // 7z
        ([0x52, 0x61, 0x72, 0x21, 0x1A, 0x07], Format.Rar), // Rar!
    ];

    private enum Format
    {
        Zip,
        SevenZip,
        Rar,
    }

    /// <summary>O que há no arquivo, sem extrair nada.</summary>
    /// <exception cref="ModArchiveException">O arquivo está incompleto, corrompido, com senha ou num formato desconhecido.</exception>
    public static IReadOnlyList<ArchivedFile> List(string file) => Guard(file, () =>
    {
        var format = FormatOf(file);
        if (format == Format.Zip)
        {
            using var zip = OpenZip(file);
            try
            {
                return (IReadOnlyList<ArchivedFile>)[.. Files(zip).Select(f => f.File with { IsArchive = IsNested(f.File, f.Entry.Open) })];
            }
            catch (InvalidDataException)
            {
                // Uma compressão que o .NET não conhece; a biblioteca pode conhecer.
            }
        }
        using var archive = Open(file, format);
        // Num arquivo sólido, ler o começo de um dos arquivos obrigaria a descompactar todos os que vêm antes.
        var isSolid = archive.IsSolid;
        return [.. Files(archive).Select(f => f.File with { IsArchive = IsNested(f.File, isSolid ? null : f.Entry.OpenEntryStream) })];
    });

    /// <summary>Extrai para uma pasta os arquivos pedidos, com as subpastas deles.</summary>
    /// <exception cref="ModArchiveException">O mesmo que em <see cref="List"/>, ou um caminho que sairia da pasta.</exception>
    public static void Extract(string file, string directory, Func<ArchivedFile, bool> wanted, CancellationToken cancellation = default)
    {
        var root = Path.GetFullPath(directory) + Path.DirectorySeparatorChar;
        Extract(file, f => wanted(f) ? TargetOf(file, root, f.Path) : null, cancellation);
    }

    /// <summary>Extrai cada arquivo para o lugar que <paramref name="targetOf"/> disser; nulo para deixá-lo de fora.</summary>
    /// <exception cref="ModArchiveException">O mesmo que em <see cref="List"/>, ou um arquivo que não confere com o CRC dele.</exception>
    public static void Extract(string file, Func<ArchivedFile, string?> targetOf, CancellationToken cancellation = default) => Guard(file, () =>
    {
        var format = FormatOf(file);
        if (format != Format.Zip || !TryExtractZip(file, targetOf, cancellation))
        {
            using var archive = Open(file, format);
            Extract(file, archive, targetOf, cancellation);
        }
        return true;
    });

    /// <summary>
    /// O .NET lista um zip muito mais depressa que a biblioteca, que relê o cabeçalho de cada arquivo. Mas ele não conhece
    /// todas as compressões, como a LZMA.
    /// </summary>
    /// <returns>Falso se há um arquivo numa compressão que o .NET não conhece.</returns>
    private static bool TryExtractZip(string file, Func<ArchivedFile, string?> targetOf, CancellationToken cancellation)
    {
        using var zip = OpenZip(file);
        foreach (var (entry, item) in Files(zip))
        {
            cancellation.ThrowIfCancellationRequested();
            if (targetOf(item) is not { } target) continue;
            Stream input;
            try
            {
                input = entry.Open();
            }
            catch (InvalidDataException)
            {
                return false;
            }
            using (input) Copy(file, input, target, entry.Crc32);
        }
        return true;
    }

    private static void Extract(string file, IArchive archive, Func<ArchivedFile, string?> targetOf, CancellationToken cancellation)
    {
        var wanted = Files(archive).Select(f => (f.Entry, Target: targetOf(f.File))).Where(f => f.Target is not null).ToList();
        if (archive.Type != ArchiveType.SevenZip && !archive.IsSolid)
        {
            foreach (var (entry, target) in wanted)
            {
                cancellation.ThrowIfCancellationRequested();
                using var input = entry.OpenEntryStream();
                Copy(file, input, target!, CrcOf(archive, entry));
            }
            return;
        }
        // Aqui os arquivos estão comprimidos um depois do outro, como se fossem um só: abrir cada um por vez recomeçaria do
        // primeiro. Numa passada só, para-se no último que interessa.
        var left = wanted.GroupBy(f => f.Entry.Key!, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Target!, StringComparer.Ordinal);
        using var reader = archive.ExtractAllEntries();
        while (left.Count > 0 && reader.MoveToNextEntry())
        {
            cancellation.ThrowIfCancellationRequested();
            if (reader.Entry.IsDirectory || reader.Entry.Key is not { } key || !left.Remove(key, out var target)) continue;
            using var input = reader.OpenEntryStream();
            Copy(file, input, target, CrcOf(archive, reader.Entry));
        }
        if (left.Count > 0) throw Damaged(file);
    }

    /// <summary>
    /// Nem o .NET nem a biblioteca conferem o CRC de um zip ou de um 7z: um download danificado sairia com o conteúdo errado,
    /// sem nenhum aviso. Aqui, um arquivo que não confere não fica no disco.
    /// </summary>
    /// <param name="crc">Nulo se não há o que conferir aqui.</param>
    private static void Copy(string file, Stream input, string target, uint? crc)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var isWhole = false;
        try
        {
            var actual = new Crc32();
            using (var output = File.Create(target))
            {
                var buffer = new byte[128 * 1024];
                while (input.Read(buffer) is > 0 and var count)
                {
                    actual.Append(buffer.AsSpan(0, count));
                    output.Write(buffer, 0, count);
                }
            }
            if (crc is not null && crc != actual.Value) throw Damaged(file);
            isWhole = true;
        }
        finally
        {
            if (!isWhole) File.Delete(target);
        }
    }

    /// <summary>Num rar, quem confere é a biblioteca: nem todos guardam um CRC. Num 7z ele é opcional, e zero quer dizer que falta.</summary>
    private static uint? CrcOf(IArchive archive, IEntry entry) => archive.Type == ArchiveType.Rar || entry.Crc == 0 ? null : (uint)entry.Crc;

    private static Format FormatOf(string file)
    {
        Span<byte> start = stackalloc byte[8];
        using (var stream = File.OpenRead(file)) start = start[..stream.ReadAtLeast(start, start.Length, throwOnEndOfStream: false)];
        if (start.Length == 0) throw new ModArchiveException(file, Message.Of("the file is empty. Download it again."));
        return FormatOf(start) ?? throw new ModArchiveException(file, Message.Of("despite its name, it isn't a zip, 7z or rar. Download it again."));
    }

    private static Format? FormatOf(ReadOnlySpan<byte> start)
    {
        foreach (var (signature, format) in Signatures)
        {
            if (start.StartsWith(signature)) return format;
        }
        return null;
    }

    private static ZipArchive OpenZip(string file) => Open(file, stream =>
    {
        var zip = new ZipArchive(stream);
        return zip.Entries.Any(e => e.IsEncrypted) ? throw Protected(file) : zip;
    });

    private static IArchive Open(string file, Format format) => Open(file, stream =>
    {
        // Os nomes de um zip são lidos como o .NET os lê: a extração tem de achar os mesmos que a lista mostrou.
        var options = new ReaderOptions { ArchiveEncoding = new ArchiveEncoding { Default = Encoding.UTF8 } };
        var archive = format switch
        {
            Format.SevenZip => SevenZipArchive.OpenArchive(stream, options),
            Format.Rar => RarArchive.OpenArchive(stream, options),
            _ => ArchiveFactory.OpenArchive(stream, options),
        };
        if (archive.Entries.Any(e => e.IsEncrypted)) throw Protected(file);
        if (!archive.IsComplete) throw new ModArchiveException(file, Message.Of("it's one part of a split file, and the parts can't be joined here. Extract it with 7-Zip or WinRAR."));
        return archive;
    });

    /// <summary>
    /// Se não der certo, solta o arquivo na hora: no Windows, quem vê que o download está estragado não conseguiria apagá-lo
    /// enquanto o programa o segurasse.
    /// </summary>
    private static T Open<T>(string file, Func<ArchiveStream, T> open)
    {
        var stream = new ArchiveStream(file);
        try
        {
            return open(stream);
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    private static IEnumerable<(ZipArchiveEntry Entry, ArchivedFile File)> Files(ZipArchive zip)
    {
        foreach (var entry in zip.Entries)
        {
            var path = Normalize(entry.FullName);
            if (path.Length > 0 && !path.EndsWith('/')) yield return (entry, new ArchivedFile(path, entry.Length, entry.LastWriteTime));
        }
    }

    private static IEnumerable<(IArchiveEntry Entry, ArchivedFile File)> Files(IArchive archive) => archive.Entries
        .Where(e => !e.IsDirectory && !string.IsNullOrEmpty(e.Key))
        .Select(e => (e, new ArchivedFile(Normalize(e.Key!), e.Size, e.LastModifiedTime is { } date ? new DateTimeOffset(date) : null)));

    /// <summary>Há zips feitos no Windows com <c>\</c> no caminho, e outros em que ele começa com <c>./</c>.</summary>
    private static string Normalize(string key)
    {
        var path = key.Replace('\\', '/');
        while (path.StartsWith("./", StringComparison.Ordinal)) path = path[2..];
        return path;
    }

    /// <summary>
    /// Outro arquivo compactado, que ninguém vai abrir. Um sem extensão, ou com um número no lugar dela, como em
    /// "Outfit v2.0.2", só se reconhece pelo começo.
    /// </summary>
    /// <param name="open">Abre o arquivo; nulo se isso custaria caro.</param>
    private static bool IsNested(ArchivedFile file, Func<Stream>? open)
    {
        if (GameLayout.IsArchive(file.Name)) return true;
        if (open is null || file.Size == 0 || !Path.GetExtension(file.Name).Skip(1).All(char.IsAsciiDigit)) return false;
        using var stream = open();
        Span<byte> start = stackalloc byte[8];
        return FormatOf(start[..stream.ReadAtLeast(start, start.Length, throwOnEndOfStream: false)]) is not null;
    }

    /// <summary>Um arquivo compactado pode trazer caminhos com <c>..</c> ou com outra unidade, que sairiam da pasta.</summary>
    private static string TargetOf(string file, string root, string path)
    {
        var target = Path.GetFullPath(Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar)));
        return target.StartsWith(root, StringComparison.Ordinal) ? target : throw new ModArchiveException(file, Message.Of($"it has a suspicious path, which would leave the folder: {path}"));
    }

    private static ModArchiveException Protected(string file, Exception? cause = null) => new(file, Message.Of("it's password-protected."), cause);

    private static ModArchiveException Damaged(string file, Exception? cause = null) => new(file, Message.Of("it's incomplete or corrupted. Download it again."), cause);

    private static T Guard<T>(string file, Func<T> action)
    {
        try
        {
            return action();
        }
        catch (CryptographicException e)
        {
            // Num 7z, até a lista de arquivos pode estar cifrada.
            throw Protected(file, e);
        }
        catch (Exception e) when (e is NotSupportedException or NotImplementedException)
        {
            throw new ModArchiveException(file, Message.Of("it uses an unknown compression method. Extract it with 7-Zip or WinRAR."), e);
        }
        // Não há um erro só para arquivo estragado: depende do ponto em que a leitura parou.
        catch (Exception e) when (e is EndOfStreamException || e is not (ModArchiveException or OperationCanceledException or IOException or UnauthorizedAccessException or OutOfMemoryException))
        {
            throw Damaged(file, e);
        }
    }
}

/// <summary>Um arquivo baixado que não dá para ler.</summary>
/// <param name="reason">O motivo, para completar "Não consegui ler X: …".</param>
public sealed class ModArchiveException(string file, Message reason, Exception? cause = null) : Exception(Tr($"Couldn't read \"{Path.GetFileName(file)}\": {reason}"), cause)
{
    public Message Reason { get; } = reason;
}

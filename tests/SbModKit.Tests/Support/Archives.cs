using System.IO.Compression;
using System.Text;
using SbModKit.Scanner;
using SharpCompress.Common;
using SharpCompress.Writers;
using SharpCompress.Writers.SevenZip;
using SharpCompress.Writers.Zip;

namespace SbModKit.Tests.Support;

/// <summary>Arquivos compactados feitos na hora, nos formatos em que os mods são baixados.</summary>
internal static class Archives
{
    public static readonly (string Name, byte[] Content)[] Sample =
    [
        ("Pasta/Mod_P.utoc", Noise(700, 1)),
        // Não se comprime, então fica igual dentro do arquivo: trocar um byte dele estraga só o conteúdo.
        ("Pasta/Mod_P.ucas", Noise(200_000, 2)),
        ("Pasta/Mod_P.pak", Noise(300, 3)),
        ("Leia-me, é importante.txt", "Olá"u8.ToArray()),
    ];

    /// <summary>Escreve os arquivos no formato pedido: <c>zip</c>, <c>zip-lzma</c>, <c>7z</c>, <c>7z-lzma2</c> ou <c>rar</c>.</summary>
    public static string Write(string path, string format, params (string Name, byte[] Content)[] files)
    {
        using var stream = File.Create(path);
        switch (format)
        {
            case "zip":
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
                {
                    foreach (var (name, content) in files)
                    {
                        using var entry = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
                        entry.Write(content);
                    }
                }
                break;
            case "zip-lzma":
                WriteAll(new ZipWriter(stream, new ZipWriterOptions(CompressionType.LZMA)), files);
                break;
            case "7z":
                WriteAll(new SevenZipWriter(stream, new SevenZipWriterOptions(CompressionType.LZMA)), files);
                break;
            case "7z-lzma2":
                WriteAll(new SevenZipWriter(stream, new SevenZipWriterOptions(CompressionType.LZMA2)), files);
                break;
            case "rar":
                stream.Write(Rar(files));
                break;
            default:
                throw new ArgumentException(format);
        }
        return path;
    }

    public static byte[] Noise(int size, int seed)
    {
        var bytes = new byte[size];
        new Random(seed).NextBytes(bytes);
        return bytes;
    }

    private static void WriteAll(IWriter writer, (string Name, byte[] Content)[] files)
    {
        using (writer)
        {
            foreach (var (name, content) in files) writer.Write(name, new MemoryStream(content), new DateTime(2026, 1, 2, 3, 4, 6));
        }
    }

    /// <summary>
    /// Um RAR5 sem compressão, montado pela especificação (rarlab.com/technote.htm): nenhuma biblioteca livre grava rar. Cada
    /// bloco é o CRC do cabeçalho, o tamanho dele e os campos, com os inteiros em 7 bits por byte.
    /// </summary>
    /// <param name="isPart">O último arquivo continua numa parte seguinte, que falta.</param>
    public static byte[] Rar((string Name, byte[] Content)[] files, bool isPart = false)
    {
        var output = new MemoryStream();
        output.Write([0x52, 0x61, 0x72, 0x21, 0x1A, 0x07, 0x01, 0x00]);
        // Principal: tipo 1, sem dados; 1 = é uma parte de um arquivo dividido.
        Block([.. Number(1), .. Number(0), .. Number(isPart ? 1u : 0u)], []);
        for (var i = 0; i < files.Length; i++)
        {
            var (name, content) = files[i];
            var continues = isPart && i == files.Length - 1;
            var bytes = Encoding.UTF8.GetBytes(name);
            Block(
                [
                    // Arquivo: tipo 2, com dados (0x02), que continuam na parte seguinte (0x10).
                    .. Number(2), .. Number(continues ? 0x12u : 0x02u), .. Number((uint)content.Length),
                    // Tem data (0x02) e CRC (0x04).
                    .. Number(0x06), .. Number((uint)content.Length + (continues ? 1000u : 0u)), .. Number(0),
                    .. BitConverter.GetBytes(1767326646u), .. BitConverter.GetBytes(Crc(content)),
                    // Compressão 0 (só guardado), feito no Windows (0).
                    .. Number(0), .. Number(0), .. Number((uint)bytes.Length), .. bytes,
                ],
                content);
        }
        Block([.. Number(5), .. Number(0), .. Number(isPart ? 1u : 0u)], []);
        return output.ToArray();

        void Block(byte[] fields, byte[] data)
        {
            byte[] header = [.. Number((uint)fields.Length), .. fields];
            output.Write(BitConverter.GetBytes(Crc(header)));
            output.Write(header);
            output.Write(data);
        }

        static IEnumerable<byte> Number(uint value)
        {
            for (; value >= 0x80; value >>= 7) yield return (byte)(value | 0x80);
            yield return (byte)value;
        }

        static uint Crc(byte[] data)
        {
            var crc = new Crc32();
            crc.Append(data);
            return crc.Value;
        }
    }
}

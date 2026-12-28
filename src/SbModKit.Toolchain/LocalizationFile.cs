using System.Text;

namespace SbModKit.Toolchain;

/// <summary>
/// Leitor de <c>.locres</c>, o arquivo de textos traduzidos da Unreal. O formato é aberto e não tem
/// relação com o dos assets, então não passa pela UAssetAPI, que não o lê.
/// </summary>
public static class LocalizationFile
{
    private static readonly byte[] Magic = [0x0E, 0x14, 0x74, 0x75, 0x67, 0x4A, 0x03, 0xFC, 0x4A, 0x15, 0x90, 0x9D, 0xC3, 0x37, 0x7F, 0x1B];

    /// <summary>Textos pela chave, sem o namespace. Se a chave se repetir em outro namespace, vale a primeira.</summary>
    /// <exception cref="InvalidDataException">O arquivo não é um <c>.locres</c> das versões 1 a 4.</exception>
    public static IReadOnlyDictionary<string, string> Read(Stream stream)
    {
        using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        try
        {
            if (!reader.ReadBytes(Magic.Length).AsSpan().SequenceEqual(Magic)) throw new InvalidDataException(Tr("This isn't a .locres file."));
            var version = reader.ReadByte();
            // A versão 4 é deste jogo: igual à 3, com um inteiro a mais por texto.
            if (version is < 1 or > 4) throw new InvalidDataException(Tr($"Unknown .locres version: {version}."));
            var stringsOffset = reader.ReadInt64();
            var start = stream.Position;
            stream.Position = stringsOffset;
            var strings = new string[reader.ReadInt32()];
            for (var i = 0; i < strings.Length; i++)
            {
                strings[i] = ReadString(reader);
                if (version >= 2) reader.ReadInt32(); // quantas chaves usam o texto
            }

            stream.Position = start;
            if (version >= 2) reader.ReadInt32(); // total de chaves
            var texts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var namespaces = reader.ReadInt32(); namespaces > 0; namespaces--)
            {
                if (version >= 2) reader.ReadUInt32(); // hash
                ReadString(reader);
                for (var keys = reader.ReadInt32(); keys > 0; keys--)
                {
                    if (version >= 2) reader.ReadUInt32(); // hash
                    var key = ReadString(reader);
                    reader.ReadUInt32(); // hash do texto de origem
                    texts.TryAdd(key, strings[reader.ReadInt32()]);
                    if (version >= 4) reader.ReadInt32();
                }
            }
            return texts;
        }
        catch (Exception e) when (e is EndOfStreamException or ArgumentException or IndexOutOfRangeException or OverflowException)
        {
            throw new InvalidDataException(Tr("The .locres file is cut short, or in a different format than expected."), e);
        }
    }

    /// <summary>Troca um texto por outro do mesmo tamanho, sem mexer em mais nada do arquivo.</summary>
    /// <param name="content">O arquivo <c>.locres</c> inteiro.</param>
    /// <param name="text">O texto como aparece no jogo, só com letras sem acento.</param>
    /// <exception cref="InvalidDataException">O arquivo não tem esse texto, ou o tem mais de uma vez.</exception>
    public static byte[] ReplaceText(byte[] content, string text, string replacement)
    {
        if (text.Length != replacement.Length || !Ascii.IsValid(text) || !Ascii.IsValid(replacement)) throw new ArgumentException(Tr($"\"{replacement}\" needs to have the same length as \"{text}\", without accents."), nameof(replacement));
        // O comprimento na frente e o zero no fim: só casa com o texto inteiro, e não com um pedaço de outro.
        byte[] Stored(string value) => [.. BitConverter.GetBytes(value.Length + 1), .. Encoding.ASCII.GetBytes(value), 0];
        var old = Stored(text);
        var at = content.AsSpan().IndexOf(old);
        if (at < 0 || content.AsSpan(at + old.Length).IndexOf(old) >= 0) throw new InvalidDataException(Tr($"The game's text file doesn't have \"{text}\" exactly once."));
        var changed = content.ToArray();
        Stored(replacement).CopyTo(changed, at);
        return changed;
    }

    /// <summary>Texto da Unreal: comprimento com o zero final; negativo quer dizer UTF-16.</summary>
    private static string ReadString(BinaryReader reader)
    {
        var length = reader.ReadInt32();
        if (length == 0) return "";
        var bytes = reader.ReadBytes(checked(length < 0 ? -length * 2 : length));
        var text = length < 0 ? Encoding.Unicode.GetString(bytes) : Encoding.Latin1.GetString(bytes);
        return text.TrimEnd('\0');
    }
}

using System.Text;
using SbModKit.Toolchain;

namespace SbModKit.Tests.Toolchain;

public class LocalizationFileTests
{
    private static readonly byte[] Magic = Convert.FromHexString("0E147475674A03FC4A15909DC3377F1B");

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(4)]
    public void Le_todas_as_versoes(byte version)
    {
        var texts = LocalizationFile.Read(Build(version, ("Item_BS_102_Name", "Traje de Pele"), ("UI_Close", "Fechar"), ("Char_Name", "É você, EVE?")));

        Assert.Equal(3, texts.Count);
        Assert.Equal("Traje de Pele", texts["item_bs_102_name"]);
        Assert.Equal("É você, EVE?", texts["Char_Name"]);
    }

    [Fact]
    public void Arquivo_de_outro_tipo_ou_truncado_e_recusado()
    {
        Assert.Throws<InvalidDataException>(() => LocalizationFile.Read(new MemoryStream("texto qualquer, sem nada a ver"u8.ToArray())));
        Assert.Throws<InvalidDataException>(() => LocalizationFile.Read(Build(9, ("a", "b"))));
        var whole = Build(4, ("Item_BS_102_Name", "Traje de Pele")).ToArray();
        for (var length = 0; length < whole.Length; length++)
        {
            Assert.Throws<InvalidDataException>(() => LocalizationFile.Read(new MemoryStream(whole, 0, length)));
        }
    }

    [Fact]
    public void Troca_um_texto_inteiro_por_outro_do_mesmo_tamanho()
    {
        var content = Build(4, ("Load", "Carregar Jogo"), ("Long", "Carregar Jogo novo"), ("Close", "Fechar")).ToArray();

        var changed = LocalizationFile.ReplaceText(content, "Carregar Jogo", "PRIMEIRO PAK!");

        var texts = LocalizationFile.Read(new MemoryStream(changed));
        Assert.Equal(("PRIMEIRO PAK!", "Carregar Jogo novo", "Fechar"), (texts["Load"], texts["Long"], texts["Close"]));
        Assert.Equal(content.Length, changed.Length);
        Assert.Throws<ArgumentException>(() => LocalizationFile.ReplaceText(content, "Fechar", "Sair"));
        Assert.Throws<InvalidDataException>(() => LocalizationFile.ReplaceText(content, "Fechad", "Sair !"));
    }

    internal static MemoryStream Build(byte version, params (string Key, string Text)[] texts)
    {
        var body = new MemoryStream();
        using (var writer = new BinaryWriter(body, Encoding.UTF8, leaveOpen: true))
        {
            if (version >= 2) writer.Write(texts.Length);
            writer.Write(1);
            if (version >= 2) writer.Write(0u);
            WriteString(writer, "ItemStringTable");
            writer.Write(texts.Length);
            for (var i = 0; i < texts.Length; i++)
            {
                if (version >= 2) writer.Write(0u);
                WriteString(writer, texts[i].Key);
                writer.Write(0u);
                writer.Write(i);
                if (version >= 4) writer.Write(0);
            }
        }
        var file = new MemoryStream();
        using (var writer = new BinaryWriter(file, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(Magic);
            writer.Write(version);
            writer.Write(Magic.Length + 1 + 8 + body.Length);
            writer.Write(body.ToArray());
            writer.Write(texts.Length);
            foreach (var (_, text) in texts)
            {
                WriteString(writer, text);
                if (version >= 2) writer.Write(1);
            }
        }
        file.Position = 0;
        return file;
    }

    private static void WriteString(BinaryWriter writer, string text)
    {
        var ascii = text.All(char.IsAscii);
        writer.Write(ascii ? text.Length + 1 : -(text.Length + 1));
        writer.Write(ascii ? Encoding.Latin1.GetBytes(text + '\0') : Encoding.Unicode.GetBytes(text + '\0'));
    }
}

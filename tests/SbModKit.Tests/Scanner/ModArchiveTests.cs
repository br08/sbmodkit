using SbModKit.Core.Domain;
using SbModKit.Scanner;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;

namespace SbModKit.Tests.Scanner;

public sealed class ModArchiveTests : IDisposable
{
    private readonly TempDirectory _root = new(Path.GetTempPath(), "sbmodkit-compactados");

    public static TheoryData<string> Formats => ["zip", "zip-lzma", "7z", "7z-lzma2", "rar"];

    public void Dispose() => _root.Dispose();

    [Theory]
    [MemberData(nameof(Formats))]
    public void Lista_e_extrai_os_tres_formatos(string format)
    {
        var file = Archives.Write(_root.Combine("Mod." + format[..Math.Min(3, format.Length)].TrimEnd('-')), format, Archives.Sample);

        var listed = ModArchive.List(file);
        Extract(file, f => !f.Path.EndsWith(".pak", StringComparison.Ordinal));

        Assert.Equal(Archives.Sample.Select(f => (f.Name, (long)f.Content.Length)).Order(), listed.Select(f => (f.Path, f.Size)).Order());
        Assert.All(listed, f => Assert.False(f.IsArchive));
        foreach (var (name, content) in Archives.Sample.Where(f => !f.Name.EndsWith(".pak", StringComparison.Ordinal))) Assert.Equal(content, File.ReadAllBytes(_root.Combine("saida", name)));
        Assert.False(File.Exists(_root.Combine("saida", "Pasta/Mod_P.pak")));
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void Conteudo_danificado_e_recusado_em_vez_de_sair_errado(string format)
    {
        var bytes = File.ReadAllBytes(Archives.Write(_root.Combine("bom"), format, Archives.Sample));
        // No meio do arquivo está o .ucas, que ocupa quase tudo.
        bytes[bytes.Length / 2] ^= 1;
        var file = _root.Combine("Danificado.zip");
        File.WriteAllBytes(file, bytes);

        // A lista ainda abre: só o conteúdo está estragado.
        Assert.Equal(4, ModArchive.List(file).Count);
        var error = Assert.Throws<ModArchiveException>(() => Extract(file, f => f.Path.EndsWith(".ucas", StringComparison.Ordinal)));

        Assert.Equal("Não consegui ler \"Danificado.zip\": está incompleto ou corrompido. Baixe-o de novo.", error.Message);
        Assert.False(File.Exists(_root.Combine("saida", "Pasta/Mod_P.ucas")));
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void Download_cortado_e_recusado_ja_na_lista(string format)
    {
        var bytes = File.ReadAllBytes(Archives.Write(_root.Combine("bom"), format, Archives.Sample));
        var file = _root.Combine("Cortado.zip");
        File.WriteAllBytes(file, bytes[..(bytes.Length * 9 / 10)]);

        Assert.Equal("está incompleto ou corrompido. Baixe-o de novo.", Assert.Throws<ModArchiveException>(() => ModArchive.List(file)).Reason);
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void O_arquivo_fica_livre_assim_que_a_leitura_termina_ou_falha(string format)
    {
        var good = File.ReadAllBytes(Archives.Write(_root.Combine("bom"), format, Archives.Sample));
        var damaged = (byte[])good.Clone();
        damaged[good.Length / 2] ^= 1;
        foreach (var content in new[] { good, damaged, good[..(good.Length * 9 / 10)], good[..100], Archives.Rar(Archives.Sample, isPart: true) })
        {
            var file = _root.Combine("Mod.zip");
            File.WriteAllBytes(file, content);

            Attempt(() => ModArchive.List(file));
            Attempt(() => Extract(file, _ => true));

            // Sozinho com o arquivo, como quem vai apagá-lo: com ele ainda aberto em algum lugar, isto falharia.
            File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None).Dispose();
        }

        static void Attempt(Action read)
        {
            try
            {
                read();
            }
            catch (ModArchiveException)
            {
                // Alguns estão estragados de propósito.
            }
        }
    }

    [Fact]
    public void Cada_motivo_diz_o_que_aconteceu()
    {
        Assert.Equal("o arquivo está vazio. Baixe-o de novo.", ReasonOf([]));
        Assert.Equal("apesar do nome, não é um zip, 7z nem rar. Baixe-o de novo.", ReasonOf("<!DOCTYPE html><html>403 Forbidden</html>"u8.ToArray()));
        Assert.Equal("é uma parte de um arquivo dividido, e não dá para juntar as partes por aqui. Extraia-o com o 7-Zip ou o WinRAR.", ReasonOf(Archives.Rar(Archives.Sample, isPart: true)));
        Assert.Equal("está protegido por senha.", ReasonOf(Encrypt(File.ReadAllBytes(Archives.Write(_root.Combine("aberto"), "zip", Archives.Sample)))));

        string ReasonOf(byte[] content)
        {
            var file = _root.Combine("Mod.zip");
            File.WriteAllBytes(file, content);
            return Assert.Throws<ModArchiveException>(() => ModArchive.List(file)).Reason;
        }
    }

    [Fact]
    public void Caminho_que_sairia_da_pasta_e_recusado()
    {
        var file = Archives.Write(_root.Combine("Mod.zip"), "zip", ("../fora.txt", "x"u8.ToArray()));

        var error = Assert.Throws<ModArchiveException>(() => Extract(file, _ => true));

        Assert.Equal("tem um caminho suspeito, que sairia da pasta: ../fora.txt", error.Reason);
        Assert.False(File.Exists(_root.Combine("fora.txt")));
    }

    [Fact]
    public void Caminhos_com_barra_invertida_ou_ponto_na_frente_saem_normais()
    {
        var file = Archives.Write(_root.Combine("Mod.zip"), "zip", (@"Pasta\Mod_P.utoc", [1]), ("./Outra/Leia.txt", [2]), (@"Vazia\", []));

        Extract(file, _ => true);

        Assert.Equal(["Pasta/Mod_P.utoc", "Outra/Leia.txt"], ModArchive.List(file).Select(f => f.Path));
        Assert.Equal([1], File.ReadAllBytes(_root.Combine("saida", "Pasta", "Mod_P.utoc")));
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void Aponta_um_arquivo_compactado_dentro_de_outro(string format)
    {
        var inner = File.ReadAllBytes(Archives.Write(_root.Combine("dentro"), "zip", Archives.Sample));
        // O nome do segundo é de um mod de verdade: o autor pôs um zip no lugar da pasta, sem a extensão.
        var file = Archives.Write(_root.Combine("Mod.zip"), format, ("Extra.7z", [1, 2, 3]), ("AiO Outfit v2.0.2", inner), ("LICENSE", "MIT"u8.ToArray()), ("foto.png", "PK, mas é só um nome"u8.ToArray()));

        Assert.Equal(["AiO Outfit v2.0.2", "Extra.7z"], ModArchive.List(file).Where(f => f.IsArchive).Select(f => f.Path).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void O_leitor_em_blocos_devolve_os_mesmos_bytes_do_arquivo()
    {
        var content = Archives.Noise(2_500_000, 9);
        var file = _root.Combine("grande.bin");
        File.WriteAllBytes(file, content);
        using var stream = new ArchiveStream(file);
        var random = new Random(4);

        for (var i = 0; i < 200; i++)
        {
            var at = random.Next(content.Length);
            var count = random.Next(1, 300_000);
            var buffer = new byte[count];
            stream.Seek(at, SeekOrigin.Begin);
            var read = stream.ReadAtLeast(buffer, count, throwOnEndOfStream: false);
            Assert.Equal(Math.Min(count, content.Length - at), read);
            Assert.True(content.AsSpan(at, read).SequenceEqual(buffer.AsSpan(0, read)));
        }
        Assert.Equal(0, stream.Seek(0, SeekOrigin.End) - content.Length);
        Assert.Equal(-1, stream.ReadByte());
    }

    private void Extract(string file, Func<ArchivedFile, bool> wanted) => ModArchive.Extract(file, _root.Combine("saida"), wanted, TestContext.Current.CancellationToken);

    /// <summary>Liga o bit que diz que cada arquivo está cifrado, nos dois lugares em que o zip o guarda.</summary>
    private static byte[] Encrypt(byte[] zip)
    {
        for (var i = 0; i < zip.Length - 10; i++)
        {
            if (zip.AsSpan(i).StartsWith("PK\x03\x04"u8)) zip[i + 6] |= 1;
            else if (zip.AsSpan(i).StartsWith("PK\x01\x02"u8)) zip[i + 8] |= 1;
        }
        return zip;
    }
}

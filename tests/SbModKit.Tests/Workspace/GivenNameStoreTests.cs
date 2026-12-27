using SbModKit.Toolchain;
using SbModKit.Workspace;

namespace SbModKit.Tests.Workspace;

/// <summary>O arquivo em que ficam os nomes que o usuário deu a mods e pacotes.</summary>
public sealed class GivenNameStoreTests : IDisposable
{
    private readonly TempDirectory _root = new(Path.GetTempPath(), "sbmodkit-nomes");

    private string File => _root.Combine("SbModKit", "nomes.json");

    private GivenNameStore Store => new(File);

    public void Dispose() => _root.Dispose();

    [Fact]
    public void Um_nome_guardado_volta_na_proxima_vez_e_pode_ser_tirado()
    {
        Assert.Null(Store.Load().Of("00_AllInOne_P"));
        Assert.Null(Store.Save("00_AllInOne_P", null).Of("00_AllInOne_P"));
        Assert.False(System.IO.File.Exists(File));

        Assert.Equal("Tudo em um — versão \"é\"", Store.Save("00_AllInOne_P", "Tudo em um — versão \"é\"").Of("00_AllInOne_P"));
        Store.Save("KH_P", "Cabelo");
        // Outra leitura, como a da linha de comando.
        Assert.Equal(("Tudo em um — versão \"é\"", "Cabelo"), (Store.Load().Of("00_allinone_p"), Store.Load().Of("KH_P")));

        // O mesmo mod, com outras maiúsculas, não vira dois.
        Store.Save("kh_p", "Rabo de cavalo");
        Assert.Equal("Rabo de cavalo", Store.Load().Of("KH_P"));
        Assert.Null(Store.Save("KH_P", null).Of("kh_p"));
        Assert.Equal((null, "Tudo em um — versão \"é\""), (Store.Load().Of("KH_P"), Store.Load().Of("00_AllInOne_P")));
        // Nada sobra ao lado do arquivo.
        Assert.Equal([File], Directory.EnumerateFiles(Path.GetDirectoryName(File)!));
    }

    [Fact]
    public void Da_para_ver_como_os_nomes_ficariam_sem_guardar()
    {
        Assert.Equal("Tudo", Store.With("A_P", "Tudo").Of("a_p"));
        Assert.False(System.IO.File.Exists(File));

        Store.Save("A_P", "Tudo");
        Store.Save("B_P", "Outro");
        var names = Store.With("a_p", null);
        Assert.Equal((null, "Outro"), (names.Of("A_P"), names.Of("B_P")));
        Assert.Equal("Tudo", Store.Load().Of("A_P"));
        Assert.Throws<WorkspaceException>(() => Store.With("A_P", new string('a', GivenNameStore.MaxLength + 1)));
    }

    [Theory]
    [InlineData("  Meu\tpacote \r\n novo ", "Meu pacote novo")]
    [InlineData(" \n ", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void O_nome_fica_numa_linha_so(string? typed, string? expected) => Assert.Equal(expected, GivenNameStore.Clean(typed));

    [Fact]
    public void Um_nome_longo_demais_e_recusado()
    {
        Assert.Equal(new string('a', GivenNameStore.MaxLength), Store.Save("A_P", new string('a', GivenNameStore.MaxLength)).Of("A_P"));
        Assert.Contains("o máximo é 120", Assert.Throws<WorkspaceException>(() => Store.Save("B_P", new string('a', GivenNameStore.MaxLength + 1))).Message);
        Assert.Null(Store.Load().Of("B_P"));
    }

    [Theory]
    [InlineData("{ \"A_P\": \"Traje\"")]
    [InlineData("[1, 2]")]
    [InlineData("{ \"A_P\": 3 }")]
    public void Um_arquivo_estragado_nao_e_trocado_por_um_novo(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(File)!);
        System.IO.File.WriteAllText(File, content);

        Assert.StartsWith(File, Assert.Throws<WorkspaceException>(() => Store.Load()).Message);
        Assert.Throws<WorkspaceException>(() => Store.Save("B_P", "Outro"));
        Assert.Equal(content, System.IO.File.ReadAllText(File));
    }

    [Fact]
    public void Um_nome_em_branco_escrito_a_mao_nao_conta()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(File)!);
        System.IO.File.WriteAllText(File, """{ "A_P": " ", "B_P": null, "C_P": "Um", "c_p": "Dois" }""");

        var names = Store.Load();
        Assert.Equal((null, null, "Dois"), (names.Of("A_P"), names.Of("B_P"), names.Of("C_P")));
    }
}

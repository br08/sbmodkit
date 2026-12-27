using System.IO.Compression;
using SbModKit.Core.Domain;
using SbModKit.Scanner;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;

namespace SbModKit.Tests.Scanner;

public class ArchiveCatalogTests
{
    [Theory]
    [InlineData("ActivelyKnockEnemyOffBalance-2799-1-0-1771499030.zip", 2799, "2026-02-19")]
    [InlineData("Eve All-in-One Mod-1234-1-2-1755820800.7z", 1234, "2025-08-22")]
    [InlineData("Smooth Combat 1622 1.0.3 2025-09-26T14-05Z abc123.zip", 1622, "2025-09-26")]
    public void Data_e_id_saem_do_nome_que_o_nexus_da(string file, int id, string date)
    {
        var archive = ArchiveCatalog.Describe(file);
        Assert.Equal(id, archive.NexusId);
        Assert.Equal(date, archive.PublishedAt?.ToString("yyyy-MM-dd", null));
    }

    [Fact]
    public void Nome_fora_do_padrao_usa_a_data_do_conteudo()
    {
        var date = new DateTimeOffset(2025, 7, 1, 0, 0, 0, TimeSpan.Zero);
        Assert.Equal(date, ArchiveCatalog.Describe("meu mod.zip", date).PublishedAt);
        Assert.Null(ArchiveCatalog.Describe("meu mod.zip").PublishedAt);
    }

    [Fact]
    public void Mod_instalado_e_ligado_ao_zip_pelo_conteudo()
    {
        using var directory = new TempDirectory(Path.GetTempPath(), "sbmodkit-downloads");
        var installed = directory.Combine("Outro nome_P.ucas");
        File.WriteAllBytes(installed, new byte[1234]);
        using (var zip = ZipFile.Open(directory.Combine("Mod Bonito-77-1-0-1755820800.zip"), ZipArchiveMode.Create))
        {
            zip.CreateEntryFromFile(installed, "pasta/Outro nome_P.ucas");
        }

        var catalog = ArchiveCatalog.Load(directory.Path);

        Assert.Equal(77, catalog.Match([new FileInfo(installed)], "Outro nome_P", "pasta")?.NexusId);
        Assert.Equal(77, catalog.Match([], "Mod Bonito", "~mods")?.NexusId);
        Assert.Null(catalog.Match([], "Desconhecido", "~mods"));
    }

    [Theory]
    [InlineData("7z")]
    [InlineData("rar")]
    public void Mod_instalado_e_ligado_tambem_a_um_7z_ou_rar_pelo_conteudo(string format)
    {
        using var directory = new TempDirectory(Path.GetTempPath(), "sbmodkit-downloads");
        var installed = directory.Combine("Outro nome_P.ucas");
        File.WriteAllBytes(installed, Archives.Noise(1234, 1));
        Archives.Write(directory.Combine($"Mod Bonito-77-1-0-1755820800.{format}"), format, ("pasta/Outro nome_P.ucas", Archives.Noise(1234, 1)));

        Assert.Equal(77, ArchiveCatalog.Load(directory.Path).Match([new FileInfo(installed)], "Outro nome_P", "pasta")?.NexusId);
    }

    [Fact]
    public async Task Mod_instalado_ganha_o_nome_da_pagina_do_seu_download()
    {
        using var directory = new TempDirectory(Path.GetTempPath(), "sbmodkit-downloads");
        var installed = directory.Combine("KH_v2_P.ucas");
        File.WriteAllBytes(installed, new byte[1234]);
        Archives.Write(directory.Combine("KH-77-1-0-1755820800.zip"), "zip", ("KH_v2_P.ucas", new byte[1234]));
        Archives.Write(directory.Combine("Renomeado.zip"), "zip", ("Outro_P.ucas", new byte[99]));
        var pages = new FakePages { ["KH-77-1-0-1755820800.zip"] = new NexusPage(77, "Cabelo Bonito"), ["Renomeado.zip"] = new NexusPage(1123, "Traje") };

        var catalog = await ArchiveCatalog.LoadAsync(directory.Path, null, pages, TestContext.Current.CancellationToken);

        Assert.Equal(["KH-77-1-0-1755820800.zip", "Renomeado.zip"], pages.Updated.Order());
        Assert.Equal((77, "Cabelo Bonito"), PageOf(catalog.Match([new FileInfo(installed)], "KH_v2_P", "KH")));
        // O número da página vem do Nexus quando o nome do arquivo não o diz.
        Assert.Equal((1123, "Traje"), PageOf(catalog.Match([], "Renomeado", "~mods")));

        static (int?, string?) PageOf(SourceArchive? archive) => (archive?.NexusId, archive?.PageName);
    }

    [Fact]
    public void Nome_do_download_sai_sem_o_que_o_nexus_acrescenta()
    {
        Assert.Equal("Smooth Combat - No Slow Motion", ArchiveCatalog.TitleOf("Smooth Combat - No Slow Motion-3115-1-1-1779743574.zip"));
        Assert.Equal("A51 Cyber illusionist", ArchiveCatalog.TitleOf("A51 Cyber illusionist 3576 1 2026-08-15T15-48Z 3yp9a5mGc.7z"));
        Assert.Equal("StellarTool-0.6.10", ArchiveCatalog.TitleOf("StellarTool-0.6.10.zip"));
    }

    [Fact]
    public void Zip_corrompido_nao_interrompe_a_varredura()
    {
        using var directory = new TempDirectory(Path.GetTempPath(), "sbmodkit-downloads");
        File.WriteAllText(directory.Combine("Quebrado-9-1-0-1755820800.zip"), "isto não é um zip");
        Assert.Equal(9, ArchiveCatalog.Load(directory.Path).Match([], "Quebrado", "~mods")?.NexusId);
    }
}

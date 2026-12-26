using SbModKit.Cli.Commands;
using SbModKit.Core.Domain;
using SbModKit.Tests.Interface;
using SbModKit.Workspace;

namespace SbModKit.Tests.Cli;

/// <summary>Que mods de um arquivo baixado o <c>sbmod install</c> instala.</summary>
public class InstallChoiceTests
{
    private static readonly ModPackage Glove = Samples.Mod("Luva_P");

    private static InspectedDownload Inspect(params ModPackage[] mods) => DownloadReport.Compare([Samples.Download("Cabelos-12-1-0.zip", 5, mods)], Samples.Inventory(Glove))[0];

    private static InspectedDownload Hairs => Inspect(Samples.Mod("Azul/Cabelo_P"), Samples.Mod("Rosa/Cabelo_P"), Samples.Mod("Verde_P"), Glove);

    [Fact]
    public void Um_so_mod_nao_precisa_ser_dito() => Assert.Equal(["Verde_P"], Ids(InstallCommand.Choose(Inspect(Samples.Mod("Verde_P")), [], all: false)));

    [Fact]
    public void Com_mais_de_um_o_usuario_diz_quais()
    {
        Assert.Equal("Há 4 mods em \"Cabelos-12-1-0.zip\". Diga quais instalar, com --mod <nome> para cada um, ou use --all:\n  Azul/Cabelo_P (não instalado)\n  Rosa/Cabelo_P (não instalado)\n  Verde_P (não instalado)\n  Luva_P (instalado)", Fail(Hairs, []));
        Assert.Equal(["Verde_P", "Rosa/Cabelo_P"], Ids(InstallCommand.Choose(Hairs, ["verde", "Rosa/Cabelo_P", "Verde_P"], all: false)));
        Assert.StartsWith("\"Cabelo_P\" corresponde a mais de um mod", Fail(Hairs, ["Cabelo_P"]));
        Assert.StartsWith("Não há nenhum mod \"Preto\"", Fail(Hairs, ["Preto"]));
        Assert.Equal("Use --all ou diga quais são os mods, e não os dois.", Fail(Hairs, ["Verde_P"], all: true));
    }

    [Fact]
    public void Todos_sao_os_que_ainda_nao_estao_instalados()
    {
        Assert.Equal(["Azul/Cabelo_P", "Rosa/Cabelo_P", "Verde_P"], Ids(InstallCommand.Choose(Hairs, [], all: true)));
        Assert.Equal("Não há o que instalar de \"Cabelos-12-1-0.zip\":\n  O Luva_P já está instalado.", Fail(Inspect(Glove), [], all: true));
    }

    [Fact]
    public void Sem_nenhum_mod_diz_o_que_o_arquivo_e()
    {
        var program = Inspect() with { Download = Samples.Download("Ferramenta.zip", 5) with { Note = "é um programa (a.exe)." } };
        Assert.Equal("Não há nenhum mod em \"Ferramenta.zip\": é um programa (a.exe).", Fail(program, []));
    }

    private static IEnumerable<string> Ids(IEnumerable<InspectedMod> mods) => mods.Select(m => m.Mod.Id);

    private static string Fail(InspectedDownload download, string[] names, bool all = false) => Assert.Throws<WorkspaceException>(() => { InstallCommand.Choose(download, names, all); }).Message;
}

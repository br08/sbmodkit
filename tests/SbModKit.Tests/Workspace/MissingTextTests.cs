using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Workspace;

namespace SbModKit.Tests.Workspace;

public sealed class MissingTextTests
{
    [Fact]
    public void De_um_mod_so_o_aviso_diz_de_que_arquivo_ele_vem() => Assert.Equal(
        [
            "A versão do Azul_P que o perfil guardou não está nos downloads. Entra a de Cores.zip, que tem o mesmo nome e outro conteúdo.",
            "Há mais de uma versão do Curto_P nos downloads, e nenhuma é a que o perfil guardou: A.zip e B.zip. A troca é feita sem ele; a que você quiser pode ser instalada pela tela Downloads.",
            "Não consegui ler um dos arquivos baixados, e ele pode trazer o que falta: Quebrado.zip.",
        ],
        NotesOf([Found("Cabelo/Azul_P", isOther: true), Found("Igual_P", isOther: false)], [Unsure("Curto_P", "A.zip", "B.zip")], "Quebrado.zip"));

    /// <summary>Um perfil antigo pode ter dezenas de mods faltando, e um quadro para cada um não caberia na janela.</summary>
    [Fact]
    public void De_varios_mods_ha_um_aviso_so_para_cada_caso() => Assert.Equal(
        [
            "De 3 mods, a versão que o perfil guardou não está nos downloads, e entra outra, com o mesmo nome e outro conteúdo: Azul_P, Rosa_P, Verde_P.",
            "Há mais de uma versão de 2 mods nos downloads, em A.zip e B.zip, e nenhuma é a que o perfil guardou: Curto_P, Longo_P. A troca é feita sem eles; as que você quiser podem ser instaladas pela tela Downloads.",
            "Há mais de uma versão do Outro_P nos downloads, e nenhuma é a que o perfil guardou: B.zip e C.zip. A troca é feita sem ele; a que você quiser pode ser instalada pela tela Downloads.",
            "Não consegui ler 2 dos arquivos baixados, e um deles pode trazer o que falta: Quebrado.zip e Vazio.rar.",
        ],
        NotesOf(
            [Found("Verde_P", isOther: true), Found("Azul_P", isOther: true), Found("Rosa_P", isOther: true)],
            [Unsure("Longo_P", "A.zip", "B.zip"), Unsure("Outro_P", "B.zip", "C.zip"), Unsure("Curto_P", "A.zip", "B.zip")],
            "Quebrado.zip", "Vazio.rar"));

    private static IEnumerable<string> NotesOf(DownloadedMod[] found, UnsureMod[] unsure, params string[] unread) =>
        MissingText.NotesOf(new MissingSearch("baixados", found, unsure, [.. unread.Select(InFolder)]), ModNames.None);

    private static DownloadedMod Found(string id, bool isOther) => new(new SwitchedDownload(id, InFolder("Cores.zip"), "hash"), id, new Dictionary<string, string>(), isOther);

    private static UnsureMod Unsure(string id, params string[] archives) => new(id, [.. archives.Select(InFolder)]);

    private static string InFolder(string file) => Path.Combine("baixados", file);
}

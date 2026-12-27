using SbModKit.Edit;

namespace SbModKit.Tests.Edit;

public class PackageNameTests
{
    [Theory]
    [InlineData("Eve-All-in-One-Mod_P", "Eve-All-in-One-Mod_edited_P")]
    [InlineData("SemSufixo", "SemSufixo_edited_P")]
    public void Pacote_editado_leva_o_nome_do_mod(string mod, string expected) => Assert.Equal(expected, PackageName.ForEdit(mod));

    [Theory]
    [InlineData("ZZ_Merged", "ZZ_Merged_P")]
    [InlineData(" ZZ_Merged_P ", "ZZ_Merged_P")]
    [InlineData("zz_merged_p", "zz_merged_P")]
    public void O_final_que_da_prioridade_e_acrescentado(string name, string expected) => Assert.Equal(expected, PackageName.Normalize(name));

    /// <summary>O final é só dos arquivos: o pacote aparece com o nome que o usuário digitou, a não ser que ele tenha digitado o final.</summary>
    [Theory]
    [InlineData("Combate do meu jeito", "Combate do meu jeito")]
    [InlineData(" 00_Combate ", "00_Combate")]
    [InlineData("00_Merged_P", null)]
    [InlineData("zz_merged_p ", null)]
    [InlineData(" ", null)]
    public void O_nome_digitado_sem_o_final_e_o_que_aparece(string name, string? expected) => Assert.Equal(expected, PackageName.TitleOf(name));

    [Theory]
    [InlineData("")]
    [InlineData("pasta/nome")]
    [InlineData("a:b")]
    public void Nome_que_nao_serve_para_arquivo_e_recusado(string name) => Assert.Throws<EditException>(() => PackageName.Normalize(name));
}

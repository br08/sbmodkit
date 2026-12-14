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

    [Theory]
    [InlineData("")]
    [InlineData("pasta/nome")]
    [InlineData("a:b")]
    public void Nome_que_nao_serve_para_arquivo_e_recusado(string name) => Assert.Throws<EditException>(() => PackageName.Normalize(name));
}

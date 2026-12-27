using SbModKit.Core.Domain;

namespace SbModKit.Tests.Core;

public class ModFolderTests
{
    [Theory]
    [InlineData("AllInOne + ESE Shield", "AllInOne + ESE Shield")]
    [InlineData("Sporty Suit: Briefs/Strap?", "Sporty Suit_ Briefs_Strap_")]
    [InlineData("  Pontos no fim... ", "Pontos no fim")]
    [InlineData("a\tb", "a_b")]
    [InlineData("...", "Mod")]
    [InlineData("con", "_con")]
    [InlineData("Com1.5 anos", "_Com1.5 anos")]
    [InlineData("Conjunto", "Conjunto")]
    public void O_nome_da_pasta_e_o_do_mod_sem_o_que_o_Windows_nao_aceita(string name, string folder) => Assert.Equal(folder, ModFolder.NameFor(name));

    [Theory]
    [InlineData("Traje/Traje_P", "Traje", true)]
    [InlineData("TRAJE/Sub/Traje_P", "Traje", true)]
    [InlineData("Traje (2)/Traje_P", "Traje", true)]
    [InlineData("Traje_ azul/Traje_P", "Traje: azul", true)]
    [InlineData("Traje (dois)/Traje_P", "Traje", false)]
    [InlineData("Traje 2/Traje_P", "Traje", false)]
    [InlineData("Outra/Traje/Traje_P", "Traje", false)]
    [InlineData("Traje_P", "Traje_P", false)]
    public void Reconhece_a_pasta_que_ja_tem_o_nome_do_mod(string path, string name, bool isNamed) => Assert.Equal(isNamed, ModFolder.Is(path, name));
}

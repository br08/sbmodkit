using System.Text.Json;
using SbModKit.Core.Json;
using SbModKit.Core.Values;
using static SbModKit.Tests.Support.Trees;

namespace SbModKit.Tests.Core;

public class ValueNodeTests
{
    [Fact]
    public void Arvore_gravada_no_cache_volta_igual()
    {
        ValueNode tree = Row(
            ("Texto", "a\"b\\c"), ("Vazio", ""), ("Numero", 0.1), ("Padrao", null), ("Nomes", Names("A", "")),
            ("Celula", """[{"Alias":"A", "T":1.50}]"""), ("Json", JsonText.TryParse("""{"a":[1,null,TRUE]}""")!.Root.ToValueNode()),
            ("Mapa", new MapNode([new MapEntry(Node(1), Node("x"))])));

        var copy = JsonSerializer.Deserialize<ValueNode>(JsonSerializer.Serialize(tree))!;

        Assert.True(tree.SameValue(copy));
        Assert.True(copy.SameValue(tree));
        Assert.Equal(tree.ToDisplay(1000), copy.ToDisplay(1000));
        Assert.Equal("""[{"Alias":"A", "T":1.50}]""", ((JsonCellNode)((StructNode)copy)["Celula"]!).Raw);
    }

    [Fact]
    public void Texto_longo_e_cortado_para_exibicao()
    {
        var text = Names([.. Enumerable.Range(0, 500).Select(i => $"Efeito{i}")]).ToDisplay(80);
        Assert.Equal(80, text.Length);
        Assert.EndsWith("…", text);
    }

    [Theory]
    [InlineData("", "None")]
    [InlineData(" ", "\" \"")]
    [InlineData("P_Eve", "P_Eve")]
    public void Nome_em_branco_aparece_entre_aspas(string name, string expected) =>
        Assert.Equal(expected, new ScalarNode(ScalarType.Name, name).ToDisplay());

    [Fact]
    public void Linha_exibida_omite_os_campos_zerados() =>
        Assert.Equal("{Dano: 2}", Row(("Dano", 2), ("Outro", 0), ("Nome", ""), ("Lista", Names()), ("Ligado", false)).ToDisplay());
}

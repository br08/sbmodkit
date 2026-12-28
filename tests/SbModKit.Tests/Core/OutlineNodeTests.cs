using SbModKit.Core.Domain;
using SbModKit.Core.Json;

namespace SbModKit.Tests.Core;

public class OutlineNodeTests
{
    [Fact]
    public void Lista_de_objetos_JSON_vira_uma_arvore_como_num_YAML()
    {
        var node = OutlineNode.Of("Efeitos", JsonText.ToCell("""[{"Alias":"Dano","Valor":-10},{"Alias":"Cura"}]"""));

        Assert.Equal(["Efeitos:", "  Alias: Dano", "    Valor: -10", "  Alias: Cura"], Lines(node));
    }

    [Fact]
    public void Texto_so_leva_aspas_se_sem_elas_parecesse_vazio()
    {
        Assert.Equal(["A:", "  Cheio: um texto", "  Vazio: \"\"", "  Espaco: \" x\""], Lines(OutlineNode.Of("A", JsonText.ToCell("""{"Cheio":"um texto","Vazio":"","Espaco":" x"}"""))));
    }

    [Fact]
    public void Chave_com_uma_coisa_so_dentro_vira_uma_linha()
    {
        var name = new OutlineNode { Value = "Traje", Mark = ChangeKind.Added };
        Assert.Equal(["+ dispara: Traje"], Lines(OutlineNode.Nest("dispara", [name])));
        Assert.Equal(["dispara: + Traje, + Traje"], Lines(OutlineNode.Nest("dispara", [name, name])));
        // Um valor já ocupa o lugar do nome: juntar os dois esconderia um deles.
        Assert.Equal(["causa:", "  Dano: 1 → 2"], Lines(OutlineNode.Nest("causa", [new OutlineNode { Key = "Dano", Before = "1", Value = "2" }])));
        Assert.Equal(["causa: Dano", "  Valor: 1", "  Tempo: 2"], Lines(OutlineNode.Nest("causa", [new OutlineNode { Key = "Dano", Children = [new OutlineNode { Key = "Valor", Value = "1" }, new OutlineNode { Key = "Tempo", Value = "2" }] }])));
    }

    [Fact]
    public void Lista_de_nomes_comprida_e_so_contada_no_fim()
    {
        var node = new OutlineNode { Before = "1", Value = "2", Note = "4 linhas", Children = [.. "ABCD".Select(c => new OutlineNode { Value = c.ToString() })] };

        Assert.Equal((0, "1 → 2 (4 linhas): A, B e mais 2"), Assert.Single(OutlineNode.Lines([node], maxNames: 2)));
    }

    private static List<string> Lines(OutlineNode node) => [.. OutlineNode.Lines([node]).Select(l => new string(' ', 2 * l.Depth) + l.Text)];
}

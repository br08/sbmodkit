using SbModKit.Knowledge;
using SbModKit.Tests.Support;

namespace SbModKit.Tests.Knowledge;

public class GameNamesTests
{
    private readonly GameNames _names = new(Conhecimento.Base.Catalog, new Dictionary<string, string>
    {
        ["Item_BS_102_Name"] = "Traje de Pele ",
        ["Item_Vazio_Name"] = "",
        ["ActorStatType_Shield"] = "Escudo",
    });

    [Theory]
    [InlineData("ItemTable", "BS_102", "Traje de Pele")]
    [InlineData("itemtable", "bs_102", "Traje de Pele")]
    [InlineData("ItemTable", "Vazio", null)]
    [InlineData("ItemTable", "Inexistente", null)]
    [InlineData("EffectTable", "BS_102", null)]
    public void Nome_da_linha_segue_a_convencao_da_tabela(string table, string row, string? expected) => Assert.Equal(expected, _names.OfRow(table, row));

    [Fact]
    public void Valor_pode_ser_a_propria_chave() => Assert.Equal("Escudo", _names.OfValue("ActorStatType_Shield"));
}

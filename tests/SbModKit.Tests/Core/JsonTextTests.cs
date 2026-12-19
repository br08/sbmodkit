using SbModKit.Core.Json;

namespace SbModKit.Tests.Core;

public class JsonTextTests
{
    [Theory]
    [InlineData("""[{"Alias":"SkillDamage_Melee"}, {"Alias":"HitImpactBlunt_Strong"}]""")]
    [InlineData("""  [ { "Alias" : "A" , "Time":-1.50e2 },{"Alias":"B"} ]  """)]
    [InlineData("{\"IsGround\":1,\n\t\"x\":[ ], \"y\":{ }}")]
    [InlineData("""{"bEnd":TRUE, "b":False, "n":null, "t":"a\"b\\cé"}""")]
    public void Json_sem_mudanca_volta_byte_a_byte(string text) => Assert.Equal(text, JsonText.TryParse(text)!.Render());

    [Theory]
    [InlineData("""[{"Alias":"A"}],[{"Alias":"B"}]""", "texto sobrando")]
    [InlineData("""[{"Alias":"A","alias":"B"}]""", "duas vezes")]
    [InlineData("""[{"Alias":"A"}""", "termina antes da hora")]
    [InlineData("[DED10] texto comum", "literal desconhecido")]
    public void Json_que_a_unreal_recusaria_e_tratado_como_texto(string text, string reason)
    {
        Assert.Null(JsonText.TryParse(text, out var error));
        Assert.Contains(reason, error);
    }

    /// <summary>As três primeiras são as células que existem em mods de verdade, com outros nomes.</summary>
    [Theory]
    [InlineData("""[{"Alias":"A"}],[{"Alias":"B", "CalculationValue":-10}]""", """[{"Alias":"A"}, {"Alias":"B", "CalculationValue":-10}]""")]
    [InlineData("""[{"Alias":"A"}, {"Alias":"B"}], {"Alias":"C", "CalculationValue":-2}]""", """[{"Alias":"A"}, {"Alias":"B"}, {"Alias":"C", "CalculationValue":-2}]""")]
    [InlineData("[{\"Alias\":\"A\"}, {\"Alias\":\"B\"}]\r\n, {\"Alias\":\"C\"}]", """[{"Alias":"A"}, {"Alias":"B"}, {"Alias":"C"}]""")]
    [InlineData("""[{"Alias":"A"}],[{"Alias":"B"}], {"Alias":"C"}, {"Alias":"D"}],[]""", """[{"Alias":"A"}, {"Alias":"B"}, {"Alias":"C"}, {"Alias":"D"}]""")]
    [InlineData(""" [ {"Alias":"A"},{"Alias" : "B", "b":TRUE} ] , [{"Alias":"A"}] """, """ [ {"Alias":"A"},{"Alias" : "B", "b":TRUE},{"Alias":"A"} ] """)]
    public void Lista_que_fecha_antes_da_hora_vira_uma_so(string text, string joined)
    {
        Assert.Null(JsonText.TryParse(text));
        var json = JsonText.JoinLists(text)!;
        Assert.Equal(joined, json.Render());
        Assert.NotNull(JsonText.TryParse(joined));
        // Consertada, não há mais o que juntar.
        Assert.Null(JsonText.JoinLists(joined));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("P_Eve_X")]
    [InlineData("[NG+] texto comum")]
    [InlineData("""[{"Alias":"A"}, {"Alias":"B"}]""")]
    // Outros defeitos: não dá para saber o que o autor queria.
    [InlineData("""[{"Alias":"A"}""")]
    [InlineData("""[{"Alias":"A"}]]""")]
    [InlineData("""[{"Alias":"A"}],""")]
    [InlineData("""[{"Alias":"A"}],]""")]
    [InlineData("""[{"Alias":"A"}] [{"Alias":"B"}]""")]
    [InlineData("""[{"Alias":"A"}],[{"Alias":"B"]""")]
    [InlineData("""[{"Alias":"A"}], {"Alias":"B"}""")]
    [InlineData("""[{"Alias":"A"}],[{"Alias":"B","alias":"C"}]""")]
    [InlineData("""[{"Alias":"A"}] texto""")]
    [InlineData("""{"a":1},{"b":2}""")]
    // Podiam ser uma lista de listas sem os colchetes de fora.
    [InlineData("[1],[2]")]
    [InlineData("""[{"Alias":"A"}],["B"]""")]
    [InlineData("""[[{"Alias":"A"}]],[{"Alias":"B"}]""")]
    public void So_junta_listas_de_objetos_com_exatamente_esse_defeito(string? text) => Assert.Null(JsonText.JoinLists(text));

    [Fact]
    public void Texto_comum_nem_e_tentado()
    {
        Assert.Null(JsonText.TryParse("P_Eve_X", out var error));
        Assert.Null(error);
    }

    [Fact]
    public void Array_editado_mantem_o_estilo_do_original()
    {
        var json = JsonText.TryParse("""[ {"Alias":"A"},  {"Alias":"B"} ]""")!;
        var added = (JsonArray)JsonText.TryParse("""[{"Alias":"C"}]""")!.Root;
        var array = (JsonArray)json.Root;

        array.SetItems([.. array.Items.Select(i => i.Value), added.Items[0].Value]);
        Assert.Equal("""[ {"Alias":"A"},  {"Alias":"B"},  {"Alias":"C"} ]""", json.Render());

        array.SetItems([array.Items[2].Value]);
        Assert.Equal("""[ {"Alias":"C"} ]""", json.Render());
    }

    [Fact]
    public void Objeto_editado_mantem_o_estilo_do_original()
    {
        var json = JsonText.TryParse("""{ "a":1,"b":2 }""")!;
        var target = (JsonObject)json.Root;

        target.Set("c", JsonScalar.FromNumber("3"));
        Assert.Equal("""{ "a":1,"b":2,"c":3 }""", json.Render());
        target.Set("B", JsonScalar.FromString("x\"y"));
        Assert.Equal("""{ "a":1,"b":"x\"y","c":3 }""", json.Render());

        Assert.True(target.Remove("A"));
        Assert.Equal("""{ "b":"x\"y","c":3 }""", json.Render());
        Assert.True(target.Remove("c"));
        Assert.Equal("""{ "b":"x\"y" }""", json.Render());
        Assert.False(target.Remove("inexistente"));
    }
}

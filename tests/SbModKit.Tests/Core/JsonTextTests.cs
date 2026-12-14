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

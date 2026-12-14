using SbModKit.Knowledge;
using SbModKit.Toolchain;

namespace SbModKit.Tests.Knowledge;

public class KnowledgeBaseTests
{
    [Fact]
    public void Regras_de_array_do_repositorio_sao_lidas()
    {
        var rules = KnowledgeBase.Load().Arrays;

        Assert.Equal("Alias", rules.Keys[0]);
        Assert.True(rules.IsSet("EffectTable", "ChainEffectAliasArray"));
        Assert.True(rules.IsSet("effecttable", "chaineffectaliasarray"));
        // Listas paralelas: a posição liga uma coluna à outra.
        Assert.False(rules.IsSet("EventSpawnTable", "ConditionTriggerEvent"));
        Assert.False(rules.IsSet("ZoneEnvTable", "StateTagNameList"));
        Assert.True(rules.IsPositional("ZoneEventActorTable", "CustomEffectValueByFireElement"));
    }

    [Fact]
    public void Arquivo_mal_escrito_diz_a_linha_do_erro()
    {
        using var directory = new TempDirectory(Path.GetTempPath(), "sbmodkit-conhecimento");
        File.WriteAllText(directory.Combine("arrays.yaml"), "keys: [Alias]\nsets:\n  EffectTable: nao-e-lista\n");
        var error = Assert.Throws<KnowledgeException>(() => KnowledgeBase.Load(directory.Path));
        Assert.Contains("linha 3", error.Message);
    }
}

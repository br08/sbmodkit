using SbModKit.Knowledge;
using SbModKit.Toolchain;

namespace SbModKit.Tests.Support;

/// <summary>Base de conhecimento pequena, para os testes não dependerem do conteúdo de <c>knowledge/</c>.</summary>
internal static class Conhecimento
{
    private const string Arrays = """
        keys: [Alias]
        sets:
          EffectTable: [Dispara, Encerra, Inicio]
        positional: {}
        """;

    private const string Tables = """
        tables:
          EffectTable:
            title: Efeitos
            columns:
              Dispara: dispara
              Encerra: encerra
              "Som?": som
          CharacterTable:
            columns:
              Inicio: começa com
          SkillTable:
            tags: [Combate]
            columns:
              Alvo: causa no alvo
              Alvo.Valor: intensidade
          ItemTable:
            newRows: false
            rowNames: ["Item_{0}_Name"]
        values:
          EffectAction_Veste: veste {0}
        """;

    private const string References = """
        EffectTable:
          Dispara: EffectTable
          Encerra: EffectTable
          CheckAtivo: EffectTable
          ActionValue1: [ItemTable, EffectTable]
        CharacterTable:
          Inicio: EffectTable
        SkillTable:
          Alvo.Alias: EffectTable
        """;

    private const string Assets = """
        CharacterDeadTable:
          "*DeadShow": /Game/Art/Show/
        ItemTable:
          Asset3D: /Game/
        """;

    private const string Groups = """
        - title: Dano das execuções
          match: ["Dano_Execucao*"]
          tags: [Combate]
        - title: Duração dos golpes
          match: ["SkillTable:Duracao"]
        """;

    private const string Moves = """
        - title: Bloqueio Perfeito
          match: ["SkillTable:Bloqueio*"]
        """;

    private const string Tags = """
        Traje: ["*Traje*"]
        Combate: ["*Dano*"]
        """;

    private static readonly Lazy<KnowledgeBase> Loaded = new(() =>
    {
        using var directory = new TempDirectory(Path.GetTempPath(), "sbmodkit-conhecimento");
        foreach (var (name, text) in new[] { ("arrays", Arrays), ("tables", Tables), ("references", References), ("assets", Assets), ("groups", Groups), ("moves", Moves), ("tags", Tags) })
        {
            File.WriteAllText(directory.Combine(name + ".yaml"), text);
        }
        return KnowledgeBase.Load(directory.Path);
    });

    public static KnowledgeBase Base => Loaded.Value;
}

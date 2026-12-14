using SbModKit.Core.Domain;
using SbModKit.Core.Values;
using SbModKit.Diff;
using SbModKit.Knowledge;
using SbModKit.Knowledge.Grouping;
using SbModKit.Tests.Support;
using static SbModKit.Tests.Support.Trees;

namespace SbModKit.Tests.Knowledge;

public class ExplainerTests
{
    private const string Effects = "/Game/Local/Data/EffectTable";

    [Fact]
    public void Cadeia_comeca_pelo_que_o_jogo_aciona_e_segue_ate_o_fim()
    {
        var lines = Explain(
            Table(("Quebra", Row(("Dispara", Names("Recupera")), ("Tempo", 4)))),
            Table(
                ("Quebra", Row(("Dispara", Names("Traje")), ("Tempo", 0))),
                ("Traje", Row(("Action1", new ScalarNode(ScalarType.Enum, "EffectAction_Veste")), ("ActionValue1", "BS_102"))),
                ("Volta", Row(("Encerra", Names("Traje"))))),
            new RowCallers("EffectTable", "Quebra", "CharacterTable", "Inicio", 2, ["Player", "Player_NoHair"]));

        Assert.Equal(
            [
                "começa com Quebra [no jogo: CharacterTable/Player e mais 1]: Tempo: 4 → 0",
                "  não mais: dispara Recupera",
                "  dispara Traje (nova): veste BS_102 (Traje de Pele)",
                "Volta (nova)",
                "  encerra Traje",
            ],
            lines);
    }

    [Fact]
    public void Ciclo_nao_repete_a_explicacao()
    {
        var lines = Explain(Table(), Table(("A", Row(("Dispara", Names("B")))), ("B", Row(("Dispara", Names("A"))))));

        Assert.Equal(["A (nova)", "  dispara B (nova)", "    dispara A"], lines);
    }

    [Fact]
    public void Linhas_parecidas_sao_resumidas()
    {
        var children = Enumerable.Range(1, 9).Select(i => $"Traje_{i}").ToArray();
        var lines = Explain(
            Table(("Raiz", Row(("Dispara", Names())))),
            Table([("Raiz", Row(("Dispara", Names(children)))), .. children.Select(c => (c, Row(("Tempo", 1), ("Dispara", Names("Fim"))))), ("Fim", Row(("Tempo", 9)))]));

        Assert.Equal(
            [
                "Raiz",
                "  dispara Traje_1 (nova)",
                "    dispara Fim (nova)",
                "  dispara Traje_2 (nova)",
                "    dispara Fim",
                "  dispara mais 7 linhas parecidas: Traje_3, Traje_4, Traje_5, Traje_6, Traje_7, Traje_8 e mais 1",
            ],
            lines);
    }

    [Fact]
    public void Valores_soltos_dizem_onde_mudaram()
    {
        var lines = Explain(
            Table(("Dano_Execucao_1", Row(("Valor", 1), ("Tempo", 2))), ("Dano_Execucao_2", Row(("Valor", 1), ("Tempo", 2))), ("Dano_Execucao_3", Row(("Valor", 1), ("Tempo", 2)))),
            Table(("Dano_Execucao_1", Row(("Valor", 5), ("Tempo", 3))), ("Dano_Execucao_2", Row(("Valor", 5), ("Tempo", 3))), ("Dano_Execucao_3", Row(("Valor", 7), ("Tempo", 3)))));

        Assert.Equal(
            [
                "Valor: 1 → 5 em 2 linhas; 1 → 7 em Dano_Execucao_3",
                "Tempo: 2 → 3",
                "Nas linhas Dano_Execucao_1, Dano_Execucao_2, Dano_Execucao_3",
            ],
            lines);
    }

    [Fact]
    public void Troca_de_texto_repetida_e_contada_uma_vez()
    {
        string[] names = ["Parado", "Andando", "Correndo", "Caindo"];
        var lines = Explain(
            Table([.. names.Select(n => ($"Morte{n}", Row(("Som1", $"Morte/{n}"))))]),
            Table([.. names.Select(n => ($"Morte{n}", Row(("Som1", $"Morte/{n}Normal"))))]));

        Assert.Equal("som: acrescenta \"Normal\" a 4 textos, como em \"Morte/Parado\" → \"Morte/ParadoNormal\"", lines[0]);
        Assert.Equal(3, lines.Count);
    }

    [Fact]
    public void Linha_esvaziada_e_dita_numa_frase()
    {
        string[] columns = ["A", "B", "C", "D", "E"];
        var lines = Explain(
            Table(("K", Row([.. columns.Select(c => (c, (object?)1)), ("Valor", 1)]))),
            Table(("K", Row([.. columns.Select(c => (c, (object?)null)), ("Valor", 2)]))));

        Assert.Equal(["K perde o conteúdo de 5 colunas, que voltam ao valor padrão", "Valor: 1 → 2", "Na linha K"], lines);
    }

    [Fact]
    public void Arquivo_inteiro_diz_o_que_substitui()
    {
        var diff = new ModDiff { ModId = "Mod", Fingerprint = "f", BuildId = "b", Assets = [AssetDiffer.Whole("/Game/Art/Malha", "SkeletalMesh", AssetDiffKind.Replaced), AssetDiffer.Whole("/Game/Mods/Nova", "Texture2D", AssetDiffKind.New)] };
        Assert.Equal(["Substitui Malha", "Arquivos que o jogo não tem: Nova"], Text(Assert.Single(new ChangeGrouper(Conhecimento.Base).Group(diff, []))));
    }

    private static List<string> Explain(AssetTree vanilla, AssetTree mod, params RowCallers[] callers)
    {
        var diff = new ModDiff { ModId = "Mod", Fingerprint = "f", BuildId = "b", Assets = [new AssetDiffer(Conhecimento.Base.Arrays).Compare(Effects, vanilla, mod)] };
        var names = new GameNames(Conhecimento.Base.Catalog, new Dictionary<string, string> { ["Item_BS_102_Name"] = "Traje de Pele" });
        return Text(Assert.Single(new ChangeGrouper(Conhecimento.Base).Group(diff, callers, names)));
    }

    private static List<string> Text(ChangeGroup group) => [.. group.Explanation.Select(l => new string(' ', 2 * l.Depth) + l.Text)];
}

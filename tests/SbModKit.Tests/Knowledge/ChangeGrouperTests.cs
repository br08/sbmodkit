using SbModKit.Core.Domain;
using SbModKit.Core.Values;
using SbModKit.Diff;
using SbModKit.Knowledge;
using SbModKit.Knowledge.Grouping;
using SbModKit.Tests.Support;
using static SbModKit.Tests.Support.Trees;

namespace SbModKit.Tests.Knowledge;

public class ChangeGrouperTests
{
    private const string Effects = "/Game/Local/Data/EffectTable";
    private const string Skills = "/Game/Local/Data/SkillTable";

    [Fact]
    public void Linhas_novas_e_quem_as_cita_formam_um_grupo_so()
    {
        var group = Assert.Single(Group([Diff(
            Effects,
            Table(("Quebra", Row(("Dispara", Names("Regenera")), ("Tempo", 4)))),
            Table(
                ("Quebra", Row(("Dispara", Names("Regenera", "TrocaTraje")), ("Tempo", 0))),
                ("TrocaTraje", Row(("Action1", Enum("EffectAction_Veste")), ("ActionValue1", "BS_102"), ("Dispara", Names("Brilho")))),
                ("Brilho", Row(("Tempo", 1)))))]));

        // A coluna Tempo da linha que já existia acompanha a mecânica de que a linha participa.
        Assert.Equal(4, group.Changes.Count);
        Assert.Equal(["Traje"], group.Tags);
    }

    [Fact]
    public void Ligacao_atravessa_tabelas()
    {
        var groups = Group([
            Diff(Effects, Table(("Dano", Row(("Valor", -1)))), Table(("Dano", Row(("Valor", -2))))),
            Diff(Skills, Table(("Golpe", Row(("Alvo", """[{"Alias":"Dano","Valor":-1}]""")))), Table(("Golpe", Row(("Alvo", """[{"Alias":"Dano","Valor":-5}]""")))))]);

        Assert.Equal(2, Assert.Single(groups).Changes.Count);
    }

    [Fact]
    public void So_verificar_outra_linha_mudada_nao_liga_as_duas()
    {
        var groups = Group([Diff(
            Effects,
            Table(("A", Row(("CheckAtivo", Names()), ("Valor", 1))), ("B", Row(("Tempo", 1)))),
            Table(("A", Row(("CheckAtivo", Names("B")), ("Valor", 1))), ("B", Row(("Tempo", 2)))))]);

        Assert.Equal(2, groups.Count);
    }

    [Fact]
    public void Mesmo_elemento_em_varias_linhas_forma_o_proprio_grupo()
    {
        var groups = Group([Diff(
            Skills,
            Table(("Corte", Row(("Alvo", """[{"Alias":"Energia","Valor":200}]"""), ("Som", 1))), ("Chute", Row(("Alvo", """[{"Alias":"Energia","Valor":300}]""")))),
            Table(("Corte", Row(("Alvo", """[{"Alias":"Energia","Valor":100}]"""), ("Som", 2))), ("Chute", Row(("Alvo", """[{"Alias":"Energia","Valor":100}]""")))))]);

        Assert.Equal(["Energia", "Corte"], groups.Select(g => g.Title));
        Assert.Equal(2, groups[0].Changes.Count);
    }

    [Fact]
    public void Mesma_troca_de_texto_forma_um_grupo()
    {
        var groups = Group([Diff(
            Effects,
            Table(("A", Row(("Som1", "Morte/Parado"))), ("B", Row(("Som2", "Morte/Andando")))),
            Table(("A", Row(("Som1", "Morte/ParadoNormal"))), ("B", Row(("Som2", "Morte/AndandoNormal")))))]);

        Assert.Equal("Normal", Assert.Single(groups).Title);
    }

    [Fact]
    public void Linhas_da_mesma_familia_ficam_juntas()
    {
        var groups = Group([Diff(
            Effects,
            Table(("Peca_Critico_1", Row(("Valor", 1))), ("Peca_Critico_2_MK2", Row(("Valor", 2))), ("Outra_Coisa", Row(("Valor", 3)))),
            Table(("Peca_Critico_1", Row(("Valor", 10))), ("Peca_Critico_2_MK2", Row(("Valor", 20))), ("Outra_Coisa", Row(("Valor", 30)))))]);

        Assert.Equal(["Peca_Critico", "Outra_Coisa"], groups.Select(g => g.Title));
    }

    [Fact]
    public void Nome_conhecido_junta_mecanica_e_mudancas_soltas()
    {
        var groups = Group([Diff(
            Effects,
            Table(("Golpe", Row(("Dispara", Names()))), ("Dano_Execucao_1", Row(("Valor", 1)))),
            Table(("Golpe", Row(("Dispara", Names("Dano_Execucao_2")))), ("Dano_Execucao_1", Row(("Valor", 9))), ("Dano_Execucao_2", Row(("Valor", 9)))))]);

        var group = Assert.Single(groups);
        Assert.Equal("Dano das execuções", group.Title);
        Assert.Equal(["Combate"], group.Tags);
    }

    [Fact]
    public void Nome_conhecido_de_coluna_so_vale_para_mudanca_solta()
    {
        var loose = Group([Diff(Skills, Table(("G", Row(("Duracao", 1)))), Table(("G", Row(("Duracao", 2)))))]);
        Assert.Equal("Duração dos golpes", Assert.Single(loose).Title);

        var mechanic = Group([
            Diff(Effects, Table(), Table(("Novo", Row(("Valor", 1))))),
            Diff(Skills, Table(("G", Row(("Duracao", 1), ("Alvo", "[]")))), Table(("G", Row(("Duracao", 2), ("Alvo", """[{"Alias":"Novo"}]""")))))]);
        Assert.Equal("Novo", Assert.Single(mechanic).Title);
    }

    [Fact]
    public void Linhas_que_faltam_no_mod_ficam_a_parte_e_por_ultimo()
    {
        var groups = Group([Diff(Effects, Table(("Velha", Row(("Valor", 1))), ("K", Row(("Valor", 1)))), Table(("K", Row(("Valor", 2)))))]);

        Assert.Equal([false, true], groups.Select(g => g.IsSuspect));
        Assert.Equal("EffectTable: provável tabela velha", groups[1].Title);
    }

    [Fact]
    public void Titulos_repetidos_ganham_numero()
    {
        var groups = Group([
            Diff(Effects, Table(("X", Row(("Valor", 1)))), Table(("X", Row(("Valor", 2))))),
            Diff(Skills, Table(("X", Row(("Valor", 1)))), Table(("X", Row(("Valor", 2)))))]);

        Assert.Equal(["X", "X (2)"], groups.Select(g => g.Title));
    }

    [Fact]
    public void Cada_mudanca_fica_em_exatamente_um_grupo()
    {
        var diff = new[]
        {
            Diff(Effects, Table(("A", Row(("Valor", 1), ("Dispara", Names("B"))))), Table(("A", Row(("Valor", 2), ("Dispara", Names("N")))), ("N", Row(("Encerra", Names("A")))))),
            Diff(Skills, Table(("G", Row(("Alvo", """[{"Alias":"A","Valor":1}]""")))), Table(("G", Row(("Alvo", """[{"Alias":"N","Valor":1}]"""))))),
            AssetDiffer.Whole("/Game/Malha", "SkeletalMesh", AssetDiffKind.Replaced),
        };

        var grouped = Group(diff).SelectMany(g => g.Changes).Select(c => c.ToString()).ToList();

        Assert.Equal(diff.SelectMany(d => d.Changes).Select(c => c.ToString()).Order(), grouped.Order());
    }

    [Theory]
    [InlineData("1", "Troca de traje")]
    [InlineData("troca de traje", "Troca de traje")]
    [InlineData("energia", "Energia por golpe")]
    [InlineData("Dano", "Dano")]
    public void Grupo_e_escolhido_por_numero_titulo_ou_trecho(string query, string expected) => Assert.Equal(expected, Titles().Pick(query).Title);

    [Theory]
    [InlineData("0")]
    [InlineData("9")]
    [InlineData("")]
    [InlineData("nada")]
    [InlineData("e")]
    public void Escolha_ambigua_ou_inexistente_e_recusada(string query) => Assert.Throws<KnowledgeException>(() => Titles().Pick(query));

    private static ChangeGroup[] Titles() =>
        [.. new[] { "Troca de traje", "Energia por golpe", "Dano", "Dano de queda" }.Select(t => new ChangeGroup { Title = t, Changes = [] })];

    private static AssetDiff Diff(string asset, AssetTree vanilla, AssetTree mod) => new AssetDiffer(Conhecimento.Base.Arrays).Compare(asset, vanilla, mod);

    private static ScalarNode Enum(string value) => new(ScalarType.Enum, value);

    private static IReadOnlyList<ChangeGroup> Group(IReadOnlyList<AssetDiff> assets) =>
        new ChangeGrouper(Conhecimento.Base).Group(new ModDiff { ModId = "Mod", Fingerprint = "f", BuildId = "b", Assets = assets }, []);
}

using SbModKit.Core.Domain;
using SbModKit.Core.Values;
using static SbModKit.Tests.Support.Trees;

namespace SbModKit.Tests.Diff;

public class TreeDifferTests
{
    [Fact]
    public void So_a_celula_mudada_aparece() =>
        Assert.Equal(["~ Dano: 1.5 → 4"], DiffRow(Row(("Dano", 1.5), ("Nome", "a")), Row(("Dano", 4.0), ("Nome", "a"))));

    [Fact]
    public void Diferenca_que_o_jogo_nao_enxerga_nao_e_mudanca() =>
        Assert.Empty(DiffRow(
            Row(("Nome", Names("P_Eve_X")), ("Json", """[{"Alias":"A","Time":1}]"""), ("Vazio", ""), ("Lista", "[]"), ("Outra", "")),
            Row(("Nome", Names("p_eve_x")), ("Json", """[ { "Time":1.0, "Alias":"A" } ]"""), ("Vazio", ""), ("Lista", ""), ("Outra", "[]"))));

    [Fact]
    public void Json_embutido_e_comparado_por_dentro_e_casado_pela_chave() =>
        Assert.Equal(
            [
                "~ Json[Alias=A].Valor: 200 → 100",
                """- Json[Alias=B]: {Alias: "B"}""",
                """+ Json[Alias=C]: {Alias: "C"}""",
            ],
            DiffRow(
                Row(("Json", """[{"Alias":"A","Valor":200}, {"Alias":"B"}]""")),
                Row(("Json", """[{"Alias":"C"}, {"Alias":"A","Valor":100}]"""))));

    [Fact]
    public void Campo_novo_ou_retirado_dentro_do_json_aparece_sozinho() =>
        Assert.Equal(
            ["- Json.b: 2", "+ Json.c: true"],
            DiffRow(Row(("Json", """{"a":1,"b":2}""")), Row(("Json", """{"a":1,"c":TRUE}"""))));

    [Fact]
    public void Preencher_uma_celula_vazia_e_acrescentar_elementos() =>
        Assert.Equal(["""+ Json[Alias=A]: {Alias: "A"}"""], DiffRow(Row(("Json", "")), Row(("Json", """[{"Alias":"A"}]"""))));

    [Fact]
    public void Reordenar_aparece_como_uma_mudanca_so() =>
        Assert.Equal(
            ["~ Json[*]: [A, B, C] → [C, A, B]"],
            DiffRow(
                Row(("Json", """[{"Alias":"A"},{"Alias":"B"},{"Alias":"C"}]""")),
                Row(("Json", """[{"Alias":"C"},{"Alias":"A"},{"Alias":"B"}]"""))));

    [Fact]
    public void Remover_a_primeira_de_duas_chaves_iguais_nao_mexe_na_segunda() =>
        Assert.Equal(
            ["""- Json[Alias=A]: {Alias: "A"}"""],
            DiffRow(Row(("Json", """[{"Alias":"A"},{"Alias":"A","Atraso":1.5}]""")), Row(("Json", """[{"Alias":"A","Atraso":1.5}]"""))));

    [Fact]
    public void Terceira_repeticao_da_mesma_chave_ganha_numero() =>
        Assert.Equal(
            ["""+ Json[Alias=A#3]: {Alias: "A", Atraso: 3}"""],
            DiffRow(
                Row(("Json", """[{"Alias":"A"},{"Alias":"A","Atraso":1.5}]""")),
                Row(("Json", """[{"Alias":"A","Atraso":3},{"Alias":"A"},{"Alias":"A","Atraso":1.5}]"""))));

    [Fact]
    public void Mudar_um_de_dois_elementos_repetidos_nao_aparece_como_troca_de_ordem() =>
        Assert.Equal(
            ["+ Json[Alias=A].Atraso: 2"],
            DiffRow(Row(("Json", """[{"Alias":"A"},{"Alias":"A"}]""")), Row(("Json", """[{"Alias":"A","Atraso":2},{"Alias":"A"}]"""))));

    [Fact]
    public void Elemento_novo_guarda_os_vizinhos_que_tem_no_mod()
    {
        var change = Assert.Single(DiffTables(
            Table(("K", Row(("Json", """[{"Alias":"A"},{"Alias":"B"}]""")))),
            Table(("K", Row(("Json", """[{"Alias":"A"},{"Alias":"Novo"},{"Alias":"B"}]"""))))).Changes);

        Assert.NotNull(change.Placement);
        Assert.Equal(1, change.Placement.Index);
        Assert.Equal(["[Alias=A]", "[Alias=Novo]", "[Alias=B]"], change.Placement.Siblings.Select(s => s.ToString()));
    }

    [Fact]
    public void Entrada_nova_de_mapa_guarda_a_chave_original()
    {
        var chave = new ScalarNode(ScalarType.Name, "Nova");
        var change = Assert.Single(DiffTables(
            Table(("K", Row(("Mapa", new MapNode([new(new ScalarNode(ScalarType.Name, "A"), Node(1))]))))),
            Table(("K", Row(("Mapa", new MapNode([new(chave, Node(2)), new(new ScalarNode(ScalarType.Name, "a"), Node(1))])))))).Changes);

        Assert.Equal("+ Mapa{Nova}: 2", Describe(change));
        Assert.Equal(0, change.Placement?.Index);
        Assert.Same(chave, change.Placement?.Key);
    }

    [Fact]
    public void Linha_nova_guarda_a_posicao_na_tabela_do_mod()
    {
        var linha = Row(("V", 1));
        var change = Assert.Single(DiffTables(Table(("A", linha), ("B", linha)), Table(("A", linha), ("Nova", linha), ("B", linha))).Changes);

        Assert.Equal(1, change.Placement?.Index);
        Assert.Equal(["{A}", "{Nova}", "{B}"], change.Placement?.Siblings.Select(s => s.ToString()));
    }

    [Fact]
    public void Ordem_das_linhas_e_propriedades_da_tabela_viram_aviso()
    {
        var linha = Row(("V", 1));
        AssetTree Tabela(StructNode propriedades, params string[] linhas) =>
            new("DataTable", new TableTree("/Script/SB.Linha", linhas.Select(l => KeyValuePair.Create(l, () => linha)), propriedades), null);
        var vanilla = Tabela(Row(("Indice", Names("V"))), "A", "B");

        Assert.Empty(DiffTables(vanilla, Tabela(Row(("Indice", Names("v"))), "A", "Nova", "B")).Warnings);
        Assert.Contains("ordem das linhas", Assert.Single(DiffTables(vanilla, Tabela(Row(("Indice", Names("V"))), "B", "A")).Warnings));
        Assert.Contains("propriedades da tabela", Assert.Single(DiffTables(vanilla, Tabela(Row(), "A", "B")).Warnings));
    }

    [Fact]
    public void Array_em_que_falta_a_chave_em_algum_elemento_e_um_valor_so() =>
        Assert.Equal(
            ["""~ Json: [{Alias: "A"}, {Outro: 1}] → [{Alias: "A"}]"""],
            DiffRow(Row(("Json", """[{"Alias":"A"},{"Outro":1}]""")), Row(("Json", """[{"Alias":"A"}]"""))));

    [Fact]
    public void Json_malformado_e_comparado_como_texto_e_gera_aviso()
    {
        var diff = DiffTables(
            Table(("K", Row(("Json", """[{"Alias":"A"}]""")))),
            Table(("K", Row(("Json", """[{"Alias":"A"}],[{"Alias":"B"}]""")))));

        Assert.Equal("Json", Assert.Single(diff.Changes).Path.Field.ToString());
        Assert.Contains("o JSON do mod está malformado", Assert.Single(diff.Warnings));
    }

    [Fact]
    public void Coluna_que_e_conjunto_e_comparada_elemento_a_elemento() =>
        Assert.Equal(["- Efeitos[=B]: B", "+ Efeitos[=C]: C"], DiffRow(Row(("Efeitos", Names("A", "B"))), Row(("Efeitos", Names("A", "C")))));

    [Theory]
    [InlineData("Paralela")]
    [InlineData("PorPosicao")]
    public void Array_sem_regra_ou_posicional_e_um_valor_so(string column) =>
        Assert.Equal([$"~ {column}: [A, B] → [A, C]"], DiffRow(Row((column, Names("A", "B"))), Row((column, Names("A", "C")))));

    [Fact]
    public void Regra_posicional_vale_mesmo_quando_ha_chave() =>
        Assert.Equal(
            ["""~ PorPosicao: [{Alias: "A"}] → [{Alias: "A"}, {Alias: "B"}]"""],
            DiffRow(Row(("PorPosicao", """[{"Alias":"A"}]""")), Row(("PorPosicao", """[{"Alias":"A"},{"Alias":"B"}]"""))));

    [Fact]
    public void Conjunto_com_valor_repetido_ou_none_e_um_valor_so() =>
        Assert.Equal(["~ Efeitos: [A, None] → [A, B]"], DiffRow(Row(("Efeitos", Names("A", ""))), Row(("Efeitos", Names("A", "B")))));

    [Fact]
    public void Propriedade_ausente_vale_o_padrao_da_classe() =>
        Assert.Equal(["~ bEnable: (padrão da classe) → False"], DiffRow(Row(), Row(("bEnable", false))));

    [Fact]
    public void Linha_nova_e_linha_que_falta()
    {
        var diff = DiffTables(Table(("A", Row(("V", 1))), ("B", Row(("V", 1)))), Table(("a", Row(("V", 1))), ("C", Row(("V", 1)))));

        Assert.Equal([(ChangeKind.Added, "C"), (ChangeKind.Removed, "B")], diff.Changes.Select(c => (c.Kind, c.Path.Row)));
        Assert.Null(diff.Changes[0].Suspicion);
        Assert.Equal(SuspicionReason.MissingRow, diff.Changes[1].Suspicion?.Reason);
    }

    [Fact]
    public void Asset_que_nao_da_para_abrir_vira_uma_mudanca_do_arquivo_inteiro()
    {
        var diff = DiffTables(Table(("A", Row(("V", 1)))), AssetTree.Opaque("DataTable", Message.Raw("não entendi")));

        Assert.Equal(AssetDiffKind.Replaced, diff.Kind);
        Assert.Equal(Asset, Assert.Single(diff.Changes).Path.ToString());
        Assert.Contains("não entendi", Assert.Single(diff.Warnings));
    }

    [Fact]
    public void Mudanca_iguais_de_dois_mods_tem_o_mesmo_efeito()
    {
        var vanilla = Table(("K", Row(("Json", """[{"Alias":"A"}]"""))));
        var a = DiffTables(vanilla, Table(("K", Row(("Json", """[{"Alias":"A"}, {"Alias":"B","T":1}]"""))))).Changes[0];
        var b = DiffTables(vanilla, Table(("K", Row(("Json", """[{"Alias":"B", "T":1.0},{"Alias":"A"}]"""))))).Changes[0];
        var c = DiffTables(vanilla, Table(("K", Row(("Json", """[{"Alias":"A"}, {"Alias":"B","T":2}]"""))))).Changes[0];

        Assert.True(a.HasSameEffect(b));
        Assert.False(a.HasSameEffect(c));
        Assert.Equal(a.Id, c.Id);
    }
}

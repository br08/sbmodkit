using SbModKit.Core.Domain;
using SbModKit.Core.Values;
using SbModKit.Diff;
using SbModKit.Knowledge;
using SbModKit.Tests.Support;
using static SbModKit.Tests.Support.Trees;

namespace SbModKit.Tests.Knowledge;

public class ReferenceFinderTests
{
    private static ReferenceFinder Finder => Conhecimento.Base.References;

    [Fact]
    public void Acha_citacoes_em_listas_e_dentro_de_JSON()
    {
        Assert.Equal(["Dispara → A", "Dispara → B"], Find("EffectTable", Row(("Dispara", Names("A", "B")), ("Outra", Names("C")))));
        Assert.Equal(["Alvo.Alias → Dano"], Find("SkillTable", Row(("Alvo", """[{"Alias":"Dano","Valor":-2}]"""))));
    }

    [Fact]
    public void None_e_texto_vazio_nao_sao_citacoes() =>
        Assert.Empty(Find("EffectTable", Row(("Dispara", Names("None")), ("ActionValue1", ""))));

    [Fact]
    public void Tabela_sem_regras_nao_cita_ninguem()
    {
        Assert.False(Finder.Knows("MapTable"));
        Assert.Empty(Find("MapTable", Row(("Dispara", Names("A")))));
    }

    [Fact]
    public void Coluna_pode_citar_mais_de_uma_tabela()
    {
        var reference = Assert.Single(Finder.In("EffectTable", ValuePath.Empty, Row(("ActionValue1", "BS_102"))));
        Assert.Equal([new RowId("ItemTable", "bs_102"), new RowId("effecttable", "BS_102")], reference.Targets);
    }

    [Fact]
    public void Mudanca_so_toca_no_que_entrou_ou_saiu()
    {
        Assert.Equal(["Dispara → C"], Touched(Row(("Dispara", Names("A", "B"))), Row(("Dispara", Names("A", "B", "C")))));
        Assert.Equal(["Dispara → B"], Touched(Row(("Dispara", Names("A", "B"))), Row(("Dispara", Names("A")))));
    }

    [Theory]
    [InlineData("Dispara", false, false, true)]
    [InlineData("Encerra.DispelFlagsArray", false, true, false)]
    [InlineData("ConditionActive_CheckEffectAliasArray", true, false, false)]
    [InlineData("Condition_NoneEffectAliasArray", true, false, false)]
    [InlineData("ActiveTargetFilterAlias", true, false, false)]
    [InlineData("ConditionChainSelfEffectAliasArray", false, false, true)]
    [InlineData("TargetChainEffectAliasWhenZeroShieldArray", false, false, true)]
    public void Verificar_e_encerrar_nao_sao_acionar(string column, bool check, bool dispel, bool trigger)
    {
        var reference = new RowReference(column, "X", ["EffectTable"]);
        Assert.Equal((check, dispel, trigger), (reference.IsCheck, reference.IsDispel, reference.IsTrigger));
    }

    [Fact]
    public void Levantamento_conta_quem_cita_cada_linha()
    {
        var table = Table(
            ("A", Row(("Dispara", Names("X", "X")))),
            ("B", Row(("Dispara", Names("X", "Y")))),
            ("X", Row(("Dispara", Names("X"))))).Table!;

        var callers = new CallerFinder(Finder).Find("EffectTable", table);

        var x = Assert.Single(callers, c => c.Row == "X");
        Assert.Equal(("EffectTable", "EffectTable", "Dispara", 2), (x.Table, x.SourceTable, x.Column, x.Count));
        // Citar a si mesma não conta, e citar duas vezes conta uma.
        Assert.Equal(["A", "B"], x.Examples);
        Assert.Equal(["B"], Assert.Single(callers, c => c.Row == "Y").Examples);
    }

    private static IEnumerable<string> Find(string table, StructNode row) => Finder.In(table, ValuePath.Empty, row).Select(r => $"{r.Column} → {r.Name}");

    private static IEnumerable<string> Touched(StructNode vanilla, StructNode mod) =>
        new AssetDiffer(Conhecimento.Base.Arrays).Compare(Asset, Table(("K", vanilla)), Table(("K", mod))).Changes
            .SelectMany(Finder.Touched).Select(r => $"{r.Column} → {r.Name}");
}

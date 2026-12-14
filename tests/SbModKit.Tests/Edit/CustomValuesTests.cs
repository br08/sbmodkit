using SbModKit.Core.Domain;
using SbModKit.Core.Values;
using SbModKit.Diff;
using SbModKit.Edit;
using SbModKit.Tests.Support;
using static SbModKit.Tests.Support.SyntheticTable;

namespace SbModKit.Tests.Edit;

public class CustomValuesTests
{
    private static readonly (string, Cells)[] Vanilla =
    [
        ("A", new Cells { ["Dano"] = 1.0, ["Nivel"] = 2, ["Nome"] = "Antigo", ["Json"] = """[{"Alias":"X","T":1,"On":true}]""", ["Efeitos"] = new[] { "E" }, ["Direcao"] = (1.0, 0.0, 0.0) }),
    ];

    [Theory]
    [InlineData("Dano", "2,5", "2.5")]
    [InlineData("Nivel", "-3", "-3")]
    [InlineData("Ativo", "sim", "True")]
    [InlineData("Nome", "Novo_Nome_7", "Novo_Nome_7")]
    [InlineData("Nome", "None", "None")]
    [InlineData("Tipo", "tipo_impacto", "Tipo_Impacto")]
    [InlineData("Texto", "olá = [mundo]", "\"olá = [mundo]\"")]
    [InlineData("Json[Alias=X].T", "0,5", "0.5")]
    [InlineData("Json[Alias=X].On", "não", "false")]
    [InlineData("Json[Alias=X].Alias", "Y\"z", "\"Y\"z\"")]
    public void Valor_digitado_tem_o_tipo_do_que_ja_esta_la(string field, string text, string expected)
    {
        var accepted = Set([], (field, text));

        var result = Apply(Vanilla, accepted);
        Assert.Empty(ChangeCheck.FindProblems(accepted, Compare(Read(Vanilla), result)));
        // Trocar a chave troca o elemento; o resto continua no mesmo endereço.
        var path = ValuePath.Parse(field.EndsWith(".Alias", StringComparison.Ordinal) ? """Json[Alias=Y"z].Alias""" : field);
        Assert.Equal(expected, ValueLookup.Find(result.Table!["A"]!, path)?.ToDisplay());
    }

    [Theory]
    [InlineData("Dano", "muito", "não é um número")]
    [InlineData("Nivel", "1.5", "número inteiro")]
    [InlineData("Nivel", "99999999999", "número inteiro")]
    [InlineData("Ativo", "talvez", "sim nem não")]
    [InlineData("Tipo", "Corte", "Parecidos: Tipo_Corte")]
    [InlineData("Json", """[{"Alias":"X"}""", "não é um JSON válido")]
    [InlineData("Json[Alias=Z].T", "1", "não existe")]
    [InlineData("Efeitos", "A, B", "Não sei interpretar")]
    [InlineData("Direcao", "(X=1)", "Não sei interpretar")]
    public void Valor_que_nao_serve_diz_por_que(string field, string text, string message)
    {
        var error = Assert.Throws<EditException>(() => { Set([], (field, text)); });
        Assert.Contains(message, error.Message);
        Assert.Contains(field, error.Message);
    }

    [Fact]
    public void Digitar_o_valor_do_jogo_desfaz_a_mudanca_do_mod()
    {
        var mod = Compare(Read(Vanilla), Read(("A", new Cells { ["Dano"] = 9.0, ["Nivel"] = 9, ["Nome"] = "Antigo", ["Json"] = """[{"Alias":"X","T":1,"On":true}]""", ["Efeitos"] = new[] { "E" }, ["Direcao"] = (1.0, 0.0, 0.0) })));
        Assert.Equal(2, mod.Count);

        Assert.Equal(["~ Dano: 1 → 9"], Set(mod, ("Nivel", "2")).Select(Trees.Describe));
    }

    [Fact]
    public void Trocar_o_json_inteiro_vira_so_o_que_ficou_diferente() =>
        Assert.Equal(
            ["~ Json[Alias=X].T: 1 → 2", """+ Json[Alias=Y]: {Alias: "Y"}"""],
            Set([], ("Json", """[{"Alias":"X","T":2,"On":true},{"Alias":"Y"}]""")).Select(Trees.Describe));

    [Fact]
    public void Linha_nova_do_mod_pode_ter_um_valor_trocado()
    {
        var mod = Compare(Read(Vanilla), Read([.. Vanilla, ("Nova", new Cells { ["Dano"] = 5.0, ["Json"] = """[{"Alias":"X","T":1}]""" })]));

        var accepted = CustomValues.Apply(new AssetDiffer(Trees.Rules), Trees.Asset, Read(Vanilla).Table!, mod, [new(Path("Nova", "Json[Alias=X].T"), "7"), new(Path("nova", "Dano"), "6")]);

        Assert.Equal(["+ : {Json: [{Alias: \"X\", T: 7}], Dano: 6}"], accepted.Select(Trees.Describe));
        Assert.Empty(ChangeCheck.FindProblems(accepted, Compare(Read(Vanilla), Apply(Vanilla, accepted))));
        // O valor que veio do mod continua intacto.
        Assert.Equal("5", ((StructNode)mod[0].Value!)["Dano"]!.ToDisplay());
    }

    [Fact]
    public void Linha_que_nao_existe_ou_que_o_mod_tira_nao_pode_ser_editada()
    {
        var removal = Compare(Read(Vanilla), Read());

        Assert.Contains("não tem a linha \"Z\"", Assert.Throws<EditException>(() => { CustomValues.Apply(new AssetDiffer(Trees.Rules), Trees.Asset, Read(Vanilla).Table!, [], [new(Path("Z", "Dano"), "1")]); }).Message);
        Assert.Contains("tira a linha A", Assert.Throws<EditException>(() => { Set(removal, ("Dano", "1")); }).Message);
    }

    private static IReadOnlyList<Change> Set(IReadOnlyList<Change> accepted, params (string Field, string Text)[] values) =>
        CustomValues.Apply(new AssetDiffer(Trees.Rules), Trees.Asset, Read(Vanilla).Table!, accepted, values.Select(v => new CustomValue(Path("A", v.Field), v.Text)));

    private static EntryPath Path(string row, string field) => new(Trees.Asset, EntryPath.TableExport, row, ValuePath.Parse(field));
}

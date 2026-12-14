using SbModKit.Core.Domain;
using SbModKit.Core.Values;
using SbModKit.Edit;
using static SbModKit.Tests.Support.Trees;

namespace SbModKit.Tests.Edit;

/// <summary>A conferência final tem de apontar qualquer diferença entre o pedido e o resultado.</summary>
public class ChangeCheckTests
{
    private static readonly AssetTree Vanilla = Table(("A", Row(("Dano", 1.0), ("Json", """[{"Alias":"X"},{"Alias":"Y"},{"Alias":"Z"}]"""))), ("B", Row(("Dano", 1.0))));

    [Fact]
    public void Resultado_igual_ao_pedido_passa() => Assert.Empty(Check(Vanilla, Vanilla));

    [Fact]
    public void Mudanca_que_faltou_e_apontada()
    {
        var wanted = Table(("A", Row(("Dano", 2.0), ("Json", """[{"Alias":"X"},{"Alias":"Y"},{"Alias":"Z"}]"""))), ("B", Row(("Dano", 1.0))));

        Assert.Contains("A / Dano: a mudança pedida não está no pacote", Assert.Single(Check(wanted, Vanilla)));
    }

    [Fact]
    public void Mudanca_que_ninguem_pediu_e_apontada()
    {
        var result = Table(("A", Row(("Dano", 1.0), ("Json", """[{"Alias":"X"},{"Alias":"Y"},{"Alias":"Z"}]"""))), ("B", Row(("Dano", 3.0))));

        Assert.Contains("B / Dano: mudou sem ninguém pedir (1 → 3)", Assert.Single(Check(Vanilla, result)));
    }

    [Fact]
    public void Valor_errado_e_apontado()
    {
        AssetTree With(double dano) => Table(("A", Row(("Dano", dano), ("Json", """[{"Alias":"X"},{"Alias":"Y"},{"Alias":"Z"}]"""))), ("B", Row(("Dano", 1.0))));

        Assert.Contains("A / Dano: deveria ficar 2 e ficou 3", Assert.Single(Check(With(2), With(3))));
    }

    [Fact]
    public void Linha_que_sumiu_e_apontada() =>
        Assert.Contains("DataTable / B: mudou sem ninguém pedir", Assert.Single(Check(Vanilla, Table(("A", Vanilla.Table!["A"]!)))));

    [Fact]
    public void Ordem_e_conferida_so_entre_os_elementos_que_sobraram()
    {
        AssetTree Json(string json) => Table(("A", Row(("Dano", 1.0), ("Json", json))), ("B", Row(("Dano", 1.0))));
        var order = DiffTables(Vanilla, Json("""[{"Alias":"Z"},{"Alias":"Y"},{"Alias":"X"}]""")).Changes;
        var removal = DiffTables(Vanilla, Json("""[{"Alias":"X"},{"Alias":"Z"}]""")).Changes;

        Assert.Empty(ChangeCheck.FindProblems([.. order, .. removal], DiffTables(Vanilla, Json("""[{"Alias":"Z"},{"Alias":"X"}]""")).Changes));
        Assert.Contains("a ordem dos elementos não ficou como pedido", Assert.Single(ChangeCheck.FindProblems([.. order, .. removal], DiffTables(Vanilla, Json("""[{"Alias":"X"},{"Alias":"Z"}]""")).Changes)));
    }

    [Fact]
    public void Elemento_novo_repetido_e_reconhecido_pelo_conteudo()
    {
        AssetTree Json(string json) => Table(("A", Row(("Dano", 1.0), ("Json", json))), ("B", Row(("Dano", 1.0))));
        const string rest = """{"Alias":"X"},{"Alias":"Y"},{"Alias":"Z"}""";
        var both = DiffTables(Vanilla, Json($$"""[{{rest}},{"Alias":"N","T":1},{"Alias":"N","T":2}]""")).Changes;
        Assert.Equal("[Alias=N#2]", both[1].Path.Field.Segments[^1].ToString());

        var second = DiffTables(Vanilla, Json($$"""[{{rest}},{"Alias":"N","T":2}]""")).Changes;
        Assert.Empty(ChangeCheck.FindProblems([both[1]], second));
        Assert.NotEmpty(ChangeCheck.FindProblems([both[0]], second));
    }

    private static IReadOnlyList<string> Check(AssetTree wanted, AssetTree result) =>
        ChangeCheck.FindProblems(DiffTables(Vanilla, wanted).Changes, DiffTables(Vanilla, result).Changes);
}

using SbModKit.Core.Domain;
using SbModKit.Core.Values;
using SbModKit.Diff;
using static SbModKit.Tests.Support.Trees;

namespace SbModKit.Tests.Diff;

public class ListAlignerTests
{
    private static readonly ListNode Repetida = Json("""[{"Alias":"A"},{"Alias":"B"},{"Alias":"a","T":1}]""");

    [Fact]
    public void Quem_aplica_a_mudanca_numera_os_elementos_como_o_diff()
    {
        var ids = ListAligner.Identify(Repetida, PathSegment.Element("Alias", "Qualquer"));

        Assert.Equal(["[Alias=A]", "[Alias=B]", "[Alias=a#2]"], ids?.Select(s => s.ToString()));
        Assert.Equal(ListAligner.Align(Rules, "EffectTable", "Json", Repetida, Repetida)?.Vanilla, ids);
    }

    [Fact]
    public void Conjunto_e_identificado_pelo_proprio_valor() =>
        Assert.Equal(["[=X]", "[=Y]"], ListAligner.Identify(Names("X", "Y"), PathSegment.Item("Z"))?.Select(s => s.ToString()));

    [Fact]
    public void Criterio_que_nao_serve_para_todos_os_elementos_nao_identifica_nenhum()
    {
        Assert.Null(ListAligner.Identify(Json("""[{"Alias":"A"},{"Outro":1}]"""), PathSegment.Element("Alias", "A")));
        Assert.Null(ListAligner.Identify(Names("X", "x"), PathSegment.Item("X")));
        Assert.Null(ListAligner.Identify(Names("X"), PathSegment.Element("Alias", "X")));
        Assert.Null(ListAligner.Identify(Names("X"), PathSegment.Order));
    }

    [Fact]
    public void Chave_repetida_casa_primeiro_com_o_elemento_identico()
    {
        var mod = Json("""[{"Alias":"a","T":1},{"Alias":"A","T":5}]""");

        // O primeiro do mod é idêntico ao segundo do jogo; o outro fica com o que sobrou.
        Assert.Equal(["[Alias=a#2]", "[Alias=A]"], ListAligner.Align(Rules, "EffectTable", "Json", Repetida, mod)?.Mod.Select(s => s.ToString()));
    }

    private static ListNode Json(string text) => (ListNode)((JsonCellNode)Node(text)).Root;
}

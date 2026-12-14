using SbModKit.Core.Domain;
using SbModKit.Core.Values;
using SbModKit.Diff;
using static SbModKit.Tests.Support.Trees;

namespace SbModKit.Tests.Diff;

public class ChangeTextTests
{
    [Fact]
    public void Lista_do_mesmo_tamanho_mostra_so_as_posicoes_que_mudaram() =>
        Assert.Equal("[1] B → X", Text(Names("A", "B", "C"), Names("A", "X", "C")));

    [Fact]
    public void Lista_de_outro_tamanho_mostra_o_que_entrou_e_saiu() =>
        Assert.Equal("− A; + X; + B", Text(Names("A", "B", "C"), Names("X", "B", "B", "C")));

    [Fact]
    public void Valor_simples_mostra_antes_e_depois() => Assert.Equal("1.5 → 4", Text(Node(1.5), Node(4.0)));

    [Fact]
    public void Entrada_nova_mostra_so_o_valor() =>
        Assert.Equal("{Dano: 2}", ChangeText.Values(new Change { Path = new EntryPath(Asset, EntryPath.TableExport, "Nova"), Kind = ChangeKind.Added, Value = Row(("Dano", 2)) }));

    [Fact]
    public void Texto_respeita_a_largura() => Assert.Equal(60, Text(Node(new string('a', 300)), Node("b"), 115).Split(" → ")[0].Length + 3);

    private static string Text(ValueNode before, ValueNode after, int width = 120) => ChangeText.Values(
        new Change { Path = new EntryPath(Asset, EntryPath.TableExport, "K", ValuePath.Parse("Campo")), Kind = ChangeKind.Modified, Vanilla = before, Value = after }, width);
}

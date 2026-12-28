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

    [Fact]
    public void Arvore_de_uma_linha_nova_traz_todos_os_campos()
    {
        var row = Row(("Dano", 2), ("Vazio", ""), ("Lista", Names("A", "B")));
        var node = ChangeText.Outline(new Change { Path = new EntryPath(Asset, EntryPath.TableExport, "Nova"), Kind = ChangeKind.Added, Value = row });

        Assert.Equal(["+ linha que o jogo não tem", "  Dano: 2", "  Lista: [A, B]"], Lines(node));
    }

    [Fact]
    public void Arvore_de_uma_troca_mostra_antes_e_depois() => Assert.Equal(["Campo: 1.5 → 4"], Lines(ChangeText.Outline(Set("Campo", Node(1.5), Node(4.0)))));

    [Fact]
    public void Arvore_de_uma_lista_mostra_so_o_que_mudou()
    {
        Assert.Equal(["Campo:", "  [1]: B → X"], Lines(ChangeText.Outline(Set("Campo", Names("A", "B", "C"), Names("A", "X", "C")))));
        Assert.Equal(["Campo: - A, + X, + B"], Lines(ChangeText.Outline(Set("Campo", Names("A", "B", "C"), Names("X", "B", "B", "C")))));
    }

    [Fact]
    public void Elemento_de_um_conjunto_nao_repete_o_nome_dele() =>
        Assert.Equal(["+ Campo: A"], Lines(ChangeText.Outline(Set("Campo[=A]", null, Node("A")) with { Kind = ChangeKind.Added })));

    private static string Text(ValueNode before, ValueNode after, int width = 120) => ChangeText.Values(Set("Campo", before, after), width);

    private static Change Set(string field, ValueNode? before, ValueNode after) =>
        new() { Path = new EntryPath(Asset, EntryPath.TableExport, "K", ValuePath.Parse(field)), Kind = ChangeKind.Modified, Vanilla = before, Value = after };

    private static List<string> Lines(OutlineNode node) => [.. OutlineNode.Lines([node]).Select(l => new string(' ', 2 * l.Depth) + l.Text)];
}

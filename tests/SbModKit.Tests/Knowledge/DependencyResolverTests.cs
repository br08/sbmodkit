using SbModKit.Core.Domain;
using SbModKit.Core.Values;
using SbModKit.Knowledge;
using SbModKit.Tests.Support;
using static SbModKit.Tests.Support.Trees;

namespace SbModKit.Tests.Knowledge;

/// <summary>Em <see cref="Conhecimento"/>, <c>Dispara</c> e <c>CheckAtivo</c> citam linhas da EffectTable.</summary>
public class DependencyResolverTests
{
    [Fact]
    public void Desligar_uma_linha_nova_desfaz_o_que_passou_a_cita_la_em_cadeia()
    {
        var changes = Changes(
            Table(("Inicio", Row(("Dispara", "Antigo"), ("Dano", 1))), ("Outro", Row(("Dano", 1)))),
            Table(
                ("Inicio", Row(("Dispara", "Nova1"), ("Dano", 2))),
                ("Outro", Row(("Dano", 2), ("CheckAtivo", "Nova2"))),
                ("Nova1", Row(("Dispara", "Nova2"))),
                ("Nova2", Row(("Dano", 3)))));
        var off = changes.Single(c => c.Path.Row == "Nova2");

        var dependents = Resolve(changes.Where(c => c != off), off);

        Assert.Equal(["Inicio / Dispara", "Nova1", "Outro / CheckAtivo"], dependents.Select(d => Local(d.Change)).Order());
        Assert.Equal("cita EffectTable/Nova1, que deixaria de existir", dependents.Single(d => d.Change.Path.Row == "Inicio").Reason);
    }

    [Fact]
    public void Linha_que_outro_mod_tambem_cria_continua_existindo()
    {
        var changes = Changes(Table(("A", Row(("Dispara", "")))), Table(("A", Row(("Dispara", "Nova"))), ("Nova", Row(("Dano", 3)))));
        var added = changes.Single(c => c.Kind == ChangeKind.Added);

        Assert.Empty(Resolve([.. changes.Where(c => c != added), added with { Value = Row(("Dano", 4)) }], added));
    }

    [Fact]
    public void Restaurar_uma_citacao_traz_de_volta_a_linha_que_o_mod_tirava()
    {
        var changes = Changes(Table(("A", Row(("Dispara", "Velha"))), ("Velha", Row(("Dano", 1)))), Table(("A", Row(("Dispara", "")))));
        var citation = changes.Single(c => c.Path.Row == "A");

        var dependent = Assert.Single(Resolve(changes.Where(c => c != citation), citation));

        Assert.Equal("Velha", dependent.Change.Path.Row);
        Assert.Equal("tira EffectTable/Velha, que volta a ser citada", dependent.Reason);
    }

    [Fact]
    public void Linha_que_outro_mod_passou_a_citar_nao_pode_ser_tirada()
    {
        var vanilla = Table(("A", Row(("Dispara", ""))), ("Velha", Row(("Dano", 1))));
        var removal = Assert.Single(Changes(vanilla, Table(("A", Row(("Dispara", ""))))));
        var citation = Assert.Single(Changes(vanilla, Table(("A", Row(("Dispara", "Velha"))), ("Velha", Row(("Dano", 1))))));

        var dependent = Assert.Single(Resolve([removal, citation]));

        Assert.Same(removal, dependent.Change);
        Assert.Contains("que outra mudança passou a citar", dependent.Reason);
    }

    [Fact]
    public void Perder_um_conflito_nao_restaura_a_citacao_do_jogo()
    {
        var vanilla = Table(("A", Row(("Dispara", "Velha"))), ("Velha", Row(("Dano", 1))), ("Outra", Row(("Dano", 1))));
        var loser = Changes(vanilla, Table(("A", Row(("Dispara", ""))), ("Outra", Row(("Dano", 1)))));
        var winner = Assert.Single(Changes(vanilla, Table(("A", Row(("Dispara", "Outra"))), ("Velha", Row(("Dano", 1))), ("Outra", Row(("Dano", 1))))));

        // "A" fica com a versão do outro mod, que não cita a linha tirada.
        Assert.Empty(Resolve([winner, loser.Single(c => c.Kind == ChangeKind.Removed)], loser.Single(c => c.Path.Row == "A")));
    }

    [Fact]
    public void Mudancas_numa_lista_com_elementos_repetidos_andam_juntas()
    {
        var changes = Changes(
            Table(("A", Row(("Json", """[{"Alias":"X","T":1},{"Alias":"X","T":2}]"""), ("Dano", 1)))),
            Table(("A", Row(("Json", """[{"Alias":"X","T":5},{"Alias":"X","T":6},{"Alias":"Y"}]"""), ("Dano", 2)))));
        var off = changes.Single(c => c.Path.Field.ToString() == "Json[Alias=X].T");

        var resolver = new DependencyResolver(Conhecimento.Base.References);
        var dependents = resolver.FindDependents([.. changes.Where(c => c != off)], [off], keepListsWhole: true);

        Assert.Equal(["Json[Alias=X#2].T", "Json[Alias=Y]"], dependents.Select(d => d.Change.Path.Field.ToString()).Order());
        // Num merge, perder a disputa por um dos valores não desfaz os outros.
        Assert.Empty(resolver.FindDependents([.. changes.Where(c => c != off)], [off]));
    }

    [Fact]
    public void Mudanca_sem_ligacao_continua_ligada()
    {
        var changes = Changes(Table(("A", Row(("Dano", 1), ("Nivel", 1)))), Table(("A", Row(("Dano", 2), ("Nivel", 2)))));

        Assert.Empty(Resolve([changes[0]], changes[1]));
    }

    private static IReadOnlyList<Change> Changes(AssetTree vanilla, AssetTree mod) => DiffTables(vanilla, mod).Changes;

    private static IReadOnlyList<Dependent> Resolve(IEnumerable<Change> accepted, params Change[] rejected) =>
        new DependencyResolver(Conhecimento.Base.References).FindDependents([.. accepted], rejected);

    private static string Local(Change change) => change.Path.Local["DataTable / ".Length..];
}

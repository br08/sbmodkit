using SbModKit.Core.Domain;
using SbModKit.Core.Values;
using SbModKit.Diff;
using SbModKit.Edit;
using SbModKit.Merge;
using SbModKit.Tests.Support;
using static SbModKit.Tests.Support.SyntheticTable;

namespace SbModKit.Tests.Merge;

/// <summary>
/// Um teste para cada linha da tabela da §5.1, com tabelas gravadas e relidas de verdade. Todos terminam
/// com a conferência da invariante: o resultado difere do jogo só pelas mudanças aceitas.
/// </summary>
public class ChangeMergerTests
{
    private const string A = "ModA";
    private const string B = "ModB";

    private static readonly (string, Cells)[] Game =
    [
        ("K", new Cells { ["Dano"] = 1.0, ["Nivel"] = 1, ["Json"] = """[{"Alias":"X","T":1},{"Alias":"Y","T":1}]""", ["Paralela"] = new[] { "P" } }),
        ("L", new Cells { ["Dano"] = 1.0 }),
    ];

    [Fact]
    public void Entradas_diferentes_mesclam_sozinhas_na_mesma_linha_ou_em_outra()
    {
        var outcome = Merge(With(("Dano", 2.0)), [.. With(("Nivel", 5))[..1], ("L", new Cells { ["Dano"] = 7.0 })]);

        Assert.Empty(outcome.Conflicts);
        Assert.Equal((3, 0), (outcome.Automatic, outcome.Identical));
        var result = Result(outcome);
        Assert.Equal(["2", "5"], Values(result, "K", "Dano", "Nivel"));
        Assert.Equal(["7"], Values(result, "L", "Dano"));
    }

    [Fact]
    public void A_mesma_mudanca_nos_dois_mods_e_uma_so()
    {
        var outcome = Merge(With(("Dano", 2.0)), With(("Dano", 2.0)));

        Assert.Empty(outcome.Conflicts);
        Assert.Equal([A, B], Assert.Single(outcome.Accepted).Mods);
        Assert.Equal((0, 1), (outcome.Automatic, outcome.Identical));
    }

    [Fact]
    public void Valores_diferentes_na_mesma_entrada_sao_conflito_so_nela()
    {
        var outcome = Merge(With(("Dano", 2.0), ("Nivel", 5)), With(("Dano", 3.0), ("Paralela", new[] { "Q" })));

        var conflict = Assert.Single(outcome.Conflicts);
        Assert.Equal("K / Dano", Local(conflict.Path));
        Assert.Equal("1", conflict.Vanilla?.ToDisplay());
        Assert.Equal([("ModA", "2"), ("ModB", "3")], conflict.Sides.Select(s => (s.Mods.Single(), s.Value!.ToDisplay())));
        Assert.Equal(2, outcome.Automatic);

        Assert.Equal(["2", "5", "[Q]"], Values(Result(outcome, Choice.Of(A)), "K", "Dano", "Nivel", "Paralela"));
        Assert.Equal(["3", "5", "[Q]"], Values(Result(outcome, Choice.Of(B)), "K", "Dano", "Nivel", "Paralela"));
        Assert.Equal(["1", "5", "[Q]"], Values(Result(outcome, Choice.Vanilla), "K", "Dano", "Nivel", "Paralela"));
        Assert.Equal(["2.5", "5", "[Q]"], Values(Result(outcome, Choice.Typed("2,5")), "K", "Dano", "Nivel", "Paralela"));
    }

    [Fact]
    public void Linha_nova_igual_nos_dois_mods_mescla_sozinha()
    {
        (string, Cells) nova = ("Nova", new Cells { ["Dano"] = 4.0 });
        var outcome = Merge([.. Game, nova], [.. Game, nova]);

        Assert.Empty(outcome.Conflicts);
        Assert.Equal([A, B], Assert.Single(outcome.Accepted).Mods);
        Assert.Equal(["K", "L", "Nova"], Result(outcome).Table!.RowNames);
    }

    [Fact]
    public void Linha_nova_diferente_mescla_campo_a_campo_e_so_o_que_diverge_e_conflito()
    {
        var outcome = Merge(
            [.. Game, ("Nova", new Cells { ["Dano"] = 4.0, ["Nivel"] = 1, ["Json"] = """[{"Alias":"X","T":1}]""" })],
            [.. Game, ("Nova", new Cells { ["Dano"] = 4.0, ["Nivel"] = 2, ["Json"] = """[{"Alias":"X","U":9},{"Alias":"Z"}]""" })]);

        var conflict = Assert.Single(outcome.Conflicts);
        Assert.Equal("Nova / Nivel", Local(conflict.Path));
        Assert.False(conflict.CanKeepVanilla);
        Assert.Null(conflict.Vanilla);
        Assert.Contains("a linha é nova", Assert.Throws<EditException>(() => { Result(outcome, Choice.Vanilla); }).Message);

        foreach (var (choice, level) in new[] { (Choice.Of(A), "1"), (Choice.Of(B), "2"), (Choice.Typed("7"), "7") })
        {
            var result = Result(outcome, choice);
            Assert.Equal(["4", level, """[{Alias: "X", T: 1, U: 9}, {Alias: "Z"}]"""], Values(result, "Nova", "Dano", "Nivel", "Json"));
        }
    }

    [Fact]
    public void Valor_simples_que_os_dois_acrescentam_diferente_e_conflito_nele()
    {
        var outcome = Merge(
            With(("Mapa", new[] { ("Novo", 1.0) }), ("Json", """[{"Alias":"X","T":1,"U":1},{"Alias":"Y","T":1}]""")),
            With(("Mapa", new[] { ("Novo", 2.0) }), ("Json", """[{"Alias":"X","T":1,"U":2},{"Alias":"Y","T":1}]""")));

        Assert.Equal(["K / Json[Alias=X].U", "K / Mapa{Novo}"], outcome.Conflicts.Select(c => Local(c.Path)).Order());
        Assert.Empty(outcome.Accepted);
        Assert.Equal(["{Novo → 2}", """[{Alias: "X", T: 1, U: 2}, {Alias: "Y", T: 1}]"""], Values(Result(outcome, Choice.Of(B)), "K", "Mapa", "Json"));
        // Aqui manter o jogo quer dizer ficar sem a entrada.
        Assert.Equal(["{}", """[{Alias: "X", T: 1}, {Alias: "Y", T: 1}]"""], Values(Result(outcome, Choice.Vanilla), "K", "Mapa", "Json"));
    }

    [Fact]
    public void Campo_vazio_numa_linha_nova_e_conflito_com_sugestao()
    {
        var outcome = Merge([.. Game, ("Nova", new Cells { ["Dano"] = 4.0 })], [.. Game, ("Nova", new Cells { ["Dano"] = 4.0, ["Nome"] = "Efeito" })]);

        var conflict = Assert.Single(outcome.Conflicts);
        Assert.Equal("Nova / Nome", Local(conflict.Path));
        Assert.Equal([B], conflict.Suggestion?.Mods);
    }

    [Fact]
    public void Remover_a_linha_e_mudar_um_campo_dela_e_conflito()
    {
        var outcome = Merge(Game[1..], With(("Dano", 2.0), ("Nivel", 5)));

        var conflict = Assert.Single(outcome.Conflicts);
        Assert.Equal("K", Local(conflict.Path));
        Assert.Empty(outcome.Accepted);
        // A linha que falta quase sempre é tabela velha, então a sugestão é quem mexeu nela de propósito.
        Assert.True(conflict.IsSuspect);
        Assert.Equal([B], conflict.Suggestion?.Mods);
        Assert.True(conflict.Suggestion?.IsPartial);

        Assert.Equal(["L"], Result(outcome, Choice.Of(A)).Table!.RowNames);
        Assert.Equal(["2", "5"], Values(Result(outcome, Choice.Of(B)), "K", "Dano", "Nivel"));
        Assert.Equal(["1", "1"], Values(Result(outcome, Choice.Vanilla), "K", "Dano", "Nivel"));
    }

    [Fact]
    public void Remover_a_mesma_linha_nos_dois_mescla_sozinho()
    {
        var outcome = Merge(Game[1..], Game[1..]);

        Assert.Empty(outcome.Conflicts);
        Assert.Equal(["L"], Result(outcome).Table!.RowNames);
    }

    [Fact]
    public void Elementos_diferentes_do_mesmo_array_com_chave_mesclam_sozinhos()
    {
        (string, Cells)[] Parts(params Cells[] parts) => [("K", new Cells { ["Partes"] = parts })];
        Cells X(double value) => new() { ["Alias"] = "X", ["Valor"] = value };
        Cells Y(double value) => new() { ["Alias"] = "Y", ["Valor"] = value };
        var game = Parts(X(1), Y(1));

        var outcome = Merge(game, Parts(X(2), Y(1)), Parts(X(1), Y(3), new Cells { ["Alias"] = "Z" }));

        Assert.Empty(outcome.Conflicts);
        Assert.Equal(["[{Alias: X, Valor: 2}, {Alias: Y, Valor: 3}, {Alias: Z}]"], Values(Result(game, outcome), "K", "Partes"));
    }

    [Fact]
    public void Array_sem_chave_mudado_pelos_dois_e_conflito_no_array_inteiro()
    {
        var outcome = Merge(With(("Paralela", new[] { "P", "Q" })), With(("Paralela", new[] { "P", "R" })));

        var conflict = Assert.Single(outcome.Conflicts);
        Assert.Equal("K / Paralela", Local(conflict.Path));
        Assert.Equal(["[P, R]"], Values(Result(outcome, Choice.Of(B)), "K", "Paralela"));
    }

    [Fact]
    public void Caminhos_diferentes_do_mesmo_json_mesclam_sozinhos()
    {
        var outcome = Merge(
            With(("Json", """[{"Alias":"X","T":2},{"Alias":"Y","T":1}]""")),
            With(("Json", """[{"Alias":"X","T":1,"U":3},{"Alias":"Y","T":5},{"Alias":"Z"}]""")));

        Assert.Empty(outcome.Conflicts);
        Assert.Equal("""[{"Alias":"X","T":2,"U":3},{"Alias":"Y","T":5},{"Alias":"Z"}]""", ((JsonCellNode)Result(outcome).Table!["K"]!["Json"]!).Raw);
    }

    [Fact]
    public void O_mesmo_binario_em_dois_mods_e_conflito_so_se_o_conteudo_for_outro()
    {
        ModChanges Replaces(string mod, string? content) => new(mod, [new Change
        {
            Path = new EntryPath("/Game/Art/Textura"), Kind = ChangeKind.Modified, Value = content is null ? null : new ScalarNode(ScalarType.Bytes, content),
        }]);
        var merger = new ChangeMerger(new AssetDiffer(Trees.Rules));

        Assert.Equal(1, merger.Merge([Replaces(A, "aa"), Replaces(B, "aa")]).Identical);
        // Sem saber o conteúdo, não dá para dizer que é igual; mas um mod sozinho não disputa com ninguém.
        Assert.Single(merger.Merge([Replaces(A, null), Replaces(B, null)]).Conflicts);
        Assert.Equal(1, merger.Merge([Replaces(A, null), new ModChanges(B, [])]).Automatic);

        var conflict = Assert.Single(merger.Merge([Replaces(A, "aa"), Replaces(B, "bb"), Replaces("ModC", "bb")]).Conflicts);
        Assert.Equal("/Game/Art/Textura", conflict.Path.ToString());
        Assert.Equal([[A], [B, "ModC"]], conflict.Sides.Select(s => s.Mods));
        var resolved = MergeResolver.Resolve(new MergeOutcome([], [conflict]), new Dictionary<string, Choice> { [conflict.Id] = Choice.Of("modc") });
        Assert.Equal([B, "ModC"], Assert.Single(resolved.Accepted).Mods);
    }

    [Fact]
    public void Trocar_a_tabela_inteira_e_conflito_com_quem_muda_um_valor_dela()
    {
        var whole = new ModChanges(A, [new Change { Path = new EntryPath(Trees.Asset), Kind = ChangeKind.Modified, Value = new ScalarNode(ScalarType.Bytes, "aa") }]);
        var outcome = new ChangeMerger(new AssetDiffer(Trees.Rules)).Merge([whole, new ModChanges(B, Compare(Read(Game), Read(With(("Dano", 2.0)))))]);

        Assert.Equal(Trees.Asset, Assert.Single(outcome.Conflicts).Path.ToString());
        Assert.Empty(outcome.Accepted);
    }

    [Fact]
    public void Remover_um_elemento_e_mexer_nele_e_conflito_no_elemento()
    {
        var outcome = Merge(With(("Json", """[{"Alias":"Y","T":1}]""")), With(("Json", """[{"Alias":"X","T":2},{"Alias":"Y","T":3}]""")));

        Assert.Equal("K / Json[Alias=X]", Local(Assert.Single(outcome.Conflicts).Path));
        Assert.Equal(1, outcome.Automatic);
        Assert.Equal(["""[{Alias: "Y", T: 3}]"""], Values(Result(outcome, Choice.Of(A)), "K", "Json"));
        Assert.Equal(["""[{Alias: "X", T: 2}, {Alias: "Y", T: 3}]"""], Values(Result(outcome, Choice.Of(B)), "K", "Json"));
    }

    [Fact]
    public void Quem_se_entende_fica_do_mesmo_lado_contra_quem_troca_tudo()
    {
        var outcome = new ChangeMerger(new AssetDiffer(Trees.Rules)).Merge(
        [
            new ModChanges(A, Compare(Read(Game), Read(Game[1..]))),
            new ModChanges(B, Compare(Read(Game), Read(With(("Dano", 2.0))))),
            new ModChanges("ModC", Compare(Read(Game), Read(With(("Nivel", 5))))),
        ]);

        var conflict = Assert.Single(outcome.Conflicts);
        Assert.Equal([[A], [B, "ModC"]], conflict.Sides.Select(s => s.Mods));
        Assert.Equal(["2", "5"], Values(Result(outcome, Choice.Of("ModC")), "K", "Dano", "Nivel"));
    }

    [Fact]
    public void Elemento_repetido_que_um_tira_e_o_outro_muda_e_conflito_na_lista()
    {
        (string, Cells)[] Json(string json) => [("K", new Cells { ["Json"] = json })];
        var game = Json("""[{"Alias":"X","T":1},{"Alias":"X","T":2},{"Alias":"Y"}]""");

        // A tira o primeiro X; B mexe no segundo e, à parte, no Y.
        var outcome = Merge(game, Json("""[{"Alias":"X","T":2},{"Alias":"Y"}]"""), Json("""[{"Alias":"X","T":1},{"Alias":"X","T":9},{"Alias":"Y","T":7}]"""));

        Assert.Equal("K / Json", Local(Assert.Single(outcome.Conflicts).Path));
        Assert.Equal(1, outcome.Automatic);
        Assert.Equal(["""[{Alias: "X", T: 2}, {Alias: "Y", T: 7}]"""], Values(Result(game, outcome, Choice.Of(A)), "K", "Json"));
        Assert.Equal(["""[{Alias: "X", T: 1}, {Alias: "X", T: 9}, {Alias: "Y", T: 7}]"""], Values(Result(game, outcome, Choice.Of(B)), "K", "Json"));
    }

    [Fact]
    public void Elemento_repetido_que_os_dois_acrescentam_e_conflito_so_no_valor()
    {
        (string, Cells)[] Json(string json) => [("K", new Cells { ["Json"] = json })];

        var outcome = Merge(
            Json("""[{"Alias":"X","T":1}]"""),
            Json("""[{"Alias":"X","T":9},{"Alias":"X","T":2}]"""),
            Json("""[{"Alias":"X","T":9},{"Alias":"X","T":6}]"""));

        Assert.Equal("K / Json[Alias=X#2].T", Local(Assert.Single(outcome.Conflicts).Path));
        Assert.Equal(1, outcome.Identical);
        Assert.Equal(["""[{Alias: "X", T: 9}, {Alias: "X", T: 6}]"""], Values(Result(Json("""[{"Alias":"X","T":1}]"""), outcome, Choice.Of(B)), "K", "Json"));
    }

    [Fact]
    public void Falta_de_decisao_e_mod_de_fora_sao_recusados()
    {
        var outcome = Merge(With(("Dano", 2.0)), With(("Dano", 3.0)));

        Assert.Contains("Falta decidir", Assert.Throws<EditException>(() => { MergeResolver.Resolve(outcome, new Dictionary<string, Choice>()); }).Message);
        Assert.Contains("não é um dos mods", Assert.Throws<EditException>(() => { Result(outcome, Choice.Of("Outro")); }).Message);
    }

    /// <summary>
    /// Jogo e mods sorteados, com decisões sorteadas. O que só um mod muda tem de entrar, e o resultado
    /// não pode ter nada além do aceito.
    /// </summary>
    [Fact]
    public void Qualquer_merge_respeita_a_invariante()
    {
        var random = new Random(51);
        var conflicts = 0;
        for (var round = 0; round < 300; round++)
        {
            var game = SyntheticTable.Random(random);
            var mods = Enumerable.Range(0, 2 + random.Next(2)).Select(i => new ModChanges($"Mod{i}", Compare(Read(game), Read(SyntheticTable.Random(random))))).ToList();
            var outcome = new ChangeMerger(new AssetDiffer(Trees.Rules)).Merge(mods);
            conflicts += outcome.Conflicts.Count;

            var choices = outcome.Conflicts.ToDictionary(c => c.Id, c =>
            {
                var side = random.Next(c.Sides.Count + (c.CanKeepVanilla ? 1 : 0));
                return side == c.Sides.Count ? Choice.Vanilla : Choice.Of(c.Sides[side].Mods[0]);
            });
            Finish(game, MergeResolver.Resolve(outcome, choices));
        }
        Assert.True(conflicts > 500, $"Só {conflicts} conflitos: o sorteio não está exercitando o merge.");
    }

    private static (string, Cells)[] With(params (string Column, object Value)[] changes)
    {
        var cells = new Cells();
        foreach (var (column, value) in Game[0].Item2) cells[column] = value;
        foreach (var (column, value) in changes) cells[column] = value;
        return [("K", cells), Game[1]];
    }

    private static MergeOutcome Merge((string, Cells)[] a, (string, Cells)[] b) => Merge(Game, a, b);

    private static MergeOutcome Merge((string, Cells)[] game, (string, Cells)[] a, (string, Cells)[] b) =>
        new ChangeMerger(new AssetDiffer(Trees.Rules)).Merge([new ModChanges(A, Compare(Read(game), Read(a))), new ModChanges(B, Compare(Read(game), Read(b)))]);

    private static AssetTree Result(MergeOutcome outcome, Choice? choice = null) => Result(Game, outcome, choice);

    /// <summary>Resolve todos os conflitos com a mesma escolha, grava a tabela e a lê de novo.</summary>
    private static AssetTree Result((string, Cells)[] game, MergeOutcome outcome, Choice? choice = null) =>
        Finish(game, MergeResolver.Resolve(outcome, outcome.Conflicts.ToDictionary(c => c.Id, _ => choice ?? throw new InvalidOperationException("Há conflitos."))));

    private static AssetTree Finish((string, Cells)[] game, ResolvedMerge resolved)
    {
        var vanilla = Read(game);
        var accepted = CustomValues.Apply(new AssetDiffer(Trees.Rules), Trees.Asset, vanilla.Table!, [.. resolved.Accepted.Select(a => a.Change)], resolved.Custom);
        var result = Apply(game, accepted);
        Assert.Empty(ChangeCheck.FindProblems(accepted, vanilla, result, Trees.DiffTables));
        return result;
    }

    private static IEnumerable<string?> Values(AssetTree tree, string row, params string[] columns) => columns.Select(c => tree.Table![row]![c]?.ToDisplay(500));

    private static string Local(EntryPath path) => path.Local["DataTable / ".Length..];
}

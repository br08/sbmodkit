using SbModKit.Core.Domain;
using SbModKit.Core.Values;
using SbModKit.Edit;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using static SbModKit.Tests.Support.SyntheticTable;

namespace SbModKit.Tests.Edit;

public class TablePatcherTests
{
    [Fact]
    public void Tabela_de_teste_e_gravada_e_lida_sem_perder_nada()
    {
        var tree = Read(("A", Full()), ("Vazia", []));

        Assert.Null(tree.OpaqueReason);
        Assert.Equal(
            """{Nome: P_Eve_1, Json: [{Alias: "X"}], Texto: "olá", Dano: 1.5, Nivel: 3, Ativo: True, Tipo: Tipo_Corte, Efeitos: [E1, E2], Textos: ["um", ""], Direcao: (X=1, Y=2, Z=3), Mapa: {K → 2}, Partes: [{Alias: P, Valor: 4}]}""",
            tree.Table!["A"]!.ToDisplay(1000));
        Assert.Equal("{}", tree.Table["Vazia"]!.ToDisplay());
    }

    /// <summary>Cada tipo de coluna, de zerado para preenchido e de volta.</summary>
    [Fact]
    public void Todo_tipo_de_valor_e_copiado_de_um_asset_para_o_outro()
    {
        foreach (var column in Full().Keys)
        {
            (string, Cells)[] with = [("A", new Cells { [column] = Full()[column] })], without = [("A", [])];
            AssertReproduces(without, with);
            AssertReproduces(with, without);
        }
    }

    [Fact]
    public void Linha_nova_entra_no_lugar_que_tem_no_mod_e_traz_os_nomes_que_faltam()
    {
        (string, Cells)[] vanilla = [("A", []), ("B", [])];
        var mod = Read(("A", []), ("Nova_Linha", Full()), ("B", []), ("Ultima", []));
        var table = Create(vanilla);
        Assert.DoesNotContain("Nova_Linha", Names(table));

        TablePatcher.Apply(table.Asset, Compare(Read(vanilla), mod));

        Assert.Contains("Nova_Linha", Names(table));
        Assert.Contains("E1", Names(table));
        var result = SaveAndRead(table);
        Assert.Equal(["A", "Nova_Linha", "B", "Ultima"], result.Table!.RowNames);
        Assert.Empty(Compare(mod, result));
    }

    [Fact]
    public void So_a_celula_json_mudada_e_escrita_de_novo_e_mantem_o_estilo()
    {
        // Espaços estranhos de propósito: o que não mudou tem de sair igual.
        const string untouched = """[ {"Alias" : "X" ,"T":1.0} ]""";
        (string, Cells)[] vanilla = [("A", new Cells { ["Json"] = """[ {"Alias": "A", "T": 1}, {"Alias": "B"} ]""", ["Texto"] = untouched })];
        (string, Cells)[] mod = [("A", new Cells { ["Json"] = """[{"T":2,"Alias":"A"},{"Alias":"B"},{"Alias":"C"}]""", ["Texto"] = untouched })];

        var row = Apply(vanilla, Compare(Read(vanilla), Read(mod))).Table!["A"]!;

        Assert.Equal("""[ {"Alias": "A", "T": 2}, {"Alias": "B"}, {"Alias":"C"} ]""", ((JsonCellNode)row["Json"]!).Raw);
        Assert.Equal(untouched, ((JsonCellNode)row["Texto"]!).Raw);
    }

    [Fact]
    public void Celula_que_fica_vazia_e_gravada_como_o_jogo_grava()
    {
        (string, Cells)[] vanilla = [("A", new Cells { ["Json"] = """[{"Alias":"A"}]""", ["Efeitos"] = new[] { "E" } })];
        var table = Create(vanilla);

        TablePatcher.Apply(table.Asset, Compare(Read(vanilla), Read(("A", []))));

        var row = ((DataTableExport)table.Asset.Exports[0]).Table.Data[0];
        Assert.True(row["Json"] is StrPropertyData { Value: null, IsZero: true });
        Assert.True(row["Efeitos"] is ArrayPropertyData { Value: [], IsZero: true });
    }

    [Fact]
    public void Elementos_novos_de_dois_mods_ficam_juntos_por_mod()
    {
        (string, Cells)[] vanilla = [("A", new Cells { ["Json"] = """[{"Alias":"V1"},{"Alias":"V2"}]""" })];
        var a = Compare(Read(vanilla), Read(("A", new Cells { ["Json"] = """[{"Alias":"V1"},{"Alias":"A1"},{"Alias":"A2"},{"Alias":"V2"}]""" })));
        var b = Compare(Read(vanilla), Read(("A", new Cells { ["Json"] = """[{"Alias":"B0"},{"Alias":"V1"},{"Alias":"B1"},{"Alias":"V2"},{"Alias":"B2"}]""" })));

        Assert.Equal("""[{"Alias":"B0"},{"Alias":"V1"},{"Alias":"A1"},{"Alias":"A2"},{"Alias":"B1"},{"Alias":"V2"},{"Alias":"B2"}]""", Json(Apply(vanilla, [.. a, .. b])));
    }

    [Fact]
    public void Reordenar_e_tirar_elementos_ao_mesmo_tempo()
    {
        (string, Cells)[] vanilla = [("A", new Cells { ["Json"] = """[{"Alias":"1"},{"Alias":"2"},{"Alias":"3"},{"Alias":"4"}]""" })];
        var a = Compare(Read(vanilla), Read(("A", new Cells { ["Json"] = """[{"Alias":"4"},{"Alias":"3"},{"Alias":"1"}]""" })));
        Assert.Equal(2, a.Count);

        // Com tudo ligado, o resultado é o do mod; sem a remoção, o 2 continua no segundo lugar.
        Assert.Equal("""[{"Alias":"4"},{"Alias":"3"},{"Alias":"1"}]""", Json(Apply(vanilla, a)));
        Assert.Equal("""[{"Alias":"4"},{"Alias":"2"},{"Alias":"3"},{"Alias":"1"}]""", Json(Apply(vanilla, a.Where(c => c.Kind == ChangeKind.Modified))));
    }

    [Fact]
    public void De_linhas_com_o_mesmo_nome_so_a_ultima_muda()
    {
        (string, Cells)[] vanilla = [("A", new Cells { ["Nivel"] = 1 }), ("a", new Cells { ["Nivel"] = 2 })];
        var table = Create(vanilla);

        TablePatcher.Apply(table.Asset, Compare(Read(vanilla), Read(("A", new Cells { ["Nivel"] = 9 }))));

        Assert.Equal([1, 9], ((DataTableExport)table.Asset.Exports[0]).Table.Data.Select(r => ((IntPropertyData)r["Nivel"]).Value));
    }

    [Fact]
    public void Mudanca_em_algo_que_a_tabela_nao_tem_e_erro()
    {
        var changes = Compare(Read(("A", new Cells { ["Json"] = """[{"Alias":"X","T":1}]""" })), Read(("A", new Cells { ["Json"] = """[{"Alias":"X","T":2}]""" })));

        Assert.Contains("Json[Alias=X].T não existe", Assert.Throws<InvalidOperationException>(() => TablePatcher.Apply(Create(("A", [])).Asset, changes)).Message);
        Assert.Contains("não existe", Assert.Throws<InvalidOperationException>(() => TablePatcher.Apply(Create(("B", [])).Asset, changes)).Message);
    }

    /// <summary>
    /// Versões sorteadas da mesma tabela. Aplicar tudo reproduz o mod; aplicar uma parte deixa
    /// exatamente essa parte diferente do jogo.
    /// </summary>
    [Fact]
    public void Qualquer_subconjunto_de_mudancas_e_aplicado_sem_faltar_nem_sobrar()
    {
        var random = new Random(20251214);
        for (var round = 0; round < 300; round++)
        {
            (string, Cells)[] vanilla = RandomRows(random), mod = RandomRows(random);
            AssertReproduces(vanilla, mod);

            var original = Read(vanilla);
            var changes = Compare(original, Read(mod));
            var lists = RepeatedElements.ListsOf(changes);
            var accepted = changes.GroupBy(c => (object?)lists.GetValueOrDefault(c) ?? c).Where(_ => random.Next(2) == 0).SelectMany(g => g).ToList();
            Assert.Empty(ChangeCheck.FindProblems(accepted, Compare(original, Apply(vanilla, accepted))));
        }
    }

    private static Cells Full() => new()
    {
        ["Nome"] = "P_Eve_1", ["Json"] = """[{"Alias":"X"}]""", ["Texto"] = "olá", ["Dano"] = 1.5, ["Nivel"] = 3, ["Ativo"] = true, ["Tipo"] = "Tipo_Corte",
        ["Efeitos"] = new[] { "E1", "E2" }, ["Textos"] = new[] { "um", "" }, ["Direcao"] = (1.0, 2.0, 3.0), ["Mapa"] = new[] { ("K", 2.0) },
        ["Partes"] = new[] { new Cells { ["Alias"] = "P", ["Valor"] = 4.0 } },
    };

    private static string Json(AssetTree tree) => ((JsonCellNode)tree.Table!["A"]!["Json"]!).Raw;

    private static IEnumerable<string> Names(LoadedAsset table) => table.Asset.GetNameMapIndexList().Select(n => n.Value);

    private static void AssertReproduces((string, Cells)[] vanilla, (string, Cells)[] mod)
    {
        var wanted = Read(mod);
        var result = Apply(vanilla, Compare(Read(vanilla), wanted));
        Assert.Empty(Compare(wanted, result).Select(c => $"{c.Path}: {Trees.Describe(c)}"));
    }

    private static (string, Cells)[] RandomRows(Random random) =>
        [.. new[] { "A", "B", "C", "D" }.Where(_ => random.Next(4) > 0).Select(row => (row, RandomCells(random)))];

    private static Cells RandomCells(Random random)
    {
        string[] names = ["A", "B", "C", "D", "E"];
        var cells = new Cells();
        Maybe("Nome", () => Name());
        Maybe("Json", () => "[" + string.Join(", ", Enumerable.Range(0, random.Next(5)).Select(_ => $$"""{"Alias":"{{Name()}}"{{(random.Next(2) == 0 ? $", \"T\":{random.Next(3)}" : "")}}}""")) + "]");
        Maybe("Texto", () => $$"""{"a":{{random.Next(3)}}, "b":[{"Alias":"{{Name()}}"}]}""");
        Maybe("Dano", () => random.Next(3) * 0.5);
        Maybe("Nivel", () => random.Next(3));
        Maybe("Efeitos", () => Shuffled(random.Next(5)));
        Maybe("Paralela", () => Enumerable.Range(0, random.Next(3)).Select(_ => Name()).ToArray());
        Maybe("Mapa", () => Shuffled(random.Next(4)).Select(k => (k, (double)random.Next(3))).ToArray());
        Maybe("Partes", () => Enumerable.Range(0, random.Next(4)).Select(_ => new Cells { ["Alias"] = Name(), ["Valor"] = (double)random.Next(3), ["Json"] = $$"""[{"Alias":"{{Name()}}"}]""" }).ToArray());
        return cells;

        string Name() => names[random.Next(names.Length)];

        string[] Shuffled(int count)
        {
            var copy = names.ToArray();
            random.Shuffle(copy);
            return copy[..count];
        }

        void Maybe(string column, Func<object> value)
        {
            if (random.Next(3) > 0) cells[column] = value();
        }
    }
}

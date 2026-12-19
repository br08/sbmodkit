using System.Text.Json;
using SbModKit.Core.Domain;
using SbModKit.Core.Values;
using SbModKit.Diff;
using SbModKit.Edit;
using SbModKit.Tests.Support;
using SbModKit.Workspace;

namespace SbModKit.Tests.Workspace;

/// <summary>Células em que o autor do mod fechou a lista antes da hora, em tabelas gravadas e lidas de verdade.</summary>
public class FixedCellTests
{
    private const string Split = """[{"Alias":"A"}],[{"Alias":"B", "T":-10}]""";
    private const string Joined = """[{"Alias":"A"}, {"Alias":"B", "T":-10}]""";

    private static readonly (string Row, Cells Cells)[] Game = [("Golpe", new Cells { ["Json"] = """[{"Alias":"A"}]""", ["Dano"] = 1.0 })];

    [Fact]
    public void A_celula_e_consertada_e_comparada_elemento_a_elemento()
    {
        var diff = Compare(Game, ("Golpe", new Cells { ["Json"] = Split, ["Dano"] = 2.0 }));

        Assert.Equal(["~ Dano: 1 → 2", """+ Json[Alias=B]: {Alias: "B", T: -10}"""], diff.Changes.Select(Trees.Describe).Order(StringComparer.Ordinal).Reverse());
        Assert.Empty(diff.Warnings);
        var cell = Assert.Single(diff.FixedCells);
        Assert.Equal("DataTable / Golpe / Json", cell.Path.Local);
        Assert.Equal((Split, Joined), (cell.Original, cell.Text));
        Assert.Equal(Joined, Cell(SyntheticTable.Apply(Game, diff.Changes), "Golpe"));
    }

    [Fact]
    public void Sem_o_conserto_a_celula_vai_como_esta_no_mod()
    {
        var diff = Compare(Game, ("Golpe", new Cells { ["Json"] = Split, ["Dano"] = 2.0 })).WithBrokenCells();

        Assert.Empty(diff.FixedCells);
        Assert.Contains("O jogo a descarta inteira", Assert.Single(diff.Warnings));
        Assert.Equal(["Dano", "Json"], diff.Changes.Select(c => c.Path.Field.ToString()).Order());
        var result = SyntheticTable.Apply(Game, diff.Changes);
        Assert.Equal(Split, Cell(result, "Golpe"));
        // A conferência do pacote compara o que foi pedido com o que saiu.
        Assert.Empty(ChangeCheck.FindProblems(diff.Changes, SyntheticTable.Read(Game), result, (a, b) => Trees.DiffTables(a, b)));
    }

    [Fact]
    public void Numa_linha_nova_o_conserto_vale_para_a_linha_inteira()
    {
        (string, Cells)[] mod = [Game[0], ("Nova", new Cells { ["Nome"] = "X", ["Json"] = Split, ["Texto"] = """[{"Alias":"C"}], {"Alias":"D"}]""" })];
        var diff = Compare(Game, mod);

        Assert.Equal(["DataTable / Nova"], diff.Changes.Select(c => c.Path.Local));
        Assert.Equal(["DataTable / Nova / Json", "DataTable / Nova / Texto"], diff.FixedCells.Select(f => f.Path.Local));
        var result = SyntheticTable.Apply(Game, diff.Changes);
        Assert.Equal(Joined, Cell(result, "Nova"));
        Assert.Equal("""[{"Alias":"C"}, {"Alias":"D"}]""", Cell(result, "Nova", "Texto"));

        var broken = diff.WithBrokenCells();
        Assert.Equal(["DataTable / Nova"], broken.Changes.Select(c => c.Path.Local));
        Assert.Equal(2, broken.Warnings.Count);
        result = SyntheticTable.Apply(Game, broken.Changes);
        Assert.Equal(Split, Cell(result, "Nova"));
        Assert.Equal("""[{"Alias":"C"}], {"Alias":"D"}]""", Cell(result, "Nova", "Texto"));
        Assert.Equal("X", ((ScalarNode)result.Table!["Nova"]!["Nome"]!).Text);
    }

    [Fact]
    public void Uma_celula_que_o_jogo_traz_com_o_mesmo_texto_nao_e_defeito_do_mod()
    {
        var diff = Compare([("Golpe", new Cells { ["Json"] = Split })], ("Golpe", new Cells { ["Json"] = Split, ["Dano"] = 2.0 }));

        Assert.Empty(diff.FixedCells);
        Assert.Equal(["Dano"], diff.Changes.Select(c => c.Path.Field.ToString()));
    }

    [Fact]
    public void Consertada_a_celula_pode_ficar_igual_a_do_jogo()
    {
        var diff = Compare([("Golpe", new Cells { ["Json"] = Joined })], ("Golpe", new Cells { ["Json"] = Split }));

        Assert.Empty(diff.Changes);
        Assert.Single(diff.FixedCells);
        Assert.Equal([Split], diff.WithBrokenCells().Changes.Select(c => ((ScalarNode)c.Value!).Text));
    }

    [Fact]
    public void Outro_defeito_continua_so_com_o_aviso()
    {
        var diff = Compare(Game, ("Golpe", new Cells { ["Json"] = """[{"Alias":"A"}""" }));

        Assert.Empty(diff.FixedCells);
        Assert.Contains("malformado", Assert.Single(diff.Warnings));
    }

    [Fact]
    public void O_cache_guarda_as_celulas_consertadas_e_como_elas_eram()
    {
        var diff = new ModDiff
        {
            ModId = "Mod_P", Fingerprint = "f", BuildId = "b",
            Assets = [Compare(Game, Game[0], ("Golpe", new Cells { ["Json"] = Split }), ("Nova", new Cells { ["Json"] = Split }))],
        };

        var read = JsonSerializer.Deserialize<ModDiff>(JsonSerializer.Serialize(diff))!;

        Assert.Equal(diff.FixedCells.Select(f => (f.Path, f.Original, f.Text, f.AsIs.Path, f.AsIs.Value!.ToDisplay())), read.FixedCells.Select(f => (f.Path, f.Original, f.Text, f.AsIs.Path, f.AsIs.Value!.ToDisplay())));
        Assert.Equal(diff.WithBrokenCells().Changes.Select(Trees.Describe), read.WithBrokenCells().Changes.Select(Trees.Describe));
    }

    private static AssetDiff Compare((string, Cells)[] game, params (string, Cells)[] mod) =>
        ModDiffer.Compare(new AssetDiffer(Trees.Rules), Trees.Asset, SyntheticTable.Create(game), SyntheticTable.Create(mod));

    private static string Cell(SbModKit.Core.Values.AssetTree table, string row, string column = "Json") => table.Table![row]![column] switch
    {
        JsonCellNode json => json.Raw,
        ScalarNode text => text.Text,
        _ => "",
    };
}

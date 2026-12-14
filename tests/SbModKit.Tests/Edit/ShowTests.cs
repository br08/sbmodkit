using SbModKit.Core.Domain;
using SbModKit.Core.Values;
using SbModKit.Diff;
using SbModKit.Edit;
using SbModKit.Merge;
using SbModKit.Tests.Support;
using static SbModKit.Tests.Support.SyntheticShow;

namespace SbModKit.Tests.Edit;

/// <summary>Diff, edição e merge de assets que não são tabelas, objeto a objeto e propriedade a propriedade (F6).</summary>
public class ShowTests
{
    private static readonly ShowKey[] Game = [new(TimeScale: 0.5f, Tag: "Inicio", Plays: "Som_A"), new(TimeScale: 0.2f)];

    [Fact]
    public void Show_e_lido_objeto_a_objeto()
    {
        var show = Read(Game);

        Assert.Null(show.OpaqueReason);
        Assert.Equal("SBShowData", show.ClassName);
        Assert.Equal(["Teste", "Teste.SBShowTimeScaleKey_0", "Teste.SBShowTimeScaleKey_1"], show.Objects!.Nodes.Select(n => n.Path));
        Assert.Equal("{TimeScale: 0.5, Tag: Inicio, Plays: Som_A}", show.Objects.Nodes[1].Properties.ToDisplay());
    }

    [Fact]
    public void Diff_aponta_a_propriedade_do_objeto_inclusive_a_que_estava_ausente()
    {
        var diff = Compare(Read(Game), Read(Game[0] with { Enable = false }, Game[1] with { TimeScale = 1 }));

        Assert.Equal(AssetDiffKind.Values, diff.Kind);
        Assert.Equal(
            ["Teste / SBShowTimeScaleKey_0 / bEnable: (padrão da classe) → False", "Teste / SBShowTimeScaleKey_1 / TimeScale: 0.2 → 1"],
            diff.Changes.Select(c => $"{ChangeText.Address(c.Path)}: {ChangeText.Values(c)}"));
        Assert.All(diff.Changes, c => Assert.Equal("SBShowTimeScaleKey", c.Path.Scope));
    }

    [Fact]
    public void Aplicar_as_mudancas_reproduz_o_show_do_mod()
    {
        ShowKey[][] mods =
        [
            [Game[0] with { Enable = false }, Game[1] with { TimeScale = 1, Tag = "Nome_Novo_3" }],
            [Game[0] with { TimeScale = null, Tag = null }, Game[1] with { Plays = "Som_A" }],
            [Game[1], Game[0]],
        ];
        foreach (var mod in mods)
        {
            var changes = Compare(Read(Game), Read(mod)).Changes;
            var result = Apply(Game, changes);

            Assert.Empty(Compare(Read(mod), result).Changes.Select(c => c.ToString()));
            Assert.Empty(ChangeCheck.FindProblems(changes, Read(Game), result, Compare));
        }
    }

    [Fact]
    public void Arquivo_que_nao_da_para_refazer_com_seguranca_conta_como_inteiro()
    {
        Assert.Contains("acrescenta Teste.SBShowTimeScaleKey_2", Whole([.. Game, new()]));
        Assert.Contains("tira Teste.SBShowTimeScaleKey_1", Whole(Game[0]));
        Assert.Contains("passa a usar Som_B", Whole(Game[0], Game[1] with { Plays = "Som_B" }));
        Assert.Contains("SBShowTimeScaleKey_1 tem dados que não sei comparar", Whole(Game[0], Game[1] with { Extra = 1 }));

        static string Whole(params ShowKey[] mod)
        {
            var diff = Compare(Read(Game), Read(mod));
            Assert.Equal(AssetDiffKind.Replaced, diff.Kind);
            Assert.Null(Assert.Single(diff.Changes).Path.Export);
            return Assert.Single(diff.Warnings);
        }
    }

    [Fact]
    public void Dois_mods_no_mesmo_show_so_disputam_a_mesma_propriedade()
    {
        var a = Compare(Read(Game), Read(Game[0] with { Enable = false }, Game[1] with { TimeScale = 1 })).Changes;
        var b = Compare(Read(Game), Read(Game[0] with { Tag = "Outra" }, Game[1] with { TimeScale = 0.8f })).Changes;

        var outcome = new ChangeMerger(new AssetDiffer(Trees.Rules)).Merge([new ModChanges("A", a), new ModChanges("B", b)]);

        var conflict = Assert.Single(outcome.Conflicts);
        Assert.Equal("Teste / SBShowTimeScaleKey_1 / TimeScale", ChangeText.Address(conflict.Path));
        Assert.Equal(2, outcome.Automatic);
        var resolved = MergeResolver.Resolve(outcome, new Dictionary<string, Choice> { [conflict.Id] = Choice.Of("B") });
        var result = Apply(Game, [.. resolved.Accepted.Select(c => c.Change)]);
        Assert.Equal("{TimeScale: 0.5, Tag: Outra, Plays: Som_A}", result.Objects!.Nodes[1].Properties.ToDisplay());
        Assert.Equal("False", result.Objects.Nodes[1].Properties["bEnable"]!.ToDisplay());
        Assert.Equal("{TimeScale: 0.8}", result.Objects.Nodes[2].Properties.ToDisplay());
    }

    [Fact]
    public void Valor_digitado_vale_para_objeto_tambem()
    {
        var mod = Compare(Read(Game), Read(Game[0] with { Enable = false }, Game[1])).Changes;
        CustomValue Typed(string key, string field, string text) => new(new EntryPath(Asset, $"Teste.SBShowTimeScaleKey_{key}", null, ValuePath.Parse(field)), text);

        var accepted = CustomValues.Apply(new AssetDiffer(Trees.Rules), Asset, Read(Game), mod, [Typed("1", "TimeScale", "0,75"), Typed("0", "bEnable", "sim")]);

        Assert.Equal(["~ bEnable: (padrão da classe) → True", "~ TimeScale: 0.2 → 0.75"], accepted.Select(Trees.Describe).Order().Reverse());
        Assert.Empty(ChangeCheck.FindProblems(accepted, Read(Game), Apply(Game, accepted), Compare));
        Assert.Contains("não tem o objeto", Assert.Throws<EditException>(() => { CustomValues.Apply(new AssetDiffer(Trees.Rules), Asset, Read(Game), [], [Typed("9", "TimeScale", "1")]); }).Message);
        Assert.Contains("não tem a coluna \"bEnable\"", Assert.Throws<EditException>(() => { CustomValues.Apply(new AssetDiffer(Trees.Rules), Asset, Read(Game), [], [Typed("1", "bEnable", "não")]); }).Message);
    }
}

using SbModKit.Core.Domain;
using SbModKit.Core.Values;
using SbModKit.Diff;
using SbModKit.Tests.Support;

namespace SbModKit.Tests.Diff;

public class ThemeFinderTests
{
    [Fact]
    public void Linhas_de_outro_assunto_num_mod_com_tema_claro_sao_apontadas()
    {
        var outliers = ThemeFinder.FindOutliers(Diff([.. Rows("P_Eve_Golpe_", 40), "M_Scarlet_Fase1", "M_Scarlet_Fase2"]));

        Assert.Equal(["M_Scarlet_Fase1", "M_Scarlet_Fase2"], outliers.Select(c => c.Path.Row));
    }

    [Fact]
    public void Tema_mais_largo_vale_quando_o_especifico_nao_cobre()
    {
        // Metade P_Eve e metade P_Lily: o tema é "P", e só o drone foge dele.
        var outliers = ThemeFinder.FindOutliers(Diff([.. Rows("P_Eve_", 15), .. Rows("P_Lily_", 15), "N_Drone"]));

        Assert.Equal(["N_Drone"], outliers.Select(c => c.Path.Row));
    }

    [Fact]
    public void Sem_tema_claro_ou_com_poucas_linhas_nada_e_apontado()
    {
        Assert.Empty(ThemeFinder.FindOutliers(Diff([.. Rows("P_Eve_", 12), .. Rows("Gear_", 12), "M_Scarlet"])));
        Assert.Empty(ThemeFinder.FindOutliers(Diff([.. Rows("P_Eve_", 10), "M_Scarlet"])));
    }

    [Fact]
    public void Linha_nova_do_mod_nao_e_tabela_velha()
    {
        var diff = Diff([.. Rows("P_Eve_", 40)]);
        var added = new Change { Path = new EntryPath(Trees.Asset, EntryPath.TableExport, "Minha_Linha"), Kind = ChangeKind.Added, Value = Trees.Row() };

        Assert.Empty(ThemeFinder.FindOutliers(diff with { Changes = [.. diff.Changes, added] }));
    }

    private static IEnumerable<string> Rows(string prefix, int count) => Enumerable.Range(0, count).Select(i => $"{prefix}{i}");

    private static AssetDiff Diff(IReadOnlyList<string> rows) => new()
    {
        GamePath = Trees.Asset, ClassName = "DataTable", Kind = AssetDiffKind.Values,
        Changes = [.. rows.Select(r => new Change { Path = new EntryPath(Trees.Asset, EntryPath.TableExport, r, ValuePath.Parse("Dano")), Kind = ChangeKind.Modified, Vanilla = Trees.Node(1), Value = Trees.Node(2) })],
    };
}

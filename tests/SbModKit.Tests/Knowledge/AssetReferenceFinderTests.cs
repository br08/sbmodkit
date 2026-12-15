using SbModKit.Core.Domain;
using SbModKit.Core.Values;
using SbModKit.Knowledge;
using SbModKit.Tests.Support;
using static SbModKit.Tests.Support.Trees;

namespace SbModKit.Tests.Knowledge;

public class AssetReferenceFinderTests
{
    private const string Show = AssetReferenceFinder.ShowFolder;

    private static AssetReferenceFinder Finder => Conhecimento.Base.Assets;

    [Theory]
    [InlineData("Dead/Dead_Monster_AnimalRankNoTimeScale", Show, "/Game/Art/Show/Dead/Dead_Monster_AnimalRankNoTimeScale")]
    [InlineData("CH_M_NA_11_Antlion/Basic/M_Antlion_SpawnShow_01.M_Antlion_SpawnShow_01", Show, "/Game/Art/Show/CH_M_NA_11_Antlion/Basic/M_Antlion_SpawnShow_01")]
    [InlineData("SBShowData'/Game/DLC_1/Art/Show/CH_P_EVE_01/Basic/P_Eve_Nier.P_Eve_Nier'", Show, "/Game/DLC_1/Art/Show/CH_P_EVE_01/Basic/P_Eve_Nier")]
    [InlineData("/Game/Art/Item/BP_Item_Box.BP_Item_Box_C", "/Game/", "/Game/Art/Item/BP_Item_Box")]
    [InlineData("/Game/Map/Zona.Zona:PersistentLevel.Ator", "/Game/", "/Game/Map/Zona")]
    public void Valor_vira_o_caminho_do_pacote(string text, string root, string expected) =>
        Assert.Equal(expected, AssetReferenceFinder.Resolve(text, root));

    [Theory]
    [InlineData("")]
    [InlineData("None")]
    [InlineData("Dead_Empty")]
    [InlineData("/Script/SB.SBShowData")]
    [InlineData("/Engine/BasicShapes/Cube")]
    [InlineData("/Game/Art/Show/CH_M_NA_16_SkullHammer/")]
    public void O_que_nao_da_para_conferir_fica_de_fora(string text) =>
        Assert.Null(AssetReferenceFinder.Resolve(text, Show));

    [Fact]
    public void Acha_citacoes_em_colunas_com_curinga_e_em_listas()
    {
        var row = Row(
            ("StandDeadShow", new ScalarNode(ScalarType.Name, "Dead/A")),
            ("Custom1DeadShow", new ScalarNode(ScalarType.Name, "Dead/B")),
            ("MoveAliasWhenDead", new ScalarNode(ScalarType.Name, "Dead/C")));

        var found = Finder.In("CharacterDeadTable", ValuePath.Empty, row).ToList();

        Assert.Equal(["StandDeadShow → /Game/Art/Show/Dead/A", "Custom1DeadShow → /Game/Art/Show/Dead/B"], found.Select(r => $"{r.Column} → {r.GamePath}"));
        Assert.All(found, r => Assert.True(r.IsShow));
        Assert.False(Assert.Single(Finder.In("ItemTable", ValuePath.Empty, Row(("Asset3D", new ScalarNode(ScalarType.SoftPath, "/Game/X/Y.Y"))))).IsShow);
    }

    [Fact]
    public void Tabela_sem_regras_nao_cita_nada()
    {
        Assert.False(Finder.Knows("EffectTable"));
        Assert.Empty(Finder.In("EffectTable", ValuePath.Empty, Row(("StandDeadShow", new ScalarNode(ScalarType.Name, "Dead/A")))));
    }

    [Fact]
    public void Mudanca_cita_o_que_poe_no_lugar()
    {
        var path = new EntryPath("/Game/Local/Data/CharacterDeadTable", EntryPath.TableExport, "M_DollHead", ValuePath.Of(PathSegment.Field("StandDeadShow")));
        var change = new Change { Path = path, Kind = ChangeKind.Modified, Vanilla = new ScalarNode(ScalarType.Name, "Dead/A"), Value = new ScalarNode(ScalarType.Name, "Dead/B") };

        Assert.Equal("/Game/Art/Show/Dead/B", Assert.Single(Finder.Added(change)).GamePath);
        Assert.Empty(Finder.Added(change with { Kind = ChangeKind.Removed, Value = null }));
    }

    [Fact]
    public void Arquivo_do_repositorio_conhece_os_shows_de_morte() =>
        Assert.Equal(
            "/Game/Art/Show/Dead/X",
            Assert.Single(KnowledgeBase.Load().Assets.In("CharacterDeadTable", ValuePath.Empty, Row(("Custom9DeadShow", new ScalarNode(ScalarType.Name, "Dead/X"))))).GamePath);
}

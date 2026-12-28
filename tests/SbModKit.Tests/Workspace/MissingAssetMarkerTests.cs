using SbModKit.Core.Domain;
using SbModKit.Core.Values;
using SbModKit.Diff;
using SbModKit.Merge;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;
using SbModKit.Workspace;
using static SbModKit.Tests.Support.Trees;

namespace SbModKit.Tests.Workspace;

/// <summary>Citações de shows que não existem, com uma tabela e um índice do jogo sintéticos.</summary>
public sealed class MissingAssetMarkerTests : IDisposable
{
    private const string DeadTable = "/Game/Local/Data/CharacterDeadTable";

    /// <summary>Os shows que o jogo tem; <c>Laser1NoTimeScale</c>, que a tabela do jogo cita, não está entre eles.</summary>
    private static readonly string[] GameShows = ["Dead/Dead_Monster_AnimalRankNoTimeScale", "Dead/Dead_Monster_Stand"];

    private readonly TempDirectory _root = new(Path.GetTempPath(), "sbmodkit-shows");

    public void Dispose() => _root.Dispose();

    [Fact]
    public async Task Show_que_nao_existe_no_jogo_nem_no_mod_vira_suspeita()
    {
        var diff = await MarkAsync(Mod(), Rows(("M_DollHead", "Dead/Dead_Monster_AnimalRankNoTimeScaleNoTimeScale")));

        var change = Assert.Single(diff.Changes);
        Assert.Equal(SuspicionReason.MissingAsset, change.Suspicion?.Reason);
        Assert.Equal("/Game/Art/Show/Dead/Dead_Monster_AnimalRankNoTimeScaleNoTimeScale", change.Suspicion!.Target);
        Assert.True(change.Suspicion.IsMissingShow);
        Assert.False(change.Suspicion.IsStale);
        Assert.Equal("Aponta para o show Dead/Dead_Monster_AnimalRankNoTimeScaleNoTimeScale, que não existe no jogo nem no mod.", change.Suspicion.Detail);
    }

    [Fact]
    public async Task Diz_quando_o_jogo_tambem_cita_um_show_que_nao_existe()
    {
        var diff = await MarkAsync(Mod(), Rows([("M_DollHead", "Dead/Dead_Monster_SkillType_Laser1NoTimeScaleNoTimeScale")], "Custom1DeadShow", "Dead/Dead_Monster_SkillType_Laser1NoTimeScale"));

        Assert.EndsWith("O jogo também aponta aqui para um show que não existe: Dead/Dead_Monster_SkillType_Laser1NoTimeScale.", Assert.Single(diff.Changes).Suspicion?.Detail);
    }

    [Fact]
    public async Task Show_do_proprio_mod_ou_do_jogo_nao_e_suspeita()
    {
        var diff = await MarkAsync(Mod("/Game/Art/Show/Dead/Dead_Monster_Novo"), Rows(("A", "Dead/Dead_Monster_Novo"), ("B", "Dead/Dead_Monster_AnimalRankNoTimeScale")));

        Assert.All(diff.Changes, c => Assert.Null(c.Suspicion));
    }

    [Fact]
    public async Task Show_que_so_outro_mod_instalado_tem_vira_aviso_e_nao_suspeita()
    {
        var other = Mod("/Game/Art/Show/Dead/Dead_Monster_Outro") with { Id = "Base/Base_P", Name = "Base_P", Fingerprint = "base" };

        var diff = await MarkAsync(Mod(), Rows(("A", "Dead/Dead_Monster_Outro")), installed: [other]);

        Assert.Null(Assert.Single(diff.Changes).Suspicion);
        Assert.Equal("Cita um show que só existe em Base_P (Dead/Dead_Monster_Outro). Sem esse mod instalado, o jogo não o acha.", Assert.Single(diff.Assets[0].Warnings));
    }

    [Fact]
    public async Task Tabela_velha_comprovada_continua_valendo_e_o_palpite_da_lugar()
    {
        var old = new Suspicion(SuspicionReason.OldVersion, Message.Raw("É como o jogo era."));
        var guess = new Suspicion(SuspicionReason.OffTheme, Message.Raw("Foge do tema."));
        var diff = Rows(("A", "Dead/Dead_Monster_Sumiu"), ("B", "Dead/Dead_Monster_Sumiu"));
        diff = diff with { Assets = [diff.Assets[0] with { Changes = [diff.Assets[0].Changes[0] with { Suspicion = old }, diff.Assets[0].Changes[1] with { Suspicion = guess }] }] };

        var marked = await MarkAsync(Mod(), diff);

        Assert.Equal([SuspicionReason.OldVersion, SuspicionReason.MissingAsset], marked.Changes.Select(c => c.Suspicion!.Reason));
    }

    [Fact]
    public async Task Num_merge_o_lado_que_cita_show_inexistente_nao_e_o_sugerido()
    {
        var broken = await MarkAsync(Mod(), Rows(("A", "Dead/Dead_Monster_Sumiu")));
        var good = Rows(("A", "Dead/Dead_Monster_AnimalRankNoTimeScale"));

        var outcome = new ChangeMerger(new AssetDiffer(Trees.Rules)).Merge([new ModChanges("Quebrado", [.. broken.Changes]), new ModChanges("Bom", [.. good.Changes])]);

        var conflict = Assert.Single(outcome.Conflicts);
        Assert.Equal(["Bom"], conflict.Suggestion?.Mods);
        Assert.Equal("cita um show que não existe", ChangeText.Suspicion(conflict.Sides.Single(s => s.IsSuspect).Changes));
    }

    /// <summary>Um diff da tabela de mortes em que cada linha troca o show de uma coluna.</summary>
    private static ModDiff Rows(params (string Row, string Show)[] rows) => Rows(rows, "StandDeadShow", "Dead/Dead_Monster_Stand");

    private static ModDiff Rows((string Row, string Show)[] rows, string column, string vanilla)
    {
        var before = Table([.. rows.Select(r => (r.Row, Row((column, new ScalarNode(ScalarType.Name, vanilla)))))]);
        var after = Table([.. rows.Select(r => (r.Row, Row((column, new ScalarNode(ScalarType.Name, r.Show)))))]);
        return new ModDiff { ModId = "Mod_P", Fingerprint = "mod", BuildId = "b", Assets = [new AssetDiffer(Trees.Rules).Compare(DeadTable, before, after)] };
    }

    private static ModPackage Mod(params string[] assets) => new()
    {
        Id = "Mod/Mod_P", Name = "Mod_P", Folder = "", Kind = ModKind.Zen, Files = [], Fingerprint = "mod",
        Assets = [.. assets.Select(a => new ProvidedAsset(a, "", null, "SBShowData", false, 0, false))],
    };

    private Task<ModDiff> MarkAsync(ModPackage mod, ModDiff diff, IReadOnlyList<ModPackage>? installed = null)
    {
        var chunks = GameShows.Select((show, i) => new ContainerChunk("pakchunk0", "", ContainerChunk.ExportBundle, (ulong)i + 1, 0, null, $"SB/Content/Art/Show/{show}.uasset", []));
        var vanillaPaks = new VanillaPaks(retoc: null!, "", _root.Path, _ => Task.FromResult<IPackageIndex>(new PackageIndex(chunks)));
        return new MissingAssetMarker(Conhecimento.Base.Assets, vanillaPaks, () => installed ?? []).MarkAsync(mod, diff, TestContext.Current.CancellationToken);
    }
}

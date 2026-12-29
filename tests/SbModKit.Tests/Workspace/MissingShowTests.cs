using SbModKit.Core.Domain;
using SbModKit.Merge;
using SbModKit.Tests.Support;
using SbModKit.Workspace;

namespace SbModKit.Tests.Workspace;

/// <summary>Citações de shows que não existem, com os mods reais: o DeadEnemy acrescenta NoTimeScale a todos os shows de morte.</summary>
[Collection(GameCollection.Name)]
[Trait("Categoria", "Integração")]
public class MissingShowTests(GameFixture fixture)
{
    private const string SlowMotion = "Better Gunplay - Remove only the slow motion effect/RemoveSlowMotion_P";
    private const string DeadEnemy = "Smooth Combat - No Slow Motion/DeadEnemy_NoSlowMo_P";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task DeadEnemy_cita_291_shows_que_nao_existem()
    {
        var workspace = await fixture.OpenWorkspaceAsync();
        var diff = await workspace.Differ.DiffAsync(await fixture.RequireModAsync(DeadEnemy), cancellation: Cancellation);

        var suspects = diff.Changes.Where(c => c.Suspicion is not null).ToList();
        Assert.All(suspects, c => Assert.Equal(SuspicionReason.MissingAsset, c.Suspicion!.Reason));
        Assert.Equal(291, suspects.Count);
        Assert.All(suspects, c => Assert.True(c.Suspicion!.IsMissingShow));
        // Onde o jogo já usa a versão sem câmera lenta, o mod repete o sufixo.
        var doubled = suspects.Where(c => c.Suspicion!.Target!.EndsWith("NoTimeScaleNoTimeScale", StringComparison.Ordinal)).ToList();
        Assert.Equal(
            [("M_Beholder_Beach", 13), ("M_ClriketA", 1), ("M_DollHead", 14), ("M_ThornHead_Beach", 11)],
            doubled.GroupBy(c => c.Path.Row!).Select(g => (g.Key, g.Count())).OrderBy(r => r.Key, StringComparer.Ordinal));
        // Nos outros, o jogo não tem uma versão NoTimeScale do show.
        var index = await workspace.Vanilla.GetIndexAsync(Cancellation);
        Assert.All(suspects.Except(doubled), c => Assert.NotNull(index.FilePathOf(c.Suspicion!.Target![..^"NoTimeScale".Length])));
        // Onde o jogo também cita um show que não existe, o detalhe diz.
        Assert.Contains(suspects, c => c.Path.Row == "M_DollHead" && c.Suspicion!.Detail.ToString().Contains("O jogo também aponta aqui para um show que não existe", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Merge_que_ignora_as_suspeitas_do_DeadEnemy_deixa_so_as_citacoes_que_existem()
    {
        var workspace = await fixture.OpenWorkspaceAsync();
        ModPackage[] mods = [await fixture.RequireModAsync(SlowMotion), await fixture.RequireModAsync(DeadEnemy)];

        var plan = await workspace.PlanMergeAsync(new MergeRequest { Mods = mods, IgnoreSuspect = [mods[1].Id] }, Cancellation);
        Assert.Empty(plan.Outcome.Conflicts);
        Assert.Equal(291, plan.Ignored.Count);
        Assert.Equal((1088 - 291, 69), (plan.Outcome.Automatic, plan.Outcome.Identical));

        var built = await workspace.BuildMergeAsync(await workspace.FinishMergeAsync(plan, new Dictionary<string, Choice>(), Cancellation), "TesteSemShowsQuebrados_P", cancellation: Cancellation);
        var result = (await workspace.Differ.DiffAsync(await workspace.FindModAsync(built.Directory, Cancellation), cancellation: Cancellation)).Changes.ToList();

        Assert.Equal(plan.Outcome.Accepted.Count, result.Count);
        Assert.DoesNotContain(result, c => c.Suspicion is not null);
        Assert.All(plan.Ignored, i => Assert.DoesNotContain(result, i.Change.HasSameEffect));
        Assert.Equal([mods[1].Id], built.Manifest.IgnoreSuspect);
        Assert.Equal(291, built.Manifest.Decisions.Count(d => d.Kind == DecisionKind.Stale));
    }
}

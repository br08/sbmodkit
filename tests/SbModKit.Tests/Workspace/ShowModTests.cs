using SbModKit.Core.Domain;
using SbModKit.Core.Values;
using SbModKit.Diff;
using SbModKit.Edit;
using SbModKit.Knowledge;
using SbModKit.Merge;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;
using SbModKit.Workspace;

namespace SbModKit.Tests.Workspace;

/// <summary>Critérios de aceite da F6, com os shows de skill dos mods reais.</summary>
[Collection(GameCollection.Name)]
[Trait("Categoria", "Integração")]
public class ShowModTests(GameFixture fixture)
{
    private const string Folder = "Smooth Combat - No Slow Motion/";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("BetaBurst_NoSlowMo_P", 34, 1)]
    [InlineData("BlinkRepulse_NoSlowMo_P", 5, 0)]
    [InlineData("CounterAttacks_NoSlowMo_P", 12, 0)]
    [InlineData("PerfectDodge__NoSlowMo_P", 2, 0)]
    [InlineData("PerfectParry_NoSlowMo_P", 1, 0)]
    public async Task Diff_dos_mods_Smooth_Combat_mostra_as_chaves_de_camera_lenta(string mod, int slowMotion, int wholeFiles)
    {
        var workspace = await fixture.OpenWorkspaceAsync();
        var result = await workspace.GroupAsync(await fixture.RequireModAsync(Folder + mod), cancellation: Cancellation);

        var group = result.Groups.Single(g => g.Title == "Câmera lenta dos golpes");
        Assert.Equal(slowMotion, group.Changes.Count);
        Assert.All(group.Changes, c => Assert.Equal("SBShowTimeScaleKey", c.Path.Scope));
        Assert.Contains("SlowMo", group.Tags);
        // Um arquivo do BetaBurst tem um objeto malformado e só pode ser usado inteiro.
        Assert.Equal(wholeFiles, result.Diff.Assets.Count(a => a.Kind == AssetDiffKind.Replaced));
    }

    [Fact]
    public async Task Aplicar_as_mudancas_de_um_show_reproduz_o_do_mod_byte_a_byte()
    {
        var utoc = fixture.RequireMod(Folder + "PerfectParry_NoSlowMo_P");
        using var work = new TempDirectory(fixture.WorkDirectory, "show");
        var asset = Assert.Single((await fixture.Extractor.ExtractAsync(utoc, work.Combine("mod"), cancellation: Cancellation)).Assets);
        var vanilla = await fixture.RequireVanillaAsync(asset.GamePath);
        var diff = new AssetDiffer(KnowledgeBase.Load().Arrays).Compare(asset.GamePath, AssetTreeReader.Read(fixture.Loader.Load(vanilla)), AssetTreeReader.Read(fixture.Loader.Load(asset.UassetPath)));

        var show = fixture.Loader.Load(vanilla).Asset;
        AssetPatcher.Apply(show, diff.Changes);
        var file = work.Combine("refeito", Path.GetFileName(vanilla));
        fixture.Loader.Save(show, file);

        Assert.Equal(File.ReadAllBytes(Path.ChangeExtension(asset.UassetPath, ".uexp")), File.ReadAllBytes(Path.ChangeExtension(file, ".uexp")));
    }

    [Fact]
    public async Task Merge_de_shows_e_tabela_num_pacote_so()
    {
        var workspace = await fixture.OpenWorkspaceAsync();
        var mods = new List<ModPackage>();
        foreach (var name in new[] { "PerfectDodge__NoSlowMo_P", "PerfectParry_NoSlowMo_P", "DeadEnemy_NoSlowMo_P" }) mods.Add(await fixture.RequireModAsync(Folder + name));

        var plan = await workspace.PlanMergeAsync(new MergeRequest { Mods = mods }, Cancellation);
        Assert.Empty(plan.Outcome.Conflicts);
        var built = await workspace.BuildMergeAsync(await workspace.FinishMergeAsync(plan, new Dictionary<string, Choice>(), Cancellation), "TesteShows_P", cancellation: Cancellation);
        var result = (await workspace.Differ.DiffAsync(await workspace.FindModAsync(built.Directory, Cancellation), cancellation: Cancellation)).Changes.ToList();

        Assert.Equal(plan.Outcome.Accepted.Count, result.Count);
        Assert.All(plan.Outcome.Accepted, a => Assert.Contains(result, a.Change.HasSameEffect));
        Assert.All(built.Manifest.Assets, a => Assert.Equal(AssetOrigin.Patched, a.Origin));
    }

    [Fact]
    public async Task Show_que_outro_pacote_importa_continua_visivel_ao_ser_refeito()
    {
        var index = await (await fixture.OpenWorkspaceAsync()).Vanilla.GetIndexAsync(Cancellation);
        var imported = index.FindUnder("/Game/Art/Show/Hit/").First(index.IsImported);
        Assert.DoesNotContain(index.FindUnder("/Game/Art/Show/CH_P_EVE_01/Skill/P_Eve_Sword_Normal_JustEvade1"), index.IsImported);
        var vanilla = await fixture.RequireVanillaAsync(imported);
        using var work = new TempDirectory(fixture.WorkDirectory, "importado");
        var key = AssetTreeReader.Read(fixture.Loader.Load(vanilla)).Objects!.Nodes.First(n => n.Properties["StartTime"] is not null);
        var change = new AssetDiffer(KnowledgeBase.Load().Arrays);
        var accepted = CustomValues.Apply(change, imported, AssetTreeReader.Read(fixture.Loader.Load(vanilla)), [], [new CustomValue(new EntryPath(imported, key.Path, null, ValuePath.Parse("StartTime")), "0.123")]);

        var builder = new PackageBuilder(fixture.Loader, fixture.Vanilla, fixture.Packager, fixture.Retoc, fixture.Repak, change, fixture.WorkDirectory);
        var files = await builder.BuildAsync(new PackageContent { Name = "TesteImportado_P", Edited = new Dictionary<string, IReadOnlyList<Change>> { [imported] = accepted } }, work.Combine("saida"), Cancellation);

        var asset = Assert.Single((await fixture.Extractor.ExtractAsync(files.Single(f => f.EndsWith(".utoc", StringComparison.Ordinal)), work.Combine("relido"), cancellation: Cancellation)).Assets);
        Assert.All(fixture.Loader.Load(asset.UassetPath).Asset.Exports, e => Assert.True(e.ObjectFlags.HasFlag(UAssetAPI.UnrealTypes.EObjectFlags.RF_Public)));
    }
}

using SbModKit.Diff;
using SbModKit.Edit;
using SbModKit.Knowledge;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;

namespace SbModKit.Tests.Edit;

/// <summary>O aplicador de mudanças contra as tabelas de verdade.</summary>
[Collection(GameCollection.Name)]
[Trait("Categoria", "Integração")]
public class RealTableTests(GameFixture game)
{
    [Theory]
    [InlineData("Uncapped Weapon Scaling/uncapped_weapon_scaling_P")]
    [InlineData("Better Gunplay - Remove only the slow motion effect/RemoveSlowMotion_P")]
    [InlineData("Smooth Combat - No Slow Motion/DeadEnemy_NoSlowMo_P")]
    [InlineData("NierNanoSuitMusicDisabler/NierNanoSuitMusicDisabler_P")]
    [InlineData("Modified Execution Damage/Eve-All-in-One-Mod_P")]
    public async Task Aplicar_todas_as_mudancas_de_um_mod_na_tabela_do_jogo_reproduz_a_tabela_do_mod(string mod)
    {
        var utoc = game.RequireMod(mod);
        using var work = new TempDirectory(game.WorkDirectory, "reproduz");
        var differ = new AssetDiffer(KnowledgeBase.Load().Arrays);
        var extraction = await game.Extractor.ExtractAsync(utoc, work.Combine("mod"), cancellation: TestContext.Current.CancellationToken);

        foreach (var asset in extraction.Assets)
        {
            var vanilla = await game.RequireVanillaAsync(asset.GamePath);
            var theirs = AssetTreeReader.Read(game.Loader.Load(asset.UassetPath));
            var changes = differ.Compare(asset.GamePath, AssetTreeReader.Read(game.Loader.Load(vanilla)), theirs).Changes;
            Assert.NotEmpty(changes);

            var edited = game.Loader.Load(vanilla).Asset;
            TablePatcher.Apply(edited, changes);
            var file = work.Combine("resultado", Path.GetFileName(asset.UassetPath));
            game.Loader.Save(edited, file);

            var result = AssetTreeReader.Read(game.Loader.Load(file));
            Assert.Empty(differ.Compare(asset.GamePath, theirs, result).Changes);
            Assert.Equal(theirs.Table!.RowNames, result.Table!.RowNames, StringComparer.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task Mod_que_so_muda_numeros_e_reproduzido_byte_a_byte()
    {
        var utoc = game.RequireMod("Uncapped Weapon Scaling/uncapped_weapon_scaling_P");
        using var work = new TempDirectory(game.WorkDirectory, "bytes");
        var asset = Assert.Single((await game.Extractor.ExtractAsync(utoc, work.Combine("mod"), cancellation: TestContext.Current.CancellationToken)).Assets);
        var vanilla = await game.RequireVanillaAsync(asset.GamePath);
        var changes = new AssetDiffer(KnowledgeBase.Load().Arrays)
            .Compare(asset.GamePath, AssetTreeReader.Read(game.Loader.Load(vanilla)), AssetTreeReader.Read(game.Loader.Load(asset.UassetPath))).Changes;

        var edited = game.Loader.Load(vanilla).Asset;
        TablePatcher.Apply(edited, changes);
        var file = work.Combine("CharacterLevelTable.uasset");
        game.Loader.Save(edited, file);

        Assert.Equal(File.ReadAllBytes(Path.ChangeExtension(asset.UassetPath, ".uexp")), File.ReadAllBytes(Path.ChangeExtension(file, ".uexp")));
    }
}

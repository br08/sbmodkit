using SbModKit.Tests.Support;
using SbModKit.Toolchain;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;

namespace SbModKit.Tests.Toolchain;

/// <summary>Aceite da F0: carregar e salvar sem mudar nada produz os mesmos bytes; um valor editado sobrevive ao pacote.</summary>
[Collection(GameCollection.Name)]
[Trait("Categoria", "Integração")]
public class RoundTripTests(GameFixture game)
{
    private const string LevelTable = "/Game/Local/Data/CharacterLevelTable";

    [Fact]
    public async Task Todas_as_tabelas_vanilla_tem_round_trip_identico()
    {
        game.RequireGame();
        var cancellation = TestContext.Current.CancellationToken;
        var chunks = await game.Retoc.ListAsync(game.PaksDirectory, cancellation: cancellation);
        var tables = chunks
            .Where(c => c.IsPackage && c.FilePath!.StartsWith("SB/Content/Local/Data/", StringComparison.OrdinalIgnoreCase))
            .Select(c => c.GamePath!)
            .Distinct()
            .ToList();
        Assert.True(tables.Count > 100, $"Só {tables.Count} tabelas encontradas.");
        Assert.Empty(await game.Vanilla.EnsureAsync(tables, cancellation));
        var index = await game.Vanilla.GetIndexAsync(cancellation);

        var different = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.ForEach(tables, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = cancellation }, table =>
        {
            var path = game.Vanilla.LocalPath(index.FilePathOf(table)!);
            if (game.Loader.Load(path).UnreadableExports.Count > 0) different.Add(table + " (export ilegível)");
            else if (!game.Loader.RoundTripsExactly(path)) different.Add(table);
        });

        Assert.Empty(different);
    }

    [Theory]
    [InlineData("Uncapped Weapon Scaling/uncapped_weapon_scaling_P")]
    [InlineData("Better Gunplay - Remove only the slow motion effect/RemoveSlowMotion_P")]
    [InlineData("Smooth Combat - No Slow Motion/DeadEnemy_NoSlowMo_P")]
    [InlineData("Smooth Combat - No Slow Motion/PerfectParry_NoSlowMo_P")]
    [InlineData("Modified Execution Damage/Eve-All-in-One-Mod_P")]
    [InlineData("NierNanoSuitMusicDisabler/NierNanoSuitMusicDisabler_P")]
    [InlineData("WalkFix/WalkFix_P")]
    [InlineData("Fast-Intro/Fast-Intro_P")]
    public async Task Assets_de_mods_tem_round_trip_identico(string mod)
    {
        var utoc = game.RequireMod(mod);
        using var output = new TempDirectory(game.WorkDirectory, "mod");

        var extraction = await game.Extractor.ExtractAsync(utoc, output.Path, cancellation: TestContext.Current.CancellationToken);

        Assert.Empty(extraction.Errors);
        Assert.NotEmpty(extraction.Assets);
        Assert.All(extraction.Assets, asset => Assert.True(game.Loader.RoundTripsExactly(asset.UassetPath), asset.GamePath));
    }

    /// <summary>
    /// Um import sem nome quebra o asset quando ele é empacotado de novo. Os três mods cobrem casos
    /// diferentes: Blueprint, show de skill (importa exports privados do jogo) e widget.
    /// </summary>
    [Theory]
    [InlineData("WalkFix/WalkFix_P")]
    [InlineData("Smooth Combat - No Slow Motion/PerfectParry_NoSlowMo_P")]
    [InlineData("Fast-Intro/Fast-Intro_P")]
    public async Task Asset_de_mod_continua_inteiro_ao_ser_empacotado_de_novo(string mod)
    {
        var utoc = game.RequireMod(mod);
        using var output = new TempDirectory(game.WorkDirectory, "mod");

        var extraction = await game.Extractor.ExtractAsync(utoc, output.Path, cancellation: TestContext.Current.CancellationToken);
        using var staged = await game.Packager.StageAsync(output.Path, "TesteCopia_P", cancellation: TestContext.Current.CancellationToken);

        Assert.All(extraction.Assets, asset =>
        {
            Assert.Empty(game.Loader.Load(asset.UassetPath).UnresolvedImports);
            var copy = staged.Reread.Find(asset.GamePath);
            Assert.NotNull(copy);
            Assert.Null(AssetCopy.FindLoss(asset.UassetPath, copy.UassetPath));
        });
    }

    [Fact]
    public async Task O_mesmo_asset_pode_ser_lido_por_duas_tarefas_ao_mesmo_tempo()
    {
        var path = await game.RequireVanillaAsync(LevelTable);

        Parallel.For(0, 16, _ => Assert.Empty(game.Loader.Load(path).UnreadableExports));
    }

    [Fact]
    public async Task Valor_editado_sobrevive_ao_empacotamento_e_nada_mais_muda()
    {
        var vanilla = await game.RequireVanillaAsync(LevelTable);
        using var package = new TempDirectory(game.WorkDirectory, "edicao");
        var edited = package.Combine("SB", "Content", "Local", "Data", "CharacterLevelTable.uasset");

        var asset = game.Loader.Load(vanilla).Asset;
        var row = ((DataTableExport)asset.Exports[0]).Table.Data[0];
        var cell = (IntPropertyData)row["StatValue1"];
        var expected = cell.Value + 1234;
        cell.Value = expected;
        game.Loader.Save(asset, edited);

        using var staged = await game.Packager.StageAsync(package.Path, "TesteEdicao_P", cancellation: TestContext.Current.CancellationToken);

        var reread = Assert.Single(staged.Reread.Assets);
        Assert.Equal(LevelTable, reread.GamePath);
        // O pacote relido é byte a byte o que foi gravado…
        Assert.Equal(File.ReadAllBytes(edited), File.ReadAllBytes(reread.UassetPath));
        Assert.Equal(File.ReadAllBytes(Path.ChangeExtension(edited, ".uexp")), File.ReadAllBytes(Path.ChangeExtension(reread.UassetPath, ".uexp")));
        // …e só a célula editada difere do vanilla.
        var table = ((DataTableExport)game.Loader.Load(reread.UassetPath).Asset.Exports[0]).Table.Data;
        var original = ((DataTableExport)game.Loader.Load(vanilla).Asset.Exports[0]).Table.Data;
        var differences =
            from pair in table.Zip(original)
            from column in pair.First.Value.Zip(pair.Second.Value)
            where column.First.RawValue?.ToString() != column.Second.RawValue?.ToString()
            select $"{pair.First.Name}.{column.First.Name}";
        Assert.Equal([$"{row.Name}.{cell.Name}"], differences);
        Assert.Equal(expected, ((IntPropertyData)table[0]["StatValue1"]).Value);
    }
}

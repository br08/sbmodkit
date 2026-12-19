using SbModKit.Cache;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Scanner;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;
using SbModKit.Workspace;

namespace SbModKit.Tests.Workspace;

[Collection(GameCollection.Name)]
[Trait("Categoria", "Integração")]
public class LooseModsTests(GameFixture fixture)
{
    [Fact]
    public async Task Mod_desativado_pode_ser_aberto_sem_sair_de_onde_esta()
    {
        var cancellation = TestContext.Current.CancellationToken;
        var utoc = fixture.RequireMod("Uncapped Weapon Scaling/uncapped_weapon_scaling_P");
        using var directory = new TempDirectory(fixture.WorkDirectory, "desativado");
        var game = new GameLayout(directory.Combine("jogo"));
        Directory.CreateDirectory(game.DisabledMods);
        foreach (var extension in (string[])[".utoc", ".ucas", ".pak"]) File.Copy(Path.ChangeExtension(utoc, extension), Path.Combine(game.DisabledMods, "Mod_P" + extension + GameLayout.DisabledSuffix));
        var scanner = new GameScanner(fixture.Retoc, fixture.Repak, FileHasher.Instance);

        var disabled = Assert.Single((await scanner.ScanAsync(game, new GameBuild(new string('0', 64), DateTimeOffset.UnixEpoch), cancellation: cancellation)).Mods);
        Assert.Empty(disabled.Assets);
        var opened = await CreateLoose(scanner, directory).OpenDisabledAsync(disabled, cancellation);

        Assert.Equal((disabled.Id, disabled.Fingerprint, false), (opened.Id, opened.Fingerprint, opened.Enabled));
        Assert.Equal(["/Game/Local/Data/CharacterLevelTable"], opened.Assets.Select(a => a.GamePath));
        Assert.All(disabled.Files, f => Assert.True(File.Exists(f)));
    }

    [Fact]
    public async Task Mod_compactado_pela_instalacao_abre_como_estava()
    {
        var cancellation = TestContext.Current.CancellationToken;
        var utoc = fixture.RequireMod("Uncapped Weapon Scaling/uncapped_weapon_scaling_P");
        using var directory = new TempDirectory(fixture.WorkDirectory, "compactado");
        var game = new GameLayout(directory.Combine("jogo"));
        var folder = Path.Combine(game.Mods, "Uncapped");
        Directory.CreateDirectory(folder);
        foreach (var extension in (string[])[".utoc", ".ucas", ".pak"]) File.Copy(Path.ChangeExtension(utoc, extension), Path.Combine(folder, "uncapped_weapon_scaling_P" + extension));
        var scanner = new GameScanner(fixture.Retoc, fixture.Repak, FileHasher.Instance);
        var installed = Assert.Single((await scanner.ScanAsync(game, new GameBuild(new string('0', 64), DateTimeOffset.UnixEpoch), cancellation: cancellation)).Mods);

        // Um pacote qualquer entra, e o mod sai compactado.
        var package = CreatePackage(directory.Combine("saida", "ZZ_Teste_P"));
        var installer = new Installer(game, FileHasher.Instance, directory.Combine("registros"));
        var plan = await installer.PlanAsync(package, BuildManifest.Load(Path.Combine(package, BuildManifest.FileName)), [installed], DisableMethod.Zip, cancellation: cancellation);
        installer.Execute(plan, plan.Code);
        var zip = Path.Combine(folder, "uncapped_weapon_scaling_P.zip");
        Assert.All(installed.Files, f => Assert.False(File.Exists(f)));

        var opened = await CreateLoose(scanner, directory).OpenAsync(zip, cancellation);

        Assert.Equal(installed.Fingerprint, opened.Fingerprint);
        Assert.Equal(["/Game/Local/Data/CharacterLevelTable"], opened.Assets.Select(a => a.GamePath));
        Assert.Equal(installed.Assets.Select(a => a.ContentHash), opened.Assets.Select(a => a.ContentHash));
    }

    private LooseMods CreateLoose(GameScanner scanner, TempDirectory directory)
    {
        var database = new CacheDatabase(directory.Combine("cache", "cache.db"));
        var downloads = new DownloadScanner(fixture.Retoc, fixture.Repak, null, new ModIndex(database, "jogo"), new ArchiveIndex(database), directory.Combine("cache", "tmp"));
        return new LooseMods(scanner, downloads, FileHasher.Instance, directory.Combine("cache", "avulsos"));
    }

    /// <summary>Um pacote gerado de mentira, só com o que o instalador confere.</summary>
    private static string CreatePackage(string directory)
    {
        Directory.CreateDirectory(directory);
        var name = Path.GetFileName(directory);
        var outputs = new List<FileRecord>();
        foreach (var extension in (string[])[".pak", ".ucas", ".utoc"])
        {
            var file = Path.Combine(directory, name + extension);
            File.WriteAllText(file, extension);
            outputs.Add(new FileRecord(Path.GetFileName(file), new FileInfo(file).Length, FileHasher.Instance.Sha256Async(file).GetAwaiter().GetResult()));
        }
        new BuildManifest
        {
            Package = name, Kind = PackageKind.Merge, CreatedAt = DateTimeOffset.UtcNow, Game = new GameBuild(new string('0', 64), DateTimeOffset.UnixEpoch), Rules = "1",
            Tools = new Dictionary<string, string>(), Inputs = [], Decisions = [], Assets = [], Outputs = outputs,
        }.Save(Path.Combine(directory, BuildManifest.FileName));
        return directory;
    }
}

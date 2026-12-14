using SbModKit.Core;
using SbModKit.Core.Domain;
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
        var opened = await new LooseMods(scanner, FileHasher.Instance, directory.Combine("cache")).OpenDisabledAsync(disabled, cancellation);

        Assert.Equal((disabled.Id, disabled.Fingerprint, false), (opened.Id, opened.Fingerprint, opened.Enabled));
        Assert.Equal(["/Game/Local/Data/CharacterLevelTable"], opened.Assets.Select(a => a.GamePath));
        Assert.All(disabled.Files, f => Assert.True(File.Exists(f)));
    }
}

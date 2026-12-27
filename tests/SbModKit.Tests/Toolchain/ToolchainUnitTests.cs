using SbModKit.Core;
using SbModKit.Toolchain;

namespace SbModKit.Tests.Toolchain;

public class ToolchainUnitTests
{
    [Theory]
    [InlineData("../../../SB/Content/Local/Data/EffectTable.uasset", "/Game/Local/Data/EffectTable")]
    [InlineData("SB\\Content\\Art\\T_X.ubulk", "/Game/Art/T_X")]
    [InlineData("../../../Engine/Content/EngineMaterials/X.uasset", "/Engine/EngineMaterials/X")]
    [InlineData("../../../SB/Plugins/Foo/Content/Bar/X.uasset", "/Foo/Bar/X")]
    [InlineData("../../../SB/Plugins/Categoria/Foo/Content/X.uasset", "/Foo/X")]
    [InlineData("../../../SkinExperiment/Content/Art/X.uasset", "/Game/Art/X")]
    [InlineData("../../../SB/Config/DefaultGame.ini", "/SB/Config/DefaultGame.ini")]
    public void Caminho_de_arquivo_vira_caminho_de_jogo(string file, string expected) =>
        Assert.Equal(expected, GamePath.FromFilePath(file));

    [Fact]
    public void Caminho_de_jogo_vira_caminho_de_arquivo()
    {
        Assert.Equal("SB/Content/Local/Data/EffectTable.uasset", GamePath.ToFilePath("/Game/Local/Data/EffectTable"));
        Assert.Throws<ArgumentException>(() => GamePath.ToFilePath("/Plugin/X"));
    }

    [Theory]
    [InlineData("/mnt/d/Games/Stellar Blade", @"D:\Games\Stellar Blade")]
    [InlineData("/mnt/c", @"C:\")]
    [InlineData("/home/eu/x", @"\\wsl.localhost\Ubuntu\home\eu\x")]
    [InlineData("/mnt/dados/x", @"\\wsl.localhost\Ubuntu\mnt\dados\x")]
    public void Caminho_do_wsl_vira_caminho_do_windows(string linux, string windows) =>
        Assert.Equal(windows, HostPath.ToWindows(linux, "Ubuntu"));

    [Theory]
    [InlineData(@"D:\Games\Stellar Blade", "/mnt/d/Games/Stellar Blade")]
    [InlineData("d:/Games", "/mnt/d/Games")]
    [InlineData(@"\\wsl.localhost\Ubuntu\home\eu\x", "/home/eu/x")]
    [InlineData(@"\\wsl$\ubuntu\home\eu\x", "/home/eu/x")]
    // De outra distribuição, ou da rede, não há como traduzir.
    [InlineData(@"\\wsl.localhost\Ubuntu-24.04\home\eu", @"\\wsl.localhost\Ubuntu-24.04\home\eu")]
    [InlineData(@"\\servidor\mods", @"\\servidor\mods")]
    [InlineData("/home/eu/x", "/home/eu/x")]
    [InlineData("Pacote_P", "Pacote_P")]
    [InlineData("", "")]
    public void Caminho_do_windows_vira_caminho_do_wsl(string windows, string linux) =>
        Assert.Equal(linux, HostPath.FromWindows(windows, "Ubuntu"));

    [Fact]
    public void Listagem_do_retoc_aceita_nome_de_container_com_espacos()
    {
        const string output =
            "Briefs_Thigh Strap _Yellow_P   9088c83b0ee58f8b00000002 d0333159484f5a4e9dee91be48437a96fd9ff4be000000000000000000000000 10056508342236907664 ExportBundleData          56721 ../../../SB/Content/Art/Um Asset.uasset \"StoreEntry { export_bundles_size: 56721, imported_packages: [FPackageId(15354129318216760191), FPackageId(42)], shader_map_hashes: [] }\"\r\n" +
            "Briefs_Thigh Strap _Yellow_P   ae1c710d28c32b8f0000000a d0e79aca39df51f99bca8ea316b1d7e4cbcc48cc000000000000000000000000 -                    ContainerHeader           65536 - \"-\"\r\n";

        var chunks = Retoc.ParseList(output);

        Assert.Equal(2, chunks.Count);
        Assert.Equal("Briefs_Thigh Strap _Yellow_P", chunks[0].Container);
        Assert.Equal("SB/Content/Art/Um Asset.uasset", chunks[0].FilePath);
        Assert.Equal(10056508342236907664UL, chunks[0].PackageId);
        Assert.Equal(56721, chunks[0].Size);
        Assert.Equal([15354129318216760191UL, 42UL], chunks[0].ImportedPackages);
        Assert.True(chunks[0].IsPackage);
        Assert.False(chunks[1].IsPackage);
        Assert.Null(chunks[1].FilePath);
    }

    [Fact]
    public void Ferramenta_com_hash_diferente_nao_e_usada()
    {
        using var directory = new TempDirectory(Path.GetTempPath(), "sbmodkit-ferramentas");
        File.WriteAllText(directory.Combine("retoc.exe"), "outro binário");
        File.WriteAllText(directory.Combine("versions.json"),
            """{ "tools": { "retoc": { "version": "0.1.5", "file": "retoc.exe", "sha256": "a145f3557ec60b163ed1b78b2f380232d2753fa30350c8013c98e171db3ae7e7" } } }""");

        var error = Assert.Throws<ToolchainException>(() => ToolSet.Load(directory.Path));

        Assert.Contains("retoc.exe tem hash", error.Message);
    }
}

using SbModKit.Core;
using SbModKit.Toolchain;
using SbModKit.Workspace;

namespace SbModKit.Tests.Workspace;

/// <summary>Os arquivos compactados em que o refazer de um pacote procura um mod que foi desativado assim.</summary>
public sealed class ZippedCopiesTests : IDisposable
{
    private readonly TempDirectory _root = new(Path.GetTempPath(), "sbmodkit-zips");

    public void Dispose() => _root.Dispose();

    [Fact]
    public void Acha_os_compactados_com_o_nome_do_mod_em_mods_e_em_mods_disabled()
    {
        var game = new GameLayout(_root.Path);
        foreach (var file in (string[])["~mods/Pasta/Um_P.zip", "~mods/Pasta/Um_P (2).zip", "~mods/Um_P - cópia.zip", "~mods/Um_P (x).zip", "~mods/Outro_P.zip", "~mods/Um_P.7z", "~mods/Um_P.pak", "~mods_disabled/velhos/um_p.ZIP"])
        {
            var path = Path.Combine(game.Paks, file.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "");
        }

        var found = Rebaser.ZippedCopies(game, "Um_P").Select(f => Path.GetRelativePath(game.Paks, f).Replace('\\', '/'));

        Assert.Equal(["~mods/Pasta/Um_P.zip", "~mods/Um_P.7z", "~mods_disabled/velhos/um_p.ZIP", "~mods/Pasta/Um_P (2).zip"], found);
    }

    [Fact]
    public void Sem_pastas_de_mods_nao_acha_nada() => Assert.Empty(Rebaser.ZippedCopies(new GameLayout(_root.Combine("nada")), "Um_P"));
}

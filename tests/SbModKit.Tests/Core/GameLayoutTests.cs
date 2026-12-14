using SbModKit.Core;
using SbModKit.Scanner;
using SbModKit.Toolchain;

namespace SbModKit.Tests.Core;

public class GameLayoutTests
{
    [Theory]
    [InlineData("/jogo/SB/Content/Paks/~mods/X", true)]
    [InlineData("/jogo", true)]
    [InlineData("/JOGO/sb/content", true)]
    [InlineData("/jogo/../outro", false)]
    [InlineData("/jogo2/SB", false)]
    [InlineData("/saida/jogo", false)]
    public void Reconhece_o_que_esta_dentro_da_pasta_do_jogo(string path, bool inside) =>
        Assert.Equal(inside, new GameLayout("/jogo").Contains(path));

    [Fact]
    public void Trava_recusa_escrita_na_pasta_do_jogo()
    {
        var game = new GameLayout("/jogo");
        Assert.Throws<InvalidOperationException>(() => game.EnsureOutside("/jogo/SB/Content/Paks/~mods/Novo_P.utoc"));
        game.EnsureOutside("/saida/Novo_P.utoc");
    }

    [Fact]
    public void Pasta_sem_os_paks_do_jogo_nao_e_aceita()
    {
        using var directory = new TempDirectory(Path.GetTempPath(), "sbmodkit-jogo");
        Assert.Null(GameLocator.Find(directory.Path));

        var paks = directory.Combine("SB", "Content", "Paks");
        Directory.CreateDirectory(paks);
        File.WriteAllText(Path.Combine(paks, "global.utoc"), "");
        Assert.Equal(directory.Path, GameLocator.Find(directory.Path)?.Root);
    }
}

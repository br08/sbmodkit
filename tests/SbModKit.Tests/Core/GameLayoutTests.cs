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
    [InlineData("/jogo/", true)]
    [InlineData("/jogo/SB/../../outro", false)]
    [InlineData("/jogo/SB/..", true)]
    [InlineData("/jogo/./SB//Content", true)]
    [InlineData("/jogo/..nome/X", true)]
    [InlineData("/jogo/Nome./X", true)]
    [InlineData("/saida/jogo", false)]
    public void Reconhece_o_que_esta_dentro_da_pasta_do_jogo(string path, bool inside) =>
        Assert.Equal(inside, new GameLayout("/jogo").Contains(path));

    [Theory]
    [InlineData("/jogo/A/B.pak", true, "A/B.pak")]
    [InlineData("/JOGO/A", true, "A")]
    [InlineData("/jogo", false, ".")]
    [InlineData("/jogo/", false, ".")]
    [InlineData("/jogo/A/..", false, ".")]
    [InlineData("/jogo/A/../../B", false, "../B")]
    public void O_caminho_a_partir_da_pasta_so_fica_abaixo_dela_se_nao_volta(string path, bool below, string relative)
    {
        Assert.Equal(below, GameLayout.IsBelow("/jogo", path));
        // Sem diferenciar maiúsculas, como o disco do Windows.
        Assert.Equal(relative.Replace('/', Path.DirectorySeparatorChar), GameLayout.RelativeTo("/jogo", path).TrimEnd('/'));
    }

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

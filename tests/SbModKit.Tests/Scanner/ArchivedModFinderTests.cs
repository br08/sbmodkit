using SbModKit.Core.Domain;
using SbModKit.Scanner;

namespace SbModKit.Tests.Scanner;

/// <summary>Os mods de um download, reconhecidos só pelos nomes e pelas pastas. Os casos vêm de downloads de verdade.</summary>
public class ArchivedModFinderTests
{
    [Fact]
    public void Cada_trio_e_um_mod_com_o_caminho_no_id()
    {
        var mods = Find("Cores/Azul/Cabelo_P.utoc", "Cores/Azul/Cabelo_P.ucas", "Cores/Azul/Cabelo_P.pak", "Cores/Azul/foto.png", "Cores/Rosa/Cabelo_P.PAK", "Cores/Rosa/cabelo_p.utoc", "Cores/Rosa/Cabelo_P.ucas", "Antigo_P.pak");

        Assert.Equal(["Cores/Azul/Cabelo_P", "Cores/Rosa/Cabelo_P", "Antigo_P"], mods.Select(m => m.Id));
        Assert.Equal([ModKind.Zen, ModKind.Zen, ModKind.LegacyPak], mods.Select(m => m.Kind));
        Assert.Equal(["Cabelo_P", "Cabelo_P", "Antigo_P"], mods.Select(m => m.Name));
        Assert.Equal([3, 3, 1], mods.Select(m => m.Files.Count));
    }

    [Fact]
    public void Um_trio_guardado_desativado_vale_como_o_ligado()
    {
        var mod = Assert.Single(Find("Mod_P.utoc.disabled", "Mod_P.ucas.disabled", "Mod_P.pak.disabled"));
        Assert.Equal(("Mod_P", ModKind.Zen, 3), (mod.Id, mod.Kind, mod.Files.Count));

        // Com as duas cópias, vale a ligada.
        Assert.Equal(["Mod_P.pak"], Assert.Single(Find("Mod_P.pak.disabled", "Mod_P.pak")).Files.Select(f => f.Path));
    }

    [Fact]
    public void A_pasta_LogicMods_diz_que_o_mod_e_de_la() =>
        Assert.Equal(ModKind.LogicMod, Assert.Single(Find("SB/Content/Paks/LogicMods/DekCNS_P.utoc", "SB/Content/Paks/LogicMods/DekCNS_P.ucas", "SB/Content/Paks/LogicMods/DekCNS_P.pak")).Kind);

    [Fact]
    public void Um_mod_do_ue4ss_e_a_pasta_inteira_dele()
    {
        var mods = Find(
            "LEIAME.txt",
            "SB/Binaries/Win64/ue4ss/Mods/Sangue/enabled.txt", "SB/Binaries/Win64/ue4ss/Mods/Sangue/scripts/main.lua",
            "SB/Binaries/Win64/ue4ss/Mods/Luz/Scripts/main.lua", "SB/Binaries/Win64/ue4ss/Mods/Luz/Scripts/config.lua", "SB/Binaries/Win64/ue4ss/Mods/Luz/extras/Scripts/main.lua",
            "SB/Binaries/Win64/ue4ss/Mods/Nativo/dlls/main.dll",
            "SB/Binaries/Win64/ue4ss/Mods/Keybinds/Scripts/main.lua");

        Assert.Equal(["Keybinds", "Luz", "Nativo", "Sangue"], mods.Select(m => m.Name));
        Assert.All(mods, m => Assert.Equal(ModKind.Ue4ssLua, m.Kind));
        Assert.Equal([1, 3, 1, 2], mods.Select(m => m.Files.Count));
        Assert.Equal(["vem com o UE4SS", null, "mod em C++", null], mods.Select(m => (string?)m.Detail));
    }

    [Fact]
    public void Um_script_na_raiz_ganha_o_nome_do_download()
    {
        var mod = Assert.Single(Find("Scripts/main.lua", "enabled.txt"));
        Assert.Equal(("O download", "O download", "", 2), (mod.Id, mod.Name, mod.Folder, mod.Files.Count));
    }

    [Fact]
    public void Plugins_do_cps_e_dlls_carregadoras()
    {
        var cps = Find("SB/Binaries/Win64/winmm.dll", "SB/Binaries/Win64/CPS/CPS.dll", "SB/Binaries/Win64/CPS/Plugins/idle_camera.cps");
        Assert.Equal([("SB/Binaries/Win64/CPS/Plugins/idle_camera", "idle_camera.cps", ModKind.CpsPlugin, null), ("SB/Binaries/Win64/winmm", "winmm.dll", ModKind.DllProxy, "carregador do CPS")], cps.Select(m => (m.Id, m.Name, m.Kind, (string?)m.Detail)));

        var ue4ss = Assert.Single(Find("SB-UE4SS_v3.1.0-6/dwmapi.dll", "SB-UE4SS_v3.1.0-6/ue4ss/UE4SS.dll", "SB-UE4SS_v3.1.0-6/ue4ss/Mods/shared/UEHelpers/UEHelpers.lua"));
        Assert.Equal((ModKind.DllProxy, "carregador do UE4SS"), (ue4ss.Kind, ue4ss.Detail));
    }

    [Fact]
    public void O_que_esta_dentro_de_um_programa_e_parte_dele()
    {
        Assert.Empty(Find("StellarTool.exe", "dxgi.dll", "tools/retoc.exe", "Builder/vendor/helper/StellarSoulsOutfitRestore/Scripts/main.lua", "Builder/vendor/helper/StellarSoulsOutfitRestore/enabled.txt"));

        // Ao lado do programa, ou numa pasta Mods, é para instalar.
        Assert.Equal(["Luz"], Find("instalar.exe", "Luz/Scripts/main.lua").Select(m => m.Name));
        Assert.Equal(["Luz"], Find("instalar.exe", "ue4ss/Mods/Luz/Scripts/main.lua").Select(m => m.Name));
    }

    [Theory]
    [InlineData("é um programa (StellarTool.exe).", "tools/retoc.exe", "StellarTool.exe", "Qt6Core.dll")]
    [InlineData("só há outro arquivo compactado dentro (Principal.7z). Extraia-o para a pasta de downloads para ver o que há nele.", "leia.txt", "Principal.7z")]
    [InlineData("são configurações do jogo (Engine.ini), que não dá para instalar por aqui.", "Engine.ini")]
    [InlineData("são assets soltos, que o jogo só lê dentro de um pak.", "SB/Content/Local/Data/EffectTable.uasset", "SB/Content/Local/Data/EffectTable.uexp")]
    [InlineData("só há um arquivo de texto ou imagem (ReadMe.txt).", "ReadMe.txt")]
    [InlineData("só há textos e imagens.", "ReadMe.txt", "antes.png")]
    [InlineData("não reconheci nenhum nos 4 arquivos dele (.png, .json, .ttf).", "a.png", "b.png", "skin.json", "fonte.ttf")]
    [InlineData("não há nenhum arquivo dentro.")]
    public void Sem_nenhum_mod_diz_o_que_o_download_e(string expected, params string[] files)
    {
        Assert.Empty(Find(files));
        Assert.Equal(expected, ArchivedModFinder.DescribeOther(Entries(files)));
    }

    private static IReadOnlyList<FoundMod> Find(params string[] files) => ArchivedModFinder.Find(Entries(files), "O download");

    private static List<ArchivedFile> Entries(string[] files) => [.. files.Select(f => new ArchivedFile(f, 10, null) { IsArchive = f.EndsWith(".7z", StringComparison.Ordinal) })];
}

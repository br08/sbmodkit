using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Scanner;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;

namespace SbModKit.Tests.Scanner;

/// <summary>Varredura de uma instalação montada em pasta temporária, sem mods em container.</summary>
public sealed class GameScannerTests : IDisposable
{
    private readonly GameFixture _fixture;
    private readonly TempDirectory _root = new(Path.GetTempPath(), "sbmodkit-instalacao");
    private readonly GameLayout _game;

    public GameScannerTests(GameFixture fixture)
    {
        _fixture = fixture;
        _game = new GameLayout(_root.Path);
    }

    public void Dispose() => _root.Dispose();

    [Fact]
    public async Task Trio_incompleto_fica_desligado_e_gera_aviso()
    {
        Write(_game.Mods, "Pasta/SemUtoc_P.ucas", "SemUtoc_P.pak");
        Write(_game.Mods, "SemUcas_P.utoc", "SemUcas_P.pak");
        File.Delete(Path.Combine(_game.Mods, "SemUtoc_P.pak"));

        var inventory = await ScanAsync();

        Assert.Equal(2, inventory.Mods.Count);
        Assert.All(inventory.Mods, m => Assert.False(m.Enabled));
        Assert.Contains(inventory.Warnings, w => w.Subject == "SemUcas_P" && w.Message.Contains("falta o .ucas"));
        Assert.Contains(inventory.Warnings, w => w.Subject == "Pasta/SemUtoc_P" && w.Message.Contains("falta o .utoc"));
    }

    [Fact]
    public async Task Mod_desativado_e_reconhecido_pelo_nome_de_sempre()
    {
        Write(_game.DisabledMods, "Pasta/Antigo_P.utoc.disabled", "Pasta/Antigo_P.ucas.disabled", "Pasta/Antigo_P.pak.disabled");

        var inventory = await ScanAsync();

        var mod = Assert.Single(inventory.Mods);
        Assert.Equal(("Pasta/Antigo_P", "Antigo_P", ModKind.Zen, false), (mod.Id, mod.Name, mod.Kind, mod.Enabled));
        Assert.Empty(inventory.Warnings);
    }

    [Fact]
    public async Task Mod_movido_para_desativados_sem_trocar_o_nome_gera_aviso()
    {
        Write(_game.DisabledMods, "Ainda_P.utoc", "Ainda_P.ucas", "Ainda_P.pak");

        Assert.Contains((await ScanAsync()).Warnings, w => w.Subject == "Ainda_P.pak" && w.Message.Contains("provavelmente ainda o carrega"));
    }

    [Fact]
    public async Task Zip_nas_pastas_de_mods_e_ignorado_sem_aviso()
    {
        // Quem joga desativa mods compactando-os, e o jogo não lê o que está dentro.
        Write(_game.Mods, "Desativado_P.zip", "Pasta/Outro.7z");
        Write(_game.DisabledMods, "Antigo.rar");
        Write(_game.LogicMods, "Velho.zip");

        var inventory = await ScanAsync();

        Assert.Empty(inventory.Mods);
        Assert.Empty(inventory.Warnings);
    }

    [Fact]
    public async Task Mod_com_disabled_no_nome_dentro_de_mods_sai_desligado()
    {
        Write(_game.Mods, "Pasta/Velho_P.utoc.disabled", "Pasta/Velho_P.ucas.disabled", "Pasta/Velho_P.pak.disabled");
        Write(_game.LogicMods, "Blueprint/Blueprint_P.pak.disabled");

        var mods = (await ScanAsync()).Mods.ToDictionary(m => m.Id);

        Assert.Equal(("Velho_P", ModKind.Zen, false, "com .disabled no nome"), (mods["Pasta/Velho_P"].Name, mods["Pasta/Velho_P"].Kind, mods["Pasta/Velho_P"].Enabled, mods["Pasta/Velho_P"].EnabledSource));
        Assert.Equal((ModKind.LogicMod, false), (mods["LogicMods/Blueprint/Blueprint_P"].Kind, mods["LogicMods/Blueprint/Blueprint_P"].Enabled));
    }

    [Fact]
    public async Task Copia_desativada_ao_lado_do_mod_ligado_e_outro_mod()
    {
        Write(_game.Mods, "Pasta/Duplo_P.pak", "Pasta/Duplo_P.pak.disabled");

        var mods = (await ScanAsync()).Mods;

        Assert.Equal(2, mods.Count);
        Assert.All(mods, m => Assert.Equal("Pasta/Duplo_P", m.Id));
        Assert.Equal(["Duplo_P.pak"], mods.Single(m => m.EnabledSource is null).Files.Select(Path.GetFileName));
        Assert.Equal(["Duplo_P.pak.disabled"], mods.Single(m => m.EnabledSource is not null).Files.Select(Path.GetFileName));
        Assert.False(mods.Single(m => m.EnabledSource is not null).Enabled);
    }

    [Fact]
    public async Task Mods_do_ue4ss_seguem_enabled_txt_depois_mods_txt()
    {
        Write(_game.Ue4ssMods, "Ligado/Scripts/main.lua", "Desligado/Scripts/main.lua", "Forcado/Scripts/main.lua", "Forcado/enabled.txt", "Ausente/Scripts/main.lua", "shared/util.lua");
        File.WriteAllText(Path.Combine(_game.Ue4ssMods, "mods.txt"), "Ligado : 1\nDesligado : 0\nForcado : 0\n; Comentado : 1\n");

        var mods = (await ScanAsync()).Mods.ToDictionary(m => m.Name);

        Assert.Equal(4, mods.Count);
        Assert.True(mods["Ligado"].Enabled);
        Assert.False(mods["Desligado"].Enabled);
        Assert.Equal(("enabled.txt", true), (mods["Forcado"].EnabledSource, mods["Forcado"].Enabled));
        Assert.False(mods["Ausente"].Enabled);
        Assert.All(mods.Values, m => Assert.Equal(ModKind.Ue4ssLua, m.Kind));
    }

    [Fact]
    public async Task Mods_do_ue4ss_saem_com_a_configuracao_e_as_teclas()
    {
        var folder = Path.Combine(_game.Ue4ssMods, "Luz");
        Directory.CreateDirectory(Path.Combine(folder, "Scripts"));
        File.WriteAllText(Path.Combine(folder, "Luz.cfg"), "Enabled=1\nTemperature=7500\n");
        File.WriteAllText(Path.Combine(folder, "Scripts", "main.lua"), "local Config = require(\"config\")\nRegisterKeyBindAsync(Key.F9, {}, function() end)\n");
        File.WriteAllText(Path.Combine(_game.Ue4ssMods, "mods.txt"), "Luz : 1");

        var mod = Assert.Single((await ScanAsync()).Mods);

        Assert.Equal(["Enabled = 1", "Temperature = 7500"], mod.Config!.Settings.Select(s => s.Text));
        Assert.Equal(["Luz.cfg"], mod.Config.Files);
        Assert.Equal("F9", ScriptText.KeysOf(mod.Config));
    }

    [Fact]
    public async Task Divergencia_entre_mods_txt_e_mods_json_gera_aviso()
    {
        Write(_game.Ue4ssMods, "Duvidoso/Scripts/main.lua");
        File.WriteAllText(Path.Combine(_game.Ue4ssMods, "mods.txt"), "Duvidoso : 1");
        File.WriteAllText(Path.Combine(_game.Ue4ssMods, "mods.json"), """[{ "mod_name": "Duvidoso", "mod_enabled": false }]""");

        var inventory = await ScanAsync();

        Assert.True(Assert.Single(inventory.Mods).Enabled);
        Assert.Contains(inventory.Warnings, w => w.Subject == "ue4ss/Duvidoso");
    }

    [Fact]
    public async Task Plugins_do_cps_e_dlls_carregadoras_entram_no_inventario()
    {
        Write(_game.CpsPlugins, "Camera.cps");
        Write(_game.Binaries, "winmm.dll", "dwmapi.dll", "CPS/CPS.dll", "steam_api64.dll");

        var mods = (await ScanAsync()).Mods.ToDictionary(m => m.Id);

        Assert.Equal(["CPS/Camera", "dll/dwmapi", "dll/winmm"], mods.Keys.Order());
        Assert.Equal("carregador do CPS", mods["dll/winmm"].Detail);
        Assert.Null(mods["dll/dwmapi"].Detail);
    }

    private Task<Inventory> ScanAsync()
    {
        _fixture.RequireTools();
        var build = new GameBuild(new string('0', 64), DateTimeOffset.UnixEpoch);
        return new GameScanner(_fixture.Retoc, _fixture.Repak, FileHasher.Instance).ScanAsync(_game, build, cancellation: TestContext.Current.CancellationToken);
    }

    private static void Write(string directory, params string[] files)
    {
        foreach (var file in files)
        {
            var path = Path.Combine(directory, file.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, file);
        }
    }
}

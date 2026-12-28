using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Scanner;
using SbModKit.Tests.Interface;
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
        Assert.Contains(inventory.Warnings, w => w.Subject == "SemUcas_P" && w.Message.ToString().Contains("falta o .ucas"));
        Assert.Contains(inventory.Warnings, w => w.Subject == "Pasta/SemUtoc_P" && w.Message.ToString().Contains("falta o .utoc"));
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

        Assert.Contains((await ScanAsync()).Warnings, w => w.Subject == "Ainda_P.pak" && w.Message.ToString().Contains("provavelmente ainda o carrega"));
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
    public async Task Pacote_gerado_e_reconhecido_pelo_manifesto_ligado_ou_desligado()
    {
        Write(_game.Mods, "Combate/00_Junto_P.pak", "Combate/Vizinho_P.pak", "Editado/AiO_edited_P.pak", "Outro/Outro_P.pak", "Outro/manifest.json", "Solto/Solto_P.pak");
        Write(_game.DisabledMods, "Traje/Traje_P.pak.disabled");
        Save(PackageKind.Merge, "00_Junto_P", _game.Mods, "Combate", BuildManifest.FileName);
        Save(PackageKind.Edit, "AiO_edited_P", _game.Mods, "Editado", BuildManifest.FileName);
        // O de um pacote desligado também leva o final que o desativa.
        Save(PackageKind.Merge, "Traje_P", _game.DisabledMods, "Traje", BuildManifest.FileName + GameLayout.DisabledSuffix);

        var mods = (await ScanAsync()).Mods.ToDictionary(m => m.Name);

        Assert.Equal((PackageKind.Merge, true), (mods["00_Junto_P"].GeneratedAs, mods["00_Junto_P"].Enabled));
        Assert.Equal((PackageKind.Merge, false), (mods["Traje_P"].GeneratedAs, mods["Traje_P"].Enabled));
        Assert.Equal(PackageKind.Edit, mods["AiO_edited_P"].GeneratedAs);
        // Os mods de que cada um foi feito, com o que permite achá-los depois.
        Assert.All(["00_Junto_P", "Traje_P"], name => Assert.Equal([new PackageInput("A_P", "f-A_P", null), new PackageInput("B_P", "f-B_P", null)], mods[name].MadeFrom));
        Assert.Empty(mods["Vizinho_P"].MadeFrom);
        // Um mod na pasta de um pacote não é ele, e o manifest.json de outro programa não diz nada.
        Assert.All(["Vizinho_P", "Outro_P", "Solto_P"], name => Assert.Null(mods[name].GeneratedAs));

        static void Save(PackageKind kind, string package, params string[] path) => Samples.Manifest(package, kind, Samples.Build, "A_P", "B_P").Save(Path.Combine(path));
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

    /// <summary>Sem o BPModLoaderMod, nenhum mod de LogicMods é carregado: apagá-lo não é apagar um mod.</summary>
    [Fact]
    public async Task O_que_vem_com_o_ue4ss_nao_pode_ser_apagado()
    {
        Write(_game.Ue4ssMods, "BPModLoaderMod/Scripts/main.lua", "Keybinds/Scripts/main.lua", "Luz/Scripts/main.lua");
        File.WriteAllText(Path.Combine(_game.Ue4ssMods, "mods.txt"), "BPModLoaderMod : 1\nKeybinds : 1\nLuz : 1");

        var mods = (await ScanAsync()).Mods;

        Assert.Equal(["Luz"], mods.Where(m => m.CanDelete).Select(m => m.Name));
        Assert.Equal(["BPModLoaderMod", "Keybinds"], mods.Where(m => m.IsPartOfLoader).Select(m => m.Name).Order());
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

    [Fact]
    public async Task Scripts_plugins_e_DLLs_tambem_levam_o_nome_da_pagina_mas_so_pelo_conteudo()
    {
        var downloads = Directory.CreateDirectory(_root.Combine("Downloads")).FullName;
        Archives.Write(Path.Combine(downloads, "Luz.zip"), "zip", ("Luz/Scripts/main.lua", "print('luz')"u8.ToArray()), ("Luz/enabled.txt", []));
        Archives.Write(Path.Combine(downloads, "Camera.zip"), "zip", ("camera.cps", [9, 9]));
        // Uma versão antiga do UE4SS: o Keybinds instalado é igual ao dela, e mesmo assim não é "o UE4SS".
        Archives.Write(Path.Combine(downloads, "UE4SS.zip"), "zip", ("Mods/Keybinds/Scripts/main.lua", "print('teclas')"u8.ToArray()));
        WriteText(Path.Combine(_game.Ue4ssMods, "mods.txt"), "Keybinds : 1");
        WriteText(Path.Combine(_game.Ue4ssMods, "Luz", "Scripts", "main.lua"), "print('luz')");
        WriteText(Path.Combine(_game.Ue4ssMods, "Luz", "enabled.txt"), "");
        WriteText(Path.Combine(_game.Ue4ssMods, "Meu", "Scripts", "main.lua"), "print('feito em casa')");
        // O enabled.txt vazio é igual ao do download, e não quer dizer nada.
        WriteText(Path.Combine(_game.Ue4ssMods, "Meu", "enabled.txt"), "");
        WriteText(Path.Combine(_game.Ue4ssMods, "Keybinds", "Scripts", "main.lua"), "print('teclas')");
        Directory.CreateDirectory(_game.CpsPlugins);
        File.WriteAllBytes(Path.Combine(_game.CpsPlugins, "camera.cps"), [9, 9]);
        var pages = new FakePages { ["Luz.zip"] = new NexusPage(3972, "Character Light"), ["Camera.zip"] = new NexusPage(11, "Free Camera"), ["UE4SS.zip"] = new NexusPage(1, "UE4SS") };

        var mods = (await ScanAsync(downloads, pages)).Mods.ToDictionary(m => m.Name);

        Assert.Equal(("Character Light", "Character Light"), (mods["Luz"].Title, mods["Luz"].Label));
        Assert.Equal("Free Camera", mods.Values.Single(m => m.Kind == ModKind.CpsPlugin).Title);
        Assert.Null(mods["Meu"].Archive);
        Assert.Equal("Keybinds", mods["Keybinds"].Title);

        static void WriteText(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }
    }

    private Task<Inventory> ScanAsync(string? downloads = null, INexusPages? pages = null)
    {
        _fixture.RequireTools();
        var build = new GameBuild(new string('0', 64), DateTimeOffset.UnixEpoch);
        return new GameScanner(_fixture.Retoc, _fixture.Repak, FileHasher.Instance, pages: pages).ScanAsync(_game, build, downloads, cancellation: TestContext.Current.CancellationToken);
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

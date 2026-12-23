using System.Text;
using SbModKit.Core.Domain;
using SbModKit.Scanner;

namespace SbModKit.Tests.Scanner;

/// <summary>A configuração e as teclas dos mods do UE4SS, lidas sem executar nenhum script, nos formatos vistos nos mods de verdade.</summary>
public class ScriptConfigReaderTests
{
    private static ScriptConfig Read(params (string Path, string Text)[] files) =>
        ScriptConfigReader.Read([.. files.Select(f => (f.Path, Encoding.UTF8.GetBytes(f.Text)))]);

    [Fact]
    public void Ini_com_secao_e_cfg_sem_secao_viram_configuracoes_com_o_comentario_de_cima()
    {
        var config = Read(
            ("JiggleControl.ini", "; Cabeçalho solto\n\n[JiggleControl]\n; De 25 a 100\nMotionUpdateIntervalMs=44\nEnableMotion=true\n"),
            ("Luz.cfg", "Enabled=1\r\nTemperature = 7500\r\n"),
            ("enabled.txt", ""),
            ("Scripts/main.lua", "print('oi')"));

        Assert.Equal(
            [
                ("JiggleControl.ini", 5, "JiggleControl", "MotionUpdateIntervalMs", "44", "De 25 a 100"),
                ("JiggleControl.ini", 6, "JiggleControl", "EnableMotion", "true", null),
                ("Luz.cfg", 1, null, "Enabled", "1", null),
                ("Luz.cfg", 2, null, "Temperature", "7500", null),
            ],
            config.Settings.Select(s => (s.File, s.Line, s.Section, s.Name, s.Value, s.Comment)));
        Assert.Equal(["JiggleControl.ini", "Luz.cfg"], config.Files);
    }

    [Fact]
    public void Lua_so_de_valores_le_campos_textos_numeros_e_comentarios()
    {
        var config = Read(("Scripts/config.lua", """
            -- ####################
            local Config = {} -- DO NOT REMOVE THIS LINE

            -- Tecla da janela.
            -- Letras, algarismos ou Num0-Num9.
            Config.KeyforUI = "N"
            Config.Delay = 0.05 -- em segundos
            Config.Angle = -10
            Config.Logging = false
            Config.Path = nil

            return Config
            """), ("Scripts/main.lua", "local Config = require(\"config\")\nfunction Start() end"));

        Assert.Equal(
            [
                ("Config.KeyforUI", "\"N\"", "Tecla da janela. Letras, algarismos ou Num0-Num9."),
                ("Config.Delay", "0.05", "em segundos"),
                ("Config.Angle", "-10", null),
                ("Config.Logging", "false", null),
                ("Config.Path", "nil", null),
            ],
            config.Settings.Select(s => (s.Name, s.Value, s.Comment)));
        Assert.All(config.Settings, s => Assert.Equal("Scripts/config.lua", s.File));
    }

    [Fact]
    public void Tabela_devolvida_vira_nomes_com_ponto_e_as_listas_ficam_como_valor()
    {
        var config = Read(("Scripts/Profiles/Default.lua", """
            return {
                MenuKey = "F6", -- abre a janela
                Classes = { "Character", "Pawn" },
                Vazia = {},
                ["Breast"] = {
                    MaxDisplacement = 2.10,
                    bLimit = true,
                },
                [[texto]] == nil and 1,
            }
            """));
        Assert.Empty(config.Settings);

        config = Read(("Scripts/Profiles/Default.lua", """
            return {
                MenuKey = "F6", -- abre a janela
                Classes = { "Character", "Pawn" },
                Vazia = {},
                ["Breast"] = {
                    MaxDisplacement = 2.10,
                    bLimit = true,
                },
            }
            """));

        Assert.Equal(
            [("MenuKey", "\"F6\"", "abre a janela"), ("Classes", "{ \"Character\", \"Pawn\" }", null), ("Vazia", "{}", null), ("Breast.MaxDisplacement", "2.10", null), ("Breast.bLimit", "true", null)],
            config.Settings.Select(s => (s.Name, s.Value, s.Comment)));
    }

    [Fact]
    public void O_topo_do_script_so_conta_com_um_comentario_que_fala_em_configuracao()
    {
        const string Settings = """
            local UEHelpers = require("UEHelpers")

            -- ============ SETTINGS ============

            -- SKIN_BLOOD: sangue na pele.
            local SKIN_BLOOD = true
            local BLOOD_COLOR = "red"
            local MENU = {
                KEY = Key.INS, -- antes era F9
                PAUSES_GAME = true,
            }
            local suitBlood = SKIN_BLOOD
            local LIMIT = 10
            local function Start() end
            """;
        var config = Read(("scripts/main.lua", Settings));

        Assert.Equal(["SKIN_BLOOD", "BLOOD_COLOR", "MENU.KEY", "MENU.PAUSES_GAME"], config.Settings.Select(s => s.Name));
        Assert.Equal("SKIN_BLOOD: sangue na pele.", config.Settings[0].Comment);
        Assert.Equal("antes era F9", config.Settings[2].Comment);

        // Sem o comentário, são constantes do próprio código, como o VerboseLogging dos mods que vêm com o UE4SS.
        Assert.Empty(Read(("Scripts/main.lua", Settings.Replace("-- ============ SETTINGS ============\n", ""))).Settings);
        // E um apelido de função não é valor.
        Assert.Empty(Read(("Scripts/main.lua", "-- config\nlocal GetPlayer = UEHelpers.GetPlayerController\nlocal X = 1")).Settings);
        // Com um arquivo de configuração, o topo do script não entra.
        Assert.Equal(["Enabled"], Read(("Scripts/main.lua", Settings), ("Luz.cfg", "Enabled=1")).Settings.Select(s => s.Name));
    }

    [Fact]
    public void Nada_e_executado_e_o_que_so_se_sabe_rodando_aparece_sem_valor()
    {
        var config = Read(("Scripts/config.lua", """
            local Config = {}
            Config.Home = os.getenv("HOME")
            Config.Total = 1 + 2
            Config.Name = "a" .. "b"
            Config.Ok = true
            return Config
            """));

        Assert.Equal([("Config.Home", null), ("Config.Total", null), ("Config.Name", null), ("Config.Ok", "true")], config.Settings.Select(s => (s.Name, s.Value)));
        Assert.Equal("Config.Total = (só dá para saber rodando o script)", config.Settings[1].Text);

        // Um arquivo com código não é de configuração, mesmo com valores.
        Assert.Empty(Read(("Scripts/settings.lua", "local X = 1\nlocal function f() os.execute('rm -rf /') end\nreturn { X = X }")).Settings);
        Assert.Empty(Read(("Scripts/settings.lua", "os.execute('rm -rf /')\nlocal X = 1")).Settings);
    }

    [Fact]
    public void Lua_que_nao_e_valido_nao_atrapalha_os_outros_arquivos()
    {
        var config = Read(("Scripts/config.lua", "local X = \"sem fim\n"), ("Luz.ini", "A=1"), ("Scripts/main.lua", "RegisterKeyBind(Key.F2, function() end)"));

        Assert.Equal(["A"], config.Settings.Select(s => s.Name));
        Assert.Equal(["F2"], config.Keys.Select(k => k.Key));
    }

    [Fact]
    public void Teclas_das_chamadas_escritas_direto_ou_por_uma_configuracao()
    {
        var config = Read(("Scripts/main.lua", """
            -- Teclas e outras configurações
            local TOGGLE = Key.F10
            local MENU = { KEY = Key.INS }
            local function Start() end
            RegisterKeyBind(Key.F9, function() end)
            RegisterKeyBindAsync(Key.OEM_FOUR, { ModifierKey.SHIFT, ModifierKey.CONTROL }, function() end)
            RegisterKeyBind(TOGGLE, function() end)
            RegisterKeyBind(MENU.KEY, function() end)
            RegisterKeyBind(Key.F1, {}, OnF1)
            RegisterKeyBind(Key.F2, OnF2)
            RegisterKeyBind(key, modifiers, function() end)
            -- RegisterKeyBind(Key.F12, function() end)
            print("RegisterKeyBind(Key.F11)")
            function RegisterKeyBind(Key, Callback) end
            """));

        Assert.Equal(
            [("F10", "", "TOGGLE"), ("INS", "", "MENU.KEY"), ("F9", "", null), ("OEM_FOUR", "CONTROL+SHIFT", null), ("F1", "", null), ("F2", "", null), (null, "", null)],
            config.Keys.Select(k => (k.Key, string.Join('+', k.Modifiers), k.Setting)));
        Assert.Equal("F10, Insert, F9, Ctrl+Shift+OEM_FOUR ([ no teclado americano), F1, F2 e outras que o script escolhe ao rodar", ScriptText.KeysOf(config));
    }

    [Fact]
    public void Teclas_pelo_nome_da_configuracao()
    {
        var config = Read(("Scripts/config.lua", """
            return {
                MenuKey = "F6",
                RefreshKey = "",
                KeyForUI = "Ctrl+N",
                CameraKey = "Num5",
                KeyCount = 5,
                Hotkey = "não é tecla",
                Title = "F7",
            }
            """));

        Assert.Equal([("F6", "", "MenuKey"), ("N", "CONTROL", "KeyForUI"), ("NUM_FIVE", "", "CameraKey")], config.Keys.Select(k => (k.Key, string.Join('+', k.Modifiers), k.Setting)));
        Assert.Equal(["F5"], Read(("Luz.ini", "[Teclas]\nToggleKey=F5\nOther=F6")).Keys.Select(k => k.Key));
    }

    [Fact]
    public void Tabela_de_teclas_com_modificadores_ao_lado_como_a_do_Keybinds()
    {
        var config = Read(("Scripts/main.lua", """
            --[[
                You can modify the configuration below.
            --]]
            Keybinds = {
                ["ObjectDumper"] = {["Key"] = Key.J, ["ModifierKeys"] = {ModifierKey.CONTROL}},
                ["DumpUSMAP"]    = {["Key"] = Key.NUM_SIX, ["ModifierKeys"] = {ModifierKey.CONTROL}},
            }
            local function RegisterKey(Name, Callable)
                RegisterKeyBindAsync(Keybinds[Name].Key, Keybinds[Name].ModifierKeys, Callable)
            end
            """));

        Assert.Equal(4, config.Settings.Count);
        // A chamada percorre a tabela lida, então não é uma tecla desconhecida.
        Assert.Equal(["Ctrl+J", "Ctrl+Num 6"], config.Keys.Select(k => k.Text));
        Assert.Equal("Keybinds.ObjectDumper.Key", config.Keys[0].Setting);
    }

    [Fact]
    public void A_mesma_tecla_lida_de_dois_jeitos_fica_uma_vez_so()
    {
        var config = Read(("Scripts/main.lua", "-- config\nlocal TOGGLE = Key.F10\nRegisterKeyBind(TOGGLE, function() end)\nRegisterKeyBind(Key.F10, function() end)"));

        var key = Assert.Single(config.Keys);
        Assert.Equal("TOGGLE", key.Setting);
    }

    [Fact]
    public void A_impressao_digital_do_codigo_ignora_a_configuracao_e_nao_o_codigo()
    {
        var cfg = Read(("Luz.cfg", "Enabled=1"), ("Scripts/main.lua", "print(1)"));
        Assert.Equal(cfg.CodeFingerprint, Read(("Luz.cfg", "Enabled=0\nNovo=2"), ("Scripts/main.lua", "print(1)")).CodeFingerprint);
        Assert.NotEqual(cfg.CodeFingerprint, Read(("Luz.cfg", "Enabled=1"), ("Scripts/main.lua", "print(2)")).CodeFingerprint);

        var top = Read(("Scripts/main.lua", "-- settings\nlocal A = 1\nlocal function f() end"));
        Assert.Equal(top.CodeFingerprint, Read(("Scripts/main.lua", "-- settings\nlocal A = 2\nlocal function f() end")).CodeFingerprint);
        Assert.NotEqual(top.CodeFingerprint, Read(("Scripts/main.lua", "-- settings\nlocal A = 1\nlocal function g() end")).CodeFingerprint);
    }

    [Fact]
    public void Compara_com_o_download_quando_so_a_configuracao_muda()
    {
        var installed = Read(("Luz.cfg", "Enabled=1\nTemperature=7500\nVelha=3"), ("Scripts/main.lua", "print(1)"));
        var downloaded = Read(("Luz.cfg", "Enabled=0\nTemperature=7500\nNova=4"), ("Scripts/main.lua", "print(1)"));

        var changes = downloaded.ChangesFrom(installed);

        Assert.NotNull(changes);
        Assert.Equal(
            ["Enabled: 1 no instalado, 0 no download", "Velha: só no instalado, com 3", "Nova: só no download, com 4"],
            changes.Select(c => c.Text));
        Assert.Equal("só a configuração muda, em 3 valores: Enabled, Velha e Nova", ScriptText.ChangesOf(changes));
        Assert.Null(Read(("Luz.cfg", "Enabled=0"), ("Scripts/main.lua", "print(2)")).ChangesFrom(installed));
    }
}

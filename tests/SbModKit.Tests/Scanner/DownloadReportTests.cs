using SbModKit.Core;
using SbModKit.Core.Domain;

namespace SbModKit.Tests.Scanner;

/// <summary>Como cada mod de um download está na instalação, e as frases que dizem isso.</summary>
public class DownloadReportTests
{
    private const string Effects = "/Game/Local/Data/EffectTable";
    private const string Skills = "/Game/Local/Data/SkillResultTable";
    private const string Hair = "/Game/Art/Hair";

    [Fact]
    public void Reconhece_o_mod_instalado_pelo_conteudo_e_outra_versao_pelo_nome()
    {
        var inventory = Inventory(
            Mod("Renomeado/1_Azul_P", "azul", [Hair]),
            Mod("Escudo_P", "escudo", [Effects], enabled: false),
            Mod("Dano_P", "dano antigo", [Skills]),
            Mod("ue4ss/Luz", "luz antiga", [], kind: ModKind.Ue4ssLua));
        var download = Download(
            Mod("Azul/Azul_P", "azul", [Hair]), Mod("Escudo_P", "escudo", [Effects]), Mod("Novo/dano_p", "dano novo", [Skills]), Mod("Outro_P", "outro", []),
            // O mesmo nome num mod de outro tipo não é outra versão dele.
            Mod("Luz_P", "luz em pak", []) with { Name = "Luz" });

        var inspected = Assert.Single(DownloadReport.Compare([download], inventory));

        Assert.Equal([InstallState.Installed, InstallState.Disabled, InstallState.Different, InstallState.Absent, InstallState.Absent], inspected.Mods.Select(m => m.State));
        Assert.Equal(["Renomeado/1_Azul_P", "Escudo_P", "Dano_P", null, null], inspected.Mods.Select(m => m.Installed?.Id));
        Assert.Equal(DownloadStatus.Partial, inspected.Status);
    }

    [Fact]
    public void Aponta_os_mods_ligados_que_trazem_os_mesmos_arquivos()
    {
        var shield = Mod("Escudo_P", "escudo", [Effects]);
        var overhaul = Mod("Combate_P", "combate", [Effects, Skills]);
        var inventory = Inventory(shield, overhaul, Mod("Velho_P", "velho", [Skills], enabled: false), Mod("AiO_P", "versão antiga", [Effects, Skills]));
        var download = Download(Mod("AiO_P", "versão nova", ["/game/local/data/effecttable", Skills, Skills]), Mod("Extra_P", "extra", [Effects]), Mod("Escudo_P", "escudo", [Effects]));

        var inspected = Assert.Single(DownloadReport.Compare([download], inventory));

        // Instalar esta versão do AiO substituiria a outra; o desligado não disputa nada; e maiúsculas não contam.
        Assert.Equal([("Combate_P", 2), ("Escudo_P", 1)], inspected.Mods[0].Rivals.Select(r => (r.Mod.Id, r.Count)));
        Assert.Equal([("AiO_P", 1), ("Combate_P", 1), ("Escudo_P", 1)], inspected.Mods[1].Rivals.Select(r => (r.Mod.Id, r.Count)));
        // Um que já está ligado é comparado na tela de mods.
        Assert.Empty(inspected.Mods[2].Rivals);
        Assert.Equal([("Escudo_P", 1), ("Extra_P", 1)], inspected.Mods[0].Siblings.Select(r => (r.Mod.Id, r.Count)));
        Assert.Equal(["Combate_P", "AiO_P", "Escudo_P"], inspected.Rivals.Select(r => r.Mod.Id));
    }

    [Fact]
    public void A_situacao_do_download_resume_a_dos_mods_dele()
    {
        var inventory = Inventory(Mod("A_P", "a", []), Mod("B_P", "b", [], enabled: false), Mod("C_P", "c antigo", []));
        ModPackage a = Mod("A_P", "a", []), b = Mod("B_P", "b", []), c = Mod("C_P", "c", []), d = Mod("D_P", "d", []), e = Mod("E_P", "e", []);

        Assert.Equal((DownloadStatus.Installed, "instalado"), Judge(a));
        Assert.Equal((DownloadStatus.Installed, "instalado, mas desligado"), Judge(b));
        Assert.Equal((DownloadStatus.Partial, "instalado com outro conteúdo"), Judge(c));
        Assert.Equal((DownloadStatus.Absent, "não instalado"), Judge(d));
        Assert.Equal((DownloadStatus.Installed, "todos instalados, 1 desligado"), Judge(a, b));
        Assert.Equal((DownloadStatus.Installed, "todos instalados, mas desligados"), Judge(b, b));
        Assert.Equal((DownloadStatus.Absent, "nenhum instalado"), Judge(d, e));
        Assert.Equal((DownloadStatus.Partial, "1 de 3 instalado"), Judge(a, d, e));
        Assert.Equal((DownloadStatus.Partial, "2 de 4 instalados, 1 desligado, 1 instalado com outro conteúdo"), Judge(a, b, c, d));
        Assert.Equal((DownloadStatus.NoMods, ""), Judge());
        Assert.Equal(DownloadStatus.Unreadable, Assert.Single(DownloadReport.Compare([Download() with { Problem = Message.Raw("está vazio") }], inventory)).Status);

        (DownloadStatus, string) Judge(params ModPackage[] mods)
        {
            var inspected = Assert.Single(DownloadReport.Compare([Download(mods)], inventory));
            return (inspected.Status, DownloadText.StateOf(inspected));
        }
    }

    [Fact]
    public void Script_com_os_mesmos_arquivos_e_outra_configuracao_e_o_mesmo_mod()
    {
        var installed = Script("ue4ss/Luz", "luz minha", Config("Enabled=1\nTemperature=7500", "print(1)"));
        var inventory = Inventory(installed, Script("ue4ss/Sangue", "sangue", Config("A=1", "print(9)")));
        var download = Download(
            Script("Luz", "luz do autor", Config("Enabled=0\nTemperature=7500", "print(1)")),
            Script("Sangue", "sangue novo", Config("A=1", "print(10)")));

        var inspected = Assert.Single(DownloadReport.Compare([download], inventory));

        Assert.Equal([InstallState.OtherSettings, InstallState.Different], inspected.Mods.Select(m => m.State));
        Assert.Equal(["Enabled: 1 no instalado, 0 no download"], inspected.Mods[0].Changes.Select(c => c.Text));
        Assert.Empty(inspected.Mods[1].Changes);
        Assert.Equal("todos instalados, 1 com outra configuração", DownloadText.StateOf(Assert.Single(DownloadReport.Compare([Download(download.Mods[0], Script("Sangue", "sangue", null))], inventory))));
        Assert.Equal("instalado, com outra configuração", DownloadText.StateOf(InstallState.OtherSettings));
        Assert.Equal(DownloadStatus.Installed, Assert.Single(DownloadReport.Compare([Download(download.Mods[0])], inventory)).Status);
    }

    [Fact]
    public void Aponta_as_teclas_que_um_mod_ligado_tambem_usa()
    {
        var light = Script("ue4ss/Luz", "luz", Config("", "RegisterKeyBind(Key.F9, function() end)\nRegisterKeyBind(Key.F10, function() end)"));
        var dumper = Script("ue4ss/Dumper", "dumper", Config("", "RegisterKeyBind(Key.F10, {ModifierKey.CONTROL}, function() end)"));
        var off = Script("ue4ss/Desligado", "desligado", Config("", "RegisterKeyBind(Key.F11, function() end)")) with { Enabled = false };
        var oldBlood = Script("ue4ss/Sangue", "sangue antigo", Config("", "RegisterKeyBind(Key.INS, function() end)"));
        var inventory = Inventory(light, dumper, off, oldBlood);
        var blood = Script("Sangue", "sangue novo", Config("", "RegisterKeyBind(Key.F10, function() end)\nRegisterKeyBind(Key.F11, function() end)\nRegisterKeyBind(Key.INS, function() end)\nRegisterKeyBind(k, m, f)"));

        var inspected = Assert.Single(DownloadReport.Compare([Download(blood, light)], inventory));

        // O Ctrl+F10 é outra tecla; o desligado não conta; e o Sangue instalado seria substituído por este.
        Assert.Equal(["F10 também é usada pelo Luz, que está ligado"], inspected.Mods[0].SharedKeys.Select(ScriptText.SharedOf));
        Assert.Empty(inspected.Mods[1].SharedKeys);
        Assert.Equal(["Luz"], inspected.SharedKeys.Select(s => s.Mod.Name));
        Assert.Equal([("Ctrl+F10", 1)], Inventory(light, dumper, Script("ue4ss/Outro", "o", Config("", "RegisterKeyBind(Key.F10, {ModifierKey.CONTROL}, f)"))).KeyClashes().Select(c => (c.Key.Text, c.Mods.Count - 1)));
        Assert.Empty(inventory.KeyClashes());
    }

    private static ScriptConfig Config(string cfg, string main) =>
        SbModKit.Scanner.ScriptConfigReader.Read([("Luz.cfg", System.Text.Encoding.UTF8.GetBytes(cfg)), ("Scripts/main.lua", System.Text.Encoding.UTF8.GetBytes(main))]);

    private static ModPackage Script(string id, string fingerprint, ScriptConfig? config) => Mod(id, fingerprint, [], kind: ModKind.Ue4ssLua) with { Config = config };

    [Fact]
    public void As_frases_contam_os_mods_de_cada_tipo()
    {
        var download = Assert.Single(DownloadReport.Compare(
            [Download(Mod("A_P", "a", []), Mod("B_P", "b", [], kind: ModKind.LegacyPak), Mod("C", "c", [], kind: ModKind.Ue4ssLua), Mod("d.cps", "d", [], kind: ModKind.CpsPlugin))], Inventory()));

        Assert.Equal("2 mods em pak, 1 mod do UE4SS, 1 plugin do CPS", DownloadText.ContentsOf(download));
    }

    [Fact]
    public void Nomes_repetidos_contam_como_um()
    {
        SharedFiles Shared(string id) => new(Mod(id, id, []), 1);
        Assert.Equal("A_P", DownloadText.NamesOf([Shared("A_P")]));
        Assert.Equal("A_P e B_P", DownloadText.NamesOf([Shared("A_P"), Shared("B_P")]));
        Assert.Equal("Alça_P (×2), B_P, C_P e mais 1", DownloadText.NamesOf([Shared("Azul/Alça_P"), Shared("Rosa/Alça_P"), Shared("B_P"), Shared("C_P"), Shared("D_P")]));
    }

    [Theory]
    [InlineData(955, "955 bytes")]
    [InlineData(2057, "2 KB")]
    [InlineData(1_930_372, "1,8 MB")]
    [InlineData(248_230_761, "237 MB")]
    [InlineData(3_250_000_000, "3 GB")]
    public void Tamanhos_com_virgula(long bytes, string expected) => Assert.Equal(expected, DownloadText.SizeOf(bytes));

    private static Download Download(params ModPackage[] mods) => new()
    {
        File = "/baixados/Mod.zip", Size = 10, SavedAt = DateTimeOffset.UnixEpoch, Title = "Mod", Archive = new SourceArchive("Mod.zip", null, null), Mods = mods,
    };

    private static Inventory Inventory(params ModPackage[] mods) => new(new GameLayout("/jogo"), new GameBuild(new string('0', 64), DateTimeOffset.UnixEpoch), mods, []);

    private static ModPackage Mod(string id, string fingerprint, string[] assets, bool enabled = true, ModKind kind = ModKind.Zen) => new()
    {
        Id = id,
        Name = id[(id.LastIndexOf('/') + 1)..],
        Folder = "/jogo",
        Kind = kind,
        Files = [],
        Fingerprint = fingerprint,
        Enabled = enabled,
        Assets = [.. assets.Select(a => new ProvidedAsset(a, a, 1, "DataTable", true, 0, false))],
    };
}

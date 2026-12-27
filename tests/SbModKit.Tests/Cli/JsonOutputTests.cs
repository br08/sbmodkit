using System.Text;
using System.Text.Json;
using SbModKit.Cli;
using SbModKit.Cli.Commands;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Scanner;

namespace SbModKit.Tests.Cli;

/// <summary>O JSON que <c>sbmod scan</c> e <c>sbmod downloads</c> imprimem com <c>--json</c>.</summary>
public class JsonOutputTests
{
    [Fact]
    public void O_scan_descreve_a_tecla_que_dois_mods_usam()
    {
        var clash = Assert.Single(Scan(Script("Luz", CtrlF10), Script("Dumper", CtrlF10)).GetProperty("keyClashes").EnumerateArray());

        AssertCtrlF10(clash);
        Assert.Equal(["Luz", "Dumper"], clash.GetProperty("mods").EnumerateArray().Select(m => m.GetString()));
    }

    [Fact]
    public void O_scan_sem_tecla_repetida_tambem_sai_em_JSON()
    {
        var scan = Scan(Script("Luz", CtrlF10));

        Assert.Equal(0, scan.GetProperty("keyClashes").GetArrayLength());
        Assert.Equal("Luz", Assert.Single(scan.GetProperty("mods").EnumerateArray()).GetProperty("id").GetString());
    }

    [Fact]
    public void O_downloads_descreve_a_tecla_que_um_mod_ligado_tambem_usa()
    {
        var shared = Assert.Single(Downloaded(Script("Sangue", CtrlF10), Script("Luz", CtrlF10)).GetProperty("sharedKeys").EnumerateArray());

        AssertCtrlF10(shared);
        Assert.Equal("Luz", shared.GetProperty("mod").GetString());
    }

    [Fact]
    public void O_downloads_sem_tecla_repetida_tambem_sai_em_JSON()
    {
        var mod = Downloaded(Script("Sangue", CtrlF10));

        Assert.Equal("Sangue", mod.GetProperty("id").GetString());
        Assert.False(mod.TryGetProperty("sharedKeys", out _));
    }

    [Fact]
    public void O_scan_diz_o_nome_do_mod_na_pagina_do_Nexus_sem_trocar_o_do_arquivo()
    {
        var mod = Assert.Single(Scan(Script("Luz", CtrlF10) with { Archive = new SourceArchive("a.zip", null, 3972) { PageName = "Character Light" } }).GetProperty("mods").EnumerateArray());

        Assert.Equal(("Luz", "Character Light"), (mod.GetProperty("name").GetString(), mod.GetProperty("archive").GetProperty("pageName").GetString()));
        Assert.False(mod.TryGetProperty("title", out _));
    }

    [Fact]
    public void O_scan_diz_o_nome_que_o_usuario_deu_sem_trocar_o_do_arquivo()
    {
        var mods = Scan(Script("Luz", CtrlF10) with { CustomName = "Luz na Eve" }, Script("Outro", CtrlF10)).GetProperty("mods").EnumerateArray().ToList();

        Assert.Equal(("Luz", "Luz na Eve"), (mods[0].GetProperty("name").GetString(), mods[0].GetProperty("customName").GetString()));
        Assert.False(mods[1].TryGetProperty("customName", out _));
        Assert.False(mods[0].TryGetProperty("knownName", out _));
    }

    private const string CtrlF10 = "RegisterKeyBind(Key.F10, {ModifierKey.CONTROL}, function() end)";

    /// <summary>A tecla tem os mesmos nomes que em <c>config.keys</c>, e mais o texto que se mostra a quem lê.</summary>
    private static void AssertCtrlF10(JsonElement key)
    {
        Assert.Equal("Ctrl+F10", key.GetProperty("text").GetString());
        Assert.Equal("F10", key.GetProperty("key").GetString());
        Assert.Equal(["CONTROL"], key.GetProperty("modifiers").EnumerateArray().Select(m => m.GetString()));
    }

    private static JsonElement Scan(params ModPackage[] mods) => Parse(ScanCommand.ToJson(Inventory(mods)));

    private static JsonElement Downloaded(ModPackage mod, params ModPackage[] installed)
    {
        var download = new Download
        {
            File = "/baixados/Mod.zip", Size = 10, SavedAt = DateTimeOffset.UnixEpoch, Title = "Mod", Archive = new SourceArchive("Mod.zip", null, null), Mods = [mod],
        };
        var report = new DownloadReport("/baixados", DownloadReport.Compare([download], Inventory(installed)), []);
        var json = Parse(DownloadsCommand.ToJson(report, report.Downloads));
        return Assert.Single(Assert.Single(json.GetProperty("downloads").EnumerateArray()).GetProperty("mods").EnumerateArray());
    }

    private static JsonElement Parse(object value)
    {
        using var json = JsonDocument.Parse(CliContext.ToJsonText(value));
        return json.RootElement.Clone();
    }

    private static Inventory Inventory(params ModPackage[] mods) => new(new GameLayout("/jogo"), new GameBuild(new string('0', 64), DateTimeOffset.UnixEpoch), mods, []);

    private static ModPackage Script(string id, string main) => new()
    {
        Id = id,
        Name = id,
        Folder = "/jogo",
        Kind = ModKind.Ue4ssLua,
        Files = [],
        Fingerprint = id,
        Enabled = true,
        Config = ScriptConfigReader.Read([("Scripts/main.lua", Encoding.UTF8.GetBytes(main))]),
    };
}

using Microsoft.Data.Sqlite;
using SbModKit.Cache;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Scanner;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;

namespace SbModKit.Tests.Scanner;

/// <summary>O que há dentro dos downloads, lido com as ferramentas de verdade, em mods feitos na hora.</summary>
public sealed class DownloadScannerTests : IDisposable
{
    private const string Effects = "/Game/Local/Data/EffectTable";
    private const string Skills = "/Game/Local/Data/SkillResultTable";

    private readonly GameFixture _fixture;
    private readonly TempDirectory _root = new(Path.GetTempPath(), "sbmodkit-baixados");
    private readonly string _downloads;
    private readonly CacheDatabase _database;

    public DownloadScannerTests(GameFixture fixture)
    {
        fixture.RequireTools();
        _fixture = fixture;
        _downloads = Directory.CreateDirectory(_root.Combine("Downloads")).FullName;
        _database = new CacheDatabase(_root.Combine("cache", "cache.db"));
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        _root.Dispose();
    }

    [Fact]
    public async Task Le_os_mods_de_cada_formato_sem_mexer_na_pasta()
    {
        var blue = await SyntheticMod.CreateAsync(_fixture.Retoc, "Azul_P", 1, Effects);
        var pink = await SyntheticMod.CreateAsync(_fixture.Retoc, "Rosa_P", 2, Effects, Skills);
        var sprint = await SyntheticMod.CreateAsync(_fixture.Retoc, "Corrida_P", 3, "/Game/Mods/Corrida_P/ModActor");
        var old = await SyntheticMod.CreateLegacyAsync(_fixture.Repak, "Antigo_P", Skills);
        Archives.Write(Download("Cores-77-1-0-1755820800.7z"), "7z", [.. blue.In("Azul"), .. pink.In("Rosa"), ("Azul/foto.png", [1])]);
        Archives.Write(Download("Corrida.rar"), "rar", sprint);
        Archives.Write(Download("Luz 3972 4 2026-10-17T18-42Z GexC8iZpo.zip"), "zip", ("Luz/Scripts/main.lua", "print(1)"u8.ToArray()), ("Luz/enabled.txt", []));
        Archives.Write(Download("Velho.zip"), "zip-lzma", old);
        File.WriteAllText(Download("anotações.txt"), "não é um download");
        var before = Snapshot();

        var found = (await Scanner().ScanAsync(_downloads, Cancellation)).ToDictionary(d => d.Title);

        Assert.Equal(["Cores", "Corrida", "Luz", "Velho"], found.Keys.Order());
        Assert.All(found.Values, d => Assert.Equal((null, null), (d.Problem, d.Note)));
        Assert.Equal((77, "2025-08-22"), (found["Cores"].Archive.NexusId, found["Cores"].Archive.PublishedAt?.ToString("yyyy-MM-dd", null)));
        Assert.Equal(["Azul/Azul_P", "Rosa/Rosa_P"], found["Cores"].Mods.Select(m => m.Id));
        Assert.Equal([Effects, Skills], found["Cores"].Mods[1].Assets.Select(a => a.GamePath).Order());
        Assert.Equal(["Azul/foto.png"], found["Cores"].Others.Select(f => f.Path));
        Assert.All(found["Cores"].Mods, m => Assert.Equal((ModKind.Zen, false, found["Cores"].File), (m.Kind, m.Enabled, m.Folder)));
        // O pak tem o nome da pasta do Blueprint: é assim que o UE4SS o acha.
        Assert.Equal(ModKind.LogicMod, Assert.Single(found["Corrida"].Mods).Kind);
        Assert.Equal((ModKind.Ue4ssLua, "Luz", 2), (found["Luz"].Mods[0].Kind, found["Luz"].Mods[0].Name, found["Luz"].Mods[0].Files.Count));
        Assert.Equal((ModKind.LegacyPak, Skills), (found["Velho"].Mods[0].Kind, Assert.Single(found["Velho"].Mods[0].Assets).GamePath));
        Assert.Equal(before, Snapshot());
        Assert.Empty(Directory.EnumerateFileSystemEntries(_root.Combine("cache", "tmp")));
    }

    [Fact]
    public async Task A_impressao_digital_e_a_mesma_do_mod_instalado()
    {
        var trio = await SyntheticMod.CreateAsync(_fixture.Retoc, "Azul_P", 1, Effects);
        (string Name, byte[] Content)[] script = [("Luz/Scripts/main.lua", "print(1)"u8.ToArray()), ("Luz/Scripts/a/b.lua", [2]), ("Luz/Scripts/a-b.lua", [3])];
        Archives.Write(Download("Azul.zip"), "zip", trio.In("qualquer pasta"));
        Archives.Write(Download("Luz.7z"), "7z", script);
        Archives.Write(Download("Camera.zip"), "zip", ("SB/Binaries/Win64/CPS/Plugins/camera.cps", [9, 9]));
        var game = new GameLayout(_root.Combine("jogo"));
        Install(game.Mods, trio);
        Install(game.Ue4ssMods, [.. script, ("mods.txt", "Luz : 1"u8.ToArray())]);
        Install(game.CpsPlugins, ("camera.cps", [9, 9]));

        var installed = await new GameScanner(_fixture.Retoc, _fixture.Repak, FileHasher.Instance).ScanAsync(game, new GameBuild(new string('0', 64), DateTimeOffset.UnixEpoch), _downloads, Cancellation);
        var downloads = await Scanner().ScanAsync(_downloads, Cancellation);

        Assert.Equal(3, installed.Mods.Count);
        Assert.Equal(installed.Mods.Select(m => m.Fingerprint).Order(), downloads.SelectMany(d => d.Mods).Select(m => m.Fingerprint).Order());
        Assert.All(DownloadReport.Compare(downloads, installed), d => Assert.Equal(DownloadStatus.Installed, d.Status));
        // O mod instalado também é ligado ao arquivo que o trouxe, seja qual for o formato.
        Assert.Equal("Azul.zip", installed.Mods.Single(m => m.Name == "Azul_P").Archive?.FileName);
    }

    [Fact]
    public async Task A_configuracao_do_script_e_lida_no_download_e_comparada_com_a_instalada()
    {
        (string Name, byte[] Content)[] script = [("Luz/Scripts/main.lua", "RegisterKeyBind(Key.F9, function() end)"u8.ToArray()), ("Luz/Luz.cfg", "Enabled=0\nTemperature=6500"u8.ToArray())];
        var file = Download("Luz 3972 4 2026-10-17T18-42Z GexC8iZpo.zip");
        Archives.Write(file, "zip", script);
        var game = new GameLayout(_root.Combine("jogo"));
        Install(game.Ue4ssMods, [script[0], ("Luz/Luz.cfg", "Enabled=1\nTemperature=6500"u8.ToArray()), ("mods.txt", "Luz : 1"u8.ToArray())]);

        var installed = await new GameScanner(_fixture.Retoc, _fixture.Repak, FileHasher.Instance).ScanAsync(game, new GameBuild(new string('0', 64), DateTimeOffset.UnixEpoch), _downloads, Cancellation);
        var download = Assert.Single(await Scanner().ScanAsync(_downloads, Cancellation));

        var mod = Assert.Single(download.Mods);
        Assert.Equal(["Enabled = 0", "Temperature = 6500"], mod.Config!.Settings.Select(s => s.Text));
        Assert.Equal(["F9"], mod.Config.Keys.Select(k => k.Key));
        var inspected = Assert.Single(Assert.Single(DownloadReport.Compare([download], installed)).Mods);
        Assert.Equal(InstallState.OtherSettings, inspected.State);
        Assert.Equal(["Enabled: 1 no instalado, 0 no download"], inspected.Changes.Select(c => c.Text));

        // Da segunda vez, vem do cache, sem as ferramentas.
        var blind = new DownloadScanner(null!, null!, null, new ModIndex(_database, "jogo"), new ArchiveIndex(_database), _root.Combine("cache", "tmp"));
        Assert.Equal(mod.Config, Assert.Single(Assert.Single(await blind.ScanAsync(_downloads, Cancellation)).Mods).Config, new ConfigComparer());

        // Um guardado antes de o programa ler configurações é lido de novo.
        var index = new ArchiveIndex(_database);
        var saved = index.Find(new FileInfo(file))!;
        index.Save(new FileInfo(file), saved with { Mods = [.. saved.Mods!.Select(m => m with { Config = null })] });
        Assert.NotNull(Assert.Single(Assert.Single(await Scanner().ScanAsync(_downloads, Cancellation)).Mods).Config);
    }

    /// <summary>Compara pelo conteúdo: as listas dentro da configuração não são iguais por referência.</summary>
    private sealed class ConfigComparer : IEqualityComparer<ScriptConfig?>
    {
        public bool Equals(ScriptConfig? x, ScriptConfig? y) =>
            x is not null && y is not null && x.CodeFingerprint == y.CodeFingerprint && x.Settings.SequenceEqual(y.Settings) && x.Keys.Select(k => k.Identity).SequenceEqual(y.Keys.Select(k => k.Identity));

        public int GetHashCode(ScriptConfig? obj) => obj?.CodeFingerprint.GetHashCode() ?? 0;
    }

    [Fact]
    public async Task O_que_ja_foi_olhado_vem_do_cache_ate_o_arquivo_mudar()
    {
        var file = Download("Cores.zip");
        Archives.Write(file, "zip", await SyntheticMod.CreateAsync(_fixture.Retoc, "Azul_P", 1, Effects));
        var first = Assert.Single(await Scanner().ScanAsync(_downloads, Cancellation));

        // Sem as ferramentas: se fosse preciso ler de novo, falharia.
        var blind = new DownloadScanner(null!, null!, null, new ModIndex(_database, "jogo"), new ArchiveIndex(_database), _root.Combine("cache", "tmp"));
        var again = Assert.Single(await blind.ScanAsync(_downloads, Cancellation));
        Assert.Equal(first.Mods.SelectMany(m => m.Assets), again.Mods.SelectMany(m => m.Assets));

        Archives.Write(file, "zip", await SyntheticMod.CreateAsync(_fixture.Retoc, "Azul_P", 1, Effects, Skills));
        Assert.Equal(2, Assert.Single(Assert.Single(await Scanner().ScanAsync(_downloads, Cancellation)).Mods).Assets.Count);

        // Num jogo atualizado, o caminho de cada asset pode ser outro: os mods são lidos de novo.
        Assert.Equal(2, Assert.Single(Assert.Single(await Scanner("jogo novo").ScanAsync(_downloads, Cancellation)).Mods).Assets.Count);
    }

    [Fact]
    public async Task O_que_nao_da_para_ler_diz_o_motivo_e_nao_atrapalha_os_outros()
    {
        var trio = await SyntheticMod.CreateAsync(_fixture.Retoc, "Azul_P", 1, Effects);
        Archives.Write(Download("Bom.zip"), "zip", trio);
        File.WriteAllBytes(Download("Cortado.7z"), File.ReadAllBytes(Archives.Write(_root.Combine("inteiro.7z"), "7z", Archives.Sample))[..5000]);
        File.WriteAllText(Download("Pagina.rar"), "<html>404</html>");
        // A lista abre, mas o .utoc não confere.
        var bytes = File.ReadAllBytes(Archives.Write(_root.Combine("bom.rar"), "rar", ("Mod_P.utoc", Archives.Noise(50_000, 1)), ("Mod_P.ucas", [1]), ("Mod_P.pak", [1])));
        bytes[25_000] ^= 1;
        File.WriteAllBytes(Download("Danificado.rar"), bytes);
        // Um trio que as ferramentas não entendem não é um download estragado.
        Archives.Write(Download("Estranho.zip"), "zip", ("Mod_P.utoc", Archives.Noise(700, 1)), ("Mod_P.ucas", Archives.Noise(900, 2)), ("Mod_P.pak", trio.Single(f => f.Name.EndsWith(".pak", StringComparison.Ordinal)).Content));
        Archives.Write(Download("Incompleto.zip"), "zip", [.. trio.Where(f => !f.Name.EndsWith(".ucas", StringComparison.Ordinal))]);

        var found = (await Scanner().ScanAsync(_downloads, Cancellation)).ToDictionary(d => d.Title);

        Assert.Single(found["Bom"].Mods[0].Assets);
        Assert.Equal("está incompleto ou corrompido. Baixe-o de novo.", found["Cortado"].Problem);
        Assert.Equal("apesar do nome, não é um zip, 7z nem rar. Baixe-o de novo.", found["Pagina"].Problem);
        Assert.Equal("está incompleto ou corrompido. Baixe-o de novo.", found["Danificado"].Problem);
        Assert.Null(found["Estranho"].Problem);
        Assert.StartsWith("O retoc não conseguiu ler o container", Assert.Single(found["Estranho"].Mods).Detail);
        Assert.Equal("Trio incompleto: falta o .ucas. O jogo não carrega este mod.", Assert.Single(found["Incompleto"].Mods).Detail);
    }

    [Fact]
    public async Task Um_erro_do_disco_nao_atrapalha_os_outros_e_nao_fica_guardado()
    {
        Archives.Write(Download("Azul.zip"), "zip", await SyntheticMod.CreateAsync(_fixture.Retoc, "Azul_P", 1, Effects));
        Archives.Write(Download("Nota.zip"), "zip", ("leia.txt", [1]));
        var index = new ArchiveIndex(_database);
        // Onde iria a pasta temporária há um arquivo: nada pode ser extraído.
        var blocked = _root.Combine("ocupado");
        File.WriteAllText(blocked, "");
        var scanner = new DownloadScanner(_fixture.Retoc, _fixture.Repak, null, new ModIndex(_database, "jogo"), index, blocked);

        await Assert.ThrowsAnyAsync<IOException>(() => scanner.InspectAsync(new FileInfo(Download("Azul.zip")), Cancellation));

        // Já um erro só daquele arquivo fica nele.
        var locked = new FileInfo(Download("Azul.zip"));
        ArchiveCatalog.Read(locked, index);
        File.Move(locked.FullName, _root.Combine("sumiu.zip"));
        var missing = await Scanner().InspectAsync(locked, Cancellation);
        Assert.NotNull(missing.Problem);
        Assert.Null(index.Find(locked)!.Problem);
        Assert.Null(Assert.Single(await Scanner().ScanAsync(_downloads, Cancellation)).Problem);
    }

    [Fact]
    public async Task Download_e_os_mods_dele_levam_o_nome_da_pagina()
    {
        Archives.Write(Download("Luz 3972 4 2026-10-17T18-42Z GexC8iZpo.zip"), "zip", ("Luz/Scripts/main.lua", "print(1)"u8.ToArray()), ("Luz/enabled.txt", []));
        Archives.Write(Download("Solto.zip"), "zip", ("Solto/Scripts/main.lua", "print(2)"u8.ToArray()));
        var pages = new FakePages { ["Luz 3972 4 2026-10-17T18-42Z GexC8iZpo.zip"] = new NexusPage(3972, "Character Light") };

        var found = await Scanner(pages: pages).ScanAsync(_downloads, Cancellation);

        // O título continua sendo o do arquivo: é ele que dá nome ao que se instala.
        Assert.Equal([("Luz", "Character Light"), ("Solto", null)], found.OrderBy(d => d.Title).Select(d => (d.Title, d.Archive.PageName)));
        Assert.All(found, d => Assert.Equal(d.Archive.PageName, Assert.Single(d.Mods).PageName));
        var single = await Scanner(pages: pages).InspectAsync(new FileInfo(found.Single(d => d.Title == "Luz").File), Cancellation);
        Assert.Equal("Character Light", single.Archive.PageName);
        Assert.Equal(3, pages.Updated.Count);
    }

    [Fact]
    public async Task Uma_pasta_vazia_nao_tem_downloads() => Assert.Empty(await Scanner().ScanAsync(_downloads, Cancellation));

    private DownloadScanner Scanner(string build = "jogo", INexusPages? pages = null) =>
        new(_fixture.Retoc, _fixture.Repak, null, new ModIndex(_database, build), new ArchiveIndex(_database), _root.Combine("cache", "tmp"), pages: pages);

    private string Download(string name) => Path.Combine(_downloads, name);

    private List<(string, long, DateTime)> Snapshot() => [.. new DirectoryInfo(_downloads).EnumerateFileSystemInfos("*", SearchOption.AllDirectories).Select(f => (f.FullName, f is FileInfo file ? file.Length : 0, f.LastWriteTimeUtc)).Order()];

    private static void Install(string folder, params (string Name, byte[] Content)[] files)
    {
        foreach (var (name, content) in files)
        {
            var file = Path.Combine(folder, name);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, content);
        }
    }
}

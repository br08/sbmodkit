using Microsoft.Data.Sqlite;
using SbModKit.Cache;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Scanner;
using SbModKit.Tests.Interface;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;
using SbModKit.Workspace;

namespace SbModKit.Tests.Workspace;

/// <summary>Da pasta de downloads ao jogo, com as ferramentas de verdade, num jogo falso em pasta temporária.</summary>
public sealed class DownloadInstallerTests : IDisposable
{
    private const string Effects = "/Game/Local/Data/EffectTable";
    private const string Skills = "/Game/Local/Data/SkillResultTable";

    private readonly GameFixture _fixture;
    private readonly TempDirectory _root = new(Path.GetTempPath(), "sbmodkit-do-download");
    private readonly FakePages _pages = [];
    private readonly GameLayout _game;
    private readonly Installer _installer;
    private readonly GameScanner _scanner;
    private readonly DownloadScanner _reader;
    private readonly DownloadInstaller _downloads;

    public DownloadInstallerTests(GameFixture fixture)
    {
        fixture.RequireTools();
        _fixture = fixture;
        _game = new GameLayout(_root.Combine("Stellar Blade"));
        Directory.CreateDirectory(_game.Mods);
        Directory.CreateDirectory(_game.Ue4ssMods);
        File.WriteAllText(Path.Combine(_game.Ue4ssMods, "mods.txt"), "Keybinds : 1");
        Directory.CreateDirectory(Baixados);
        var database = new CacheDatabase(_root.Combine("cache", "cache.db"));
        var (index, archives) = (new ModIndex(database, "jogo"), new ArchiveIndex(database));
        _scanner = new GameScanner(fixture.Retoc, fixture.Repak, FileHasher.Instance, known: index, archives: archives, pages: _pages);
        _reader = new DownloadScanner(fixture.Retoc, fixture.Repak, null, index, archives, _root.Combine("cache", "tmp"), pages: _pages);
        _installer = new Installer(_game, FileHasher.Instance, _root.Combine("registros"));
        var imports = new ModImports(fixture.Retoc, new ImportStore(database), (mod, _) => Task.FromResult(mod));
        var advisor = new ToggleAdvisor(_game, _ => Task.FromResult<IPackageIndex>(new PackageIndex([])), (mod, _) => Task.FromResult(mod), imports.OfAsync);
        _downloads = new DownloadInstaller(_game, _installer, FileHasher.Instance, advisor, Store, _reader.InspectAsync, ScanAsync);
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private string Baixados => _root.Combine("baixados");

    private string Store => _root.Combine("cache", "instalando");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        _root.Dispose();
    }

    [Fact]
    public async Task Os_mods_de_um_download_sao_chamados_pelo_nome_da_pagina_e_pelo_do_arquivo_so_se_preciso()
    {
        var (blue, pink) = (await SyntheticMod.CreateAsync(_fixture.Retoc, "Azul_P", 1, Effects), await SyntheticMod.CreateAsync(_fixture.Retoc, "Rosa_P", 2, Skills));
        var single = Archives.Write(Path.Combine(Baixados, "KH-77-1-0-1755820800.zip"), "zip", blue);
        var several = Archives.Write(Path.Combine(Baixados, "Cores-78-1-0-1755820800.zip"), "zip", [.. blue.In("Azul"), .. pink.In("Rosa")]);
        (_pages["KH-77-1-0-1755820800.zip"], _pages["Cores-78-1-0-1755820800.zip"]) = (new NexusPage(77, "Cabelo Bonito"), new NexusPage(78, "Cores de Cabelo"));

        var one = await PlanAsync(single, ["Azul_P"]);
        Assert.Equal("Cabelo Bonito", Assert.Single(one.Mods).Label);
        Assert.Equal(["Cabelo Bonito"], one.Plan.Steps.Select(s => one.Names.Of(s.Mod)).Distinct());
        // A pasta tem o mesmo nome.
        Assert.Equal("Cabelo Bonito/Azul_P", one.Mods[0].Id);

        var another = await PlanAsync(several, ["Rosa/Rosa_P"]);
        Assert.Equal(("Cores de Cabelo (Rosa_P)", "Cores de Cabelo/Rosa_P"), (Assert.Single(another.Mods).Label, another.Mods[0].Id));
        Assert.Equal(["Cores de Cabelo (Rosa_P)"], another.Plan.Steps.Select(s => another.Names.Of(s.Mod)).Distinct());
    }

    [Theory]
    [InlineData("zip", "zip")]
    [InlineData("7z", "7z")]
    [InlineData("rar", "rar")]
    public async Task Instala_o_que_esta_em_cada_formato_igual_ao_do_download(string format, string extension)
    {
        var trio = await SyntheticMod.CreateAsync(_fixture.Retoc, "Azul_P", 1, Effects);
        var file = Archives.Write(Path.Combine(Baixados, $"Cabelo Azul-77-1-0-1755820800.{extension}"), format, [.. trio.In("Pasta"), ("Luz/Scripts/main.lua", [1, 2]), ("Luz/enabled.txt", []), ("leia.txt", [1])]);
        var (game, downloads) = (DiskMods.Snapshot(_game.Root), DiskMods.Snapshot(Baixados));

        var preview = await PlanAsync(file, ["Pasta/Azul_P", "Luz"]);
        // Só o cache mudou.
        Assert.Equal(game, DiskMods.Snapshot(_game.Root));
        Assert.Equal(["Azul_P/Azul_P", "Luz"], preview.Mods.Select(m => m.Id));
        Assert.Empty(preview.Rivals);
        Assert.Empty(preview.Notes);
        var record = _downloads.Execute(preview.Plan, preview.Plan.Code);

        foreach (var (name, content) in trio) Assert.Equal(content, File.ReadAllBytes(Path.Combine(_game.Mods, "Azul_P", name)));
        Assert.Equal([1, 2], File.ReadAllBytes(Path.Combine(_game.Ue4ssMods, "Luz", "Scripts", "main.lua")));
        Assert.True(File.Exists(Path.Combine(_game.Ue4ssMods, "Luz", "enabled.txt")));
        // O que foi extraído já não está no cache, e o download está como era.
        Assert.Empty(Directory.EnumerateFileSystemEntries(Store));
        Assert.Equal(downloads, DiskMods.Snapshot(Baixados));

        // O programa reconhece que são os mesmos mods, e que estão ligados.
        var inspected = await _downloads.InspectAsync(file, Cancellation);
        Assert.Equal(DownloadStatus.Installed, inspected.Status);
        Assert.All(inspected.Mods, m => Assert.Equal((InstallState.Installed, $"O {m.Mod.Name} já está instalado."), (m.State, m.Obstacle)));
        Assert.Equal("O Azul_P já está instalado.", await FailAsync(file, "Pasta/Azul_P"));

        _installer.Rollback(record, _installer.PlanRollback(record).Code);
        Assert.Equal(game, DiskMods.Snapshot(_game.Root));
    }

    [Fact]
    public async Task Planejar_de_novo_reaproveita_o_que_foi_extraido_e_o_codigo_nao_muda()
    {
        var file = await ZipAsync("Cores.zip", ("Azul_P", 1, Effects), ("Rosa_P", 2, Skills));

        var first = await PlanAsync(file, ["Azul_P"]);
        var extracted = Assert.Single(Directory.GetDirectories(Store));
        var written = File.GetLastWriteTimeUtc(first.Plan.Steps[0].Source);
        var second = await PlanAsync(file, ["Azul_P"]);

        Assert.Equal(first.Plan.Code, second.Plan.Code);
        Assert.Equal(written, File.GetLastWriteTimeUtc(second.Plan.Steps[0].Source));
        // Só o mod escolhido foi extraído, e a escolha de outro não se mistura com ele.
        Assert.Equal(3, Directory.EnumerateFiles(extracted, "*", SearchOption.AllDirectories).Count());
        var both = await PlanAsync(file, ["Rosa_P", "Azul_P"]);
        Assert.NotEqual(first.Plan.Code, both.Plan.Code);
        Assert.Equal(["Azul_P", "Rosa_P"], both.Plan.Steps.Select(s => s.Mod).Distinct().Order());

        // Uma sobra pela metade é refeita.
        File.Delete(first.Plan.Steps[0].Source);
        Assert.Equal(first.Plan.Code, (await PlanAsync(file, ["Azul_P"])).Plan.Code);
        Assert.True(File.Exists(first.Plan.Steps[0].Source));
    }

    [Fact]
    public async Task A_versao_antiga_continua_ligada_se_o_usuario_nao_a_marcar()
    {
        await PutAsync("Azul Antigo/Azul_P", "Azul_P", 9, Effects);
        await PutAsync("AAA/Outro_P", "Outro_P", 5, Effects);
        await PutAsync("Longe/Longe_P", "Longe_P", 6, Skills);
        var file = await ZipAsync("Cores.zip", ("Azul_P", 1, Effects));

        var preview = await PlanAsync(file, ["Azul_P"]);

        Assert.Equal([("Azul Antigo/Azul_P", true), ("AAA/Outro_P", false)], preview.Rivals.Select(r => (r.Mod.Id, r.IsOtherVersion)));
        // O que decide é o lugar em que o mod vai ficar: Azul_P/Azul_P vem depois dos dois.
        Assert.All(preview.Rivals, r => Assert.Same(r.Mod, r.Precedence!.Winner));
        Assert.All(preview.Plan.Steps, s => Assert.Equal(StepKind.Copy, s.Kind));

        var replacing = await PlanAsync(file, ["Azul_P"], [.. preview.Rivals.Select(r => r.Mod)]);
        Assert.Empty(replacing.Rivals);
        Assert.Equal(["Azul Antigo/Azul_P", "AAA/Outro_P"], replacing.Plan.Disabled);
        _downloads.Execute(replacing.Plan, replacing.Plan.Code);
        Assert.Equal(["Azul_P/Azul_P", "Longe/Longe_P"], (await ScanAsync(Cancellation)).Mods.Where(m => m is { Enabled: true, IsMergeable: true }).Select(m => m.Id).Order(StringComparer.Ordinal));
        Assert.True(File.Exists(Path.Combine(_game.DisabledMods, "Azul Antigo", "Azul_P.pak.disabled")));
    }

    [Fact]
    public async Task Avisa_dos_mods_do_proprio_download_que_nao_teriam_efeito()
    {
        var file = await ZipAsync("Cores.zip", ("Azul_P", 1, Effects), ("Rosa_P", 2, Effects));

        var preview = await PlanAsync(file, ["Azul_P", "Rosa_P"]);

        Assert.Contains("O Rosa_P não vai ter efeito: no único arquivo dele, vale o Azul_P.", preview.Notes);
    }

    [Fact]
    public async Task Avisa_do_que_falta_para_o_mod_funcionar()
    {
        var file = Archives.Write(
            Path.Combine(Baixados, "Luzes.zip"), "zip",
            ("Luz/Scripts/main.lua", "RegisterKeyBind(Key.F9, function() end)"u8.ToArray()), ("Traje.dekcns.json", [1, 2, 3]), ("vazio.dat", []), ("leia.txt", [1]));
        Directory.CreateDirectory(Path.Combine(_game.Ue4ssMods, "Outra", "Scripts"));
        File.WriteAllText(Path.Combine(_game.Ue4ssMods, "Outra", "Scripts", "main.lua"), "RegisterKeyBind(Key.F9, function() end)");
        File.WriteAllText(Path.Combine(_game.Ue4ssMods, "Outra", "enabled.txt"), "");

        var notes = (await PlanAsync(file, ["Luz"])).Notes;

        Assert.Equal(3, notes.Count);
        Assert.StartsWith("O Luz não traz um enabled.txt, e o UE4SS só o carrega se houver a linha \"Luz : 1\" em ", notes[0]);
        Assert.Equal("A tecla F9 também é usada pelo Outra, que está ligado.", notes[1]);
        Assert.StartsWith("O download também traz Traje.dekcns.json, que não é copiado, por não ser parte de nenhum dos mods reconhecidos.", notes[2]);
    }

    [Fact]
    public async Task Avisa_dos_arquivos_que_um_plugin_le_e_o_programa_nao_copia()
    {
        Directory.CreateDirectory(_game.CpsPlugins);
        const string cps = "SB/Binaries/Win64/CPS";
        var file = Archives.Write(
            Path.Combine(Baixados, "Radar.zip"), "zip",
            ($"{cps}/Plugins/sbr.cps", [1]), ($"{cps}/Configs/SBRadar/database.txt", [1]), ($"{cps}/Configs/SBRadar/settings.txt", [2]), ($"{cps}/THIRD_PARTY_NOTICES.md", [3]), ($"{cps}/readme.txt", [4]), ("安装说明.txt", [5]));

        Assert.Equal(
            ["O download também traz database.txt e settings.txt, que não são copiados, por não serem parte de nenhum dos mods reconhecidos. Veja na página do mod se eles fazem falta. Dentro do download, eles ficam em SB/Binaries/Win64/CPS/Configs/SBRadar."],
            (await PlanAsync(file, [$"{cps}/Plugins/sbr"])).Notes);
    }

    [Fact]
    public async Task Recusa_o_que_nao_da_para_instalar()
    {
        var trio = await SyntheticMod.CreateAsync(_fixture.Retoc, "Azul_P", 1, Effects);
        var half = Archives.Write(Path.Combine(Baixados, "Metade.zip"), "zip", [.. trio.Where(f => !f.Name.EndsWith(".ucas", StringComparison.Ordinal))]);
        Assert.Contains("está incompleto", await FailAsync(half, "Azul_P"));

        var loader = Archives.Write(Path.Combine(Baixados, "UE4SS.zip"), "zip", ("dwmapi.dll", [1]), ("ue4ss/UE4SS.dll", [2]));
        Assert.Contains("O dwmapi.dll é um carregador de mods", await FailAsync(loader, "dwmapi"));

        var script = Archives.Write(Path.Combine(Baixados, "Luz.zip"), "zip", ("Luz/Scripts/main.lua", [1]));
        Directory.CreateDirectory(Path.Combine(_game.Ue4ssMods, "Luz", "Scripts"));
        File.WriteAllText(Path.Combine(_game.Ue4ssMods, "Luz", "Scripts", "main.lua"), "outra versão");
        Assert.Contains("já está instalado com outro conteúdo", await FailAsync(script, "Luz"));

        Assert.StartsWith("Não há nenhum mod \"Verde_P\"", await FailAsync(script, "Verde_P"));
        Assert.Contains("não está mais na pasta", await FailAsync(Path.Combine(Baixados, "Sumiu.zip"), "Azul_P"));
        var broken = Path.Combine(Baixados, "Quebrado.zip");
        File.WriteAllText(broken, "não é um zip");
        Assert.StartsWith("Não consegui ler ", await FailAsync(broken, "Azul_P"));
        Assert.False(Directory.Exists(Store));
    }

    [Fact]
    public async Task Um_download_danificado_nao_chega_ao_jogo()
    {
        var trio = await SyntheticMod.CreateAsync(_fixture.Retoc, "Azul_P", 1, Effects);
        var padded = trio.Select(f => f.Name.EndsWith(".ucas", StringComparison.Ordinal) ? (f.Name, [.. f.Content, .. Archives.Noise(100_000, 5)]) : f).ToArray();
        var file = Archives.Write(Path.Combine(Baixados, "Mod.zip"), "zip", padded);
        var bytes = File.ReadAllBytes(file);
        bytes[bytes.Length / 2] ^= 1;
        File.WriteAllBytes(file, bytes);
        var before = DiskMods.Snapshot(_game.Root);

        await Assert.ThrowsAsync<ModArchiveException>(() => PlanAsync(file, ["Azul_P"]));

        Assert.Equal(before, DiskMods.Snapshot(_game.Root));
        Assert.Empty(Directory.EnumerateFileSystemEntries(Store));
    }

    /// <summary>Do zip de verdade ao lugar que o perfil guardou, com a impressão digital que o programa calcula nos dois lados.</summary>
    [Fact]
    public async Task O_que_falta_num_perfil_e_achado_nos_downloads_pelo_conteudo_e_so_entao_pelo_nome()
    {
        await PutAsync("Cabelo/Azul_P", "Azul_P", 1, Effects);
        await PutAsync("Trajes/Longo_P", "Longo_P", 2, Skills);
        await PutAsync("Curto_P", "Curto_P", 3, Skills);
        await PutAsync("Sumiu_P", "Sumiu_P", 4, Skills);
        var profiles = new ModProfiles(
            _game, _installer, new ProfileStore(_root.Combine("perfis")), async (_, token) => (await ScanAsync(token)).Mods,
            search: async (missing, token) => await _downloads.FindMissingAsync(missing, await ReportAsync(token), token), forget: plan => _downloads.DeleteExtracted(plan.Steps));
        await profiles.SaveAsync("Tudo", cancellation: Cancellation);
        var before = DiskMods.Snapshot(_game.Paks).Keys.ToList();
        foreach (var folder in (string[])["Cabelo", "Trajes"]) Directory.Delete(Path.Combine(_game.Mods, folder), recursive: true);
        foreach (var file in Directory.GetFiles(_game.Mods)) File.Delete(file);
        // O Azul está igual, com outro nome; do Longo há outra versão; do Curto, duas; o Sumiu não está em lugar nenhum.
        var (same, other) = (await SyntheticMod.CreateAsync(_fixture.Retoc, "Azul_P", 1, Effects), await SyntheticMod.CreateAsync(_fixture.Retoc, "Azul_P", 9, Effects));
        Archives.Write(Path.Combine(Baixados, "Cores.zip"), "zip", [.. other.In("Outro"), .. same.Select(f => ("Renomeado_P" + Path.GetExtension(f.Name), f.Content))]);
        await ZipAsync("Longo-2.zip", ("Longo_P", 12, Skills));
        await ZipAsync("Curto-1.zip", ("Curto_P", 13, Skills));
        await ZipAsync("Curto-2.zip", ("Curto_P", 14, Skills));
        File.WriteAllText(Path.Combine(Baixados, "Quebrado.zip"), "PK, mas não é um zip");

        Assert.Equal((4, null), ((await profiles.PlanAsync("Tudo", Cancellation)).Missing.Count, (await profiles.PlanAsync("Tudo", Cancellation)).Search));
        Assert.False(Directory.Exists(Store));
        var preview = await profiles.PlanAsync("Tudo", Cancellation, searchDownloads: true);

        Assert.Equal([("Cabelo/Azul_P", "Cores.zip", false), ("Trajes/Longo_P", "Longo-2.zip", true)], preview.Search!.Found.Select(f => (f.Source.Mod, Path.GetFileName(f.Source.Archive), f.IsOtherVersion)));
        Assert.Equal(["Curto_P: Curto-1.zip, Curto-2.zip"], preview.Search.Unsure.Select(u => $"{u.Mod}: {string.Join(", ", u.Archives.Select(Path.GetFileName))}"));
        Assert.Equal(["Quebrado.zip"], preview.Search.Unread.Select(Path.GetFileName));
        Assert.Equal(["Curto_P", "Sumiu_P"], preview.Missing.Select(m => m.Mod).Order());
        // Procurar de novo dá o mesmo plano: na linha de comando, o código do primeiro ainda vale.
        Assert.Equal(preview.Plan.Code, (await profiles.PlanAsync("Tudo", Cancellation, searchDownloads: true)).Plan.Code);
        Assert.Empty(DiskMods.Scan(_game));

        profiles.Execute(preview, preview.Plan.Code);

        Assert.Equal(before.Where(f => !f.Contains("Curto") && !f.Contains("Sumiu")), DiskMods.Snapshot(_game.Paks).Keys);
        Assert.Empty(Directory.GetDirectories(Store));
        var view = await profiles.ViewAsync(cancellation: Cancellation);
        Assert.True(Assert.Single(view.Profiles).IsCurrentWithChanges);
        Assert.Null(view.LastSwitch!.Problem);
        var undo = profiles.PlanUndo();
        profiles.Execute(undo, undo.Plan.Code);
        Assert.DoesNotContain(DiskMods.Snapshot(_game.Paks), f => f.Value != "pasta");
        Assert.Equal(5, Directory.GetFiles(Baixados).Length);
    }

    /// <summary>Uma extração que sobrou de horas atrás é reaproveitada, e não some ao procurar o mod seguinte.</summary>
    [Fact]
    public async Task Sobras_velhas_do_cache_que_servem_ao_plano_de_agora_ficam_ate_a_troca()
    {
        await ZipAsync("A.zip", ("A_P", 1, Effects));
        await ZipAsync("B.zip", ("B_P", 2, Skills));
        ProfileMod[] missing = [.. (await ReportAsync(Cancellation)).Downloads.Select(d => d.Mods[0].Mod).Select(m => new ProfileMod(m.Name, m.Fingerprint, [m.Name + ".pak"]))];
        await _downloads.FindMissingAsync(missing, await ReportAsync(Cancellation), Cancellation);
        var leftover = Directory.CreateDirectory(Path.Combine(Store, "de outro plano")).FullName;
        foreach (var folder in Directory.GetDirectories(Store)) Directory.SetCreationTimeUtc(folder, DateTime.UtcNow.AddHours(-3));

        var search = await _downloads.FindMissingAsync(missing, await ReportAsync(Cancellation), Cancellation);

        Assert.Equal(2, search.Found.Count);
        Assert.All(search.Found.SelectMany(f => f.Files.Keys), f => Assert.True(File.Exists(f)));
        Assert.False(Directory.Exists(leftover));
    }

    private async Task<DownloadReport> ReportAsync(CancellationToken cancellation) =>
        new(Baixados, DownloadReport.Compare(await _reader.ScanAsync(Baixados, cancellation), await ScanAsync(cancellation)), []);

    private Task<Inventory> ScanAsync(CancellationToken cancellation) => _scanner.ScanAsync(_game, Samples.Build, cancellation: cancellation);

    private Task<DownloadPreview> PlanAsync(string file, string[] mods, ModPackage[]? disable = null) => _downloads.PlanAsync(file, mods, disable ?? [], DisableMethod.Move, Cancellation);

    private async Task<string> FailAsync(string file, string mod) => (await Assert.ThrowsAsync<WorkspaceException>(() => PlanAsync(file, [mod]))).Message;

    private async Task<string> ZipAsync(string name, params (string Mod, int Seed, string Table)[] mods)
    {
        var files = new List<(string, byte[])>();
        foreach (var (mod, seed, table) in mods) files.AddRange(await SyntheticMod.CreateAsync(_fixture.Retoc, mod, seed, table));
        return Archives.Write(Path.Combine(Baixados, name), "zip", [.. files]);
    }

    private async Task PutAsync(string id, string name, int seed, string table) => DiskMods.Put(_game, "~mods/" + id, await SyntheticMod.CreateAsync(_fixture.Retoc, name, seed, table));
}

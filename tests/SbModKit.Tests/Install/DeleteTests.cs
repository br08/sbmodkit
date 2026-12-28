using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;

namespace SbModKit.Tests.Install;

/// <summary>Apagar um mod, numa instalação falsa. Nenhum teste toca na pasta do jogo de verdade.</summary>
public sealed class DeleteTests : IDisposable
{
    private readonly TempDirectory _root = new(Path.GetTempPath(), "sbmodkit-apagar");
    private readonly GameLayout _game;
    private readonly Installer _installer;

    public DeleteTests()
    {
        _game = new GameLayout(_root.Combine("Stellar Blade"));
        _installer = new Installer(_game, FileHasher.Instance, _root.Combine("registros"));
        DiskMods.Add(_game, "Fica/Fica_P", "fica");
        DiskMods.Add(_game, "Off/Off_P", "off", "~mods_disabled");
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose() => _root.Dispose();

    [Theory]
    [InlineData("~mods", false)]
    [InlineData("~mods", true)]
    [InlineData("~mods_disabled", true)]
    public void Planejar_nao_toca_em_nada_e_apagar_tira_so_o_mod_e_a_pasta_dele(string root, bool disabled)
    {
        var before = Snapshot();
        DiskMods.Add(_game, "Golpes/Golpes_P", "golpes", root, disabled);
        var with = Snapshot();

        var plan = _installer.PlanDelete(Find("Golpes_P"));

        Assert.Equal(with, Snapshot());
        Assert.Equal(("Golpes/Golpes_P", "Golpes_P", true), (plan.Mod, plan.Label, plan.IsLost));
        Assert.All(plan.Steps, s => Assert.Equal((StepKind.Delete, ""), (s.Kind, s.Target)));
        // Sem o .pak, o jogo já não monta o resto: ele sai primeiro.
        Assert.Contains(".pak", Path.GetFileName(plan.Steps[0].Source));
        Assert.Equal([Path.Combine(_game.Paks, root, "Golpes")], plan.EmptyFolders);
        Assert.Empty(_installer.Delete(plan, plan.Code));
        Assert.Equal(before, Snapshot());
        // Não é uma instalação, nem uma mudança que se desfaz.
        Assert.Empty(_installer.Records());
        Assert.Null(_installer.LastSwitch());
    }

    [Fact]
    public void Um_mod_com_arquivos_faltando_tambem_pode_ser_apagado()
    {
        var before = Snapshot();
        DiskMods.Add(_game, "Meio/Meio_P", "meio");
        File.Delete(Path.Combine(_game.Mods, "Meio", "Meio_P.utoc"));

        var plan = _installer.PlanDelete(Find("Meio_P"));

        Assert.Equal(2, plan.Files.Count());
        _installer.Delete(plan, plan.Code);
        Assert.Equal(before, Snapshot());
    }

    /// <summary>O manifesto é do pacote e sai com ele; os outros mods da pasta e o que o usuário pôs lá ficam.</summary>
    [Fact]
    public void O_manifesto_sai_com_o_pacote_e_o_resto_da_pasta_fica()
    {
        DiskMods.Add(_game, "Junto/Vizinho_P", "vizinho");
        File.WriteAllText(Path.Combine(_game.Mods, "Junto", "Leia-me.txt"), "minhas notas");
        var before = Snapshot();
        DiskMods.AddMerge(_game, "Junto/00_Junto_P", "junto", [("A_P", "a", null), ("B_P", "b", null)]);

        var plan = _installer.PlanDelete(Find("00_Junto_P"));

        Assert.Contains(plan.Files, f => Path.GetFileName(f) == BuildManifest.FileName);
        Assert.Equal(4, plan.Files.Count());
        Assert.Empty(plan.EmptyFolders);
        _installer.Delete(plan, plan.Code);
        Assert.Equal(before, Snapshot());
    }

    /// <summary>O UE4SS procura os Blueprints em LogicMods: ela fica, ainda que vazia.</summary>
    [Fact]
    public void De_LogicMods_sai_o_mod_e_a_pasta_dele_mas_nao_LogicMods()
    {
        Directory.CreateDirectory(_game.LogicMods);
        var before = Snapshot();
        var menu = Put(ModKind.LogicMod, "Menu", Path.Combine(_game.LogicMods, "Menu"), "Menu.pak", "Menu.ucas", "Menu.utoc");

        var plan = _installer.PlanDelete(menu);
        Assert.Equal([Path.Combine(_game.LogicMods, "Menu")], plan.EmptyFolders);
        _installer.Delete(plan, plan.Code);
        Assert.Equal(before, Snapshot());

        var loose = Put(ModKind.LogicMod, "Solto", _game.LogicMods, "Solto.pak", "Solto.ucas", "Solto.utoc");
        plan = _installer.PlanDelete(loose);
        Assert.Empty(plan.EmptyFolders);
        _installer.Delete(plan, plan.Code);
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void Um_script_do_UE4SS_sai_com_as_subpastas_e_um_plugin_do_CPS_sem_os_vizinhos()
    {
        Directory.CreateDirectory(_game.Ue4ssMods);
        File.WriteAllText(Path.Combine(_game.Ue4ssMods, "mods.txt"), "Luz : 1");
        Directory.CreateDirectory(_game.CpsPlugins);
        File.WriteAllText(Path.Combine(_game.CpsPlugins, "Outro.cps"), "outro");
        var before = Snapshot();
        var script = Put(ModKind.Ue4ssLua, "Luz", Path.Combine(_game.Ue4ssMods, "Luz"), "Luz.cfg", "Scripts/main.lua", "Scripts/lib/util.lua");
        var plugin = Put(ModKind.CpsPlugin, "Foto", _game.CpsPlugins, "Foto.cps");

        foreach (var mod in new[] { script, plugin })
        {
            var plan = _installer.PlanDelete(mod);
            _installer.Delete(plan, plan.Code);
        }

        // A linha do script em mods.txt fica: sem a pasta, o UE4SS a ignora.
        Assert.Equal(before, Snapshot());
    }

    /// <summary>A cópia repete as subpastas do mod e, se ele está desligado, os arquivos voltam ao nome de ligado.</summary>
    [Fact]
    public void A_copia_fica_numa_pasta_nova_com_os_nomes_de_um_mod_ligado()
    {
        var kept = _root.Combine("Guardados");
        Directory.CreateDirectory(Path.Combine(kept, "Off_P"));
        var plan = _installer.PlanDelete(Find("Off_P"), backupFolder: kept);

        // A pasta de mesmo nome já existe, e nada passa por cima dela.
        Assert.Equal((Path.Combine(kept, "Off_P (2)"), false), (plan.BackupDirectory, plan.IsLost));
        Assert.Equal([StepKind.Copy, StepKind.Copy, StepKind.Copy, StepKind.Delete, StepKind.Delete, StepKind.Delete], plan.Steps.Select(s => s.Kind));
        Assert.False(Directory.Exists(plan.BackupDirectory));
        _installer.Delete(plan, plan.Code);
        Assert.Equal(["Off_P.pak", "Off_P.ucas", "Off_P.utoc"], FilesIn(plan.BackupDirectory!));
        Assert.Equal("off.pak", File.ReadAllText(Path.Combine(plan.BackupDirectory!, "Off_P.pak")));
        Assert.DoesNotContain(DiskMods.Scan(_game), m => m.Name == "Off_P");

        var script = Put(ModKind.Ue4ssLua, "Luz", Path.Combine(_game.Ue4ssMods, "Luz"), "Luz.cfg", "Scripts/main.lua");
        plan = _installer.PlanDelete(script, backupFolder: kept);
        _installer.Delete(plan, plan.Code);
        Assert.Equal(["Luz.cfg", "Scripts/main.lua"], FilesIn(Path.Combine(kept, "Luz")));
    }

    [Fact]
    public void A_copia_nao_pode_ficar_dentro_do_jogo()
    {
        var before = Snapshot();
        var mod = Find("Fica_P");

        // Nem em ~mods_disabled, que é só para mods desligados.
        foreach (var folder in new[] { _game.Root, _game.Mods, _game.DisabledMods, Path.Combine(_game.DisabledMods, "Guardados") })
        {
            Assert.Contains("fica dentro da pasta do jogo", Assert.Throws<InstallException>(() => _installer.PlanDelete(mod, backupFolder: folder)).Message);
        }
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void Sem_o_codigo_do_plano_nada_sai()
    {
        var before = Snapshot();
        var plan = _installer.PlanDelete(Find("Fica_P"));

        Assert.Contains("confirmação não corresponde", Assert.Throws<InstallException>(() => { _installer.Delete(plan, "sim"); }).Message);
        // O código é de um plano só: o mesmo mod, com uma cópia, já é outro.
        Assert.Throws<InstallException>(() => { _installer.Delete(plan, _installer.PlanDelete(Find("Fica_P"), backupFolder: _root.Combine("Guardados")).Code); });
        Assert.Equal(before, Snapshot());
    }

    /// <summary>O último arquivo mudou depois do plano: os que já tinham saído voltam, e a cópia sai.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Se_um_arquivo_mudou_depois_do_plano_tudo_volta(bool keepsCopy)
    {
        var script = Put(ModKind.Ue4ssLua, "Luz", Path.Combine(_game.Ue4ssMods, "Luz"), "Luz.cfg", "Scripts/main.lua");
        var kept = Directory.CreateDirectory(_root.Combine("Guardados")).FullName;
        var plan = _installer.PlanDelete(script, backupFolder: keepsCopy ? kept : null);
        File.WriteAllText(plan.Files.Last(), "mudou");
        var before = Snapshot();

        Assert.Contains("nada mudou", Assert.Throws<InstallException>(() => { _installer.Delete(plan, plan.Code); }).Message);

        Assert.Equal(before, Snapshot());
        Assert.Empty(Directory.GetFileSystemEntries(kept));
    }

    [Fact]
    public void Um_mod_que_nao_esta_mais_la_nao_vira_plano()
    {
        var mod = Find("Fica_P");
        File.Delete(mod.Files[0]);
        Assert.Contains("não está mais onde estava", Assert.Throws<InstallException>(() => _installer.PlanDelete(mod)).Message);
    }

    [Fact]
    public void O_que_carrega_outros_mods_e_o_que_nao_esta_no_jogo_nao_se_apaga()
    {
        var loader = Put(ModKind.DllProxy, "dwmapi", _game.Binaries, "dwmapi.dll");
        var bundled = Put(ModKind.Ue4ssLua, "BPModLoaderMod", Path.Combine(_game.Ue4ssMods, "BPModLoaderMod"), "Scripts/main.lua") with { IsPartOfLoader = true };
        var opened = Put(ModKind.Zen, "Aberto_P", _root.Combine("baixados"), "Aberto_P.pak") with { Enabled = false, EnabledSource = ModPackage.NotInstalled };
        // Um inventário que aponta para fora das pastas de mods não basta para apagar.
        var game = Put(ModKind.Zen, "pakchunk0", _game.Paks, "pakchunk0.pak");
        var before = Snapshot();

        Assert.All([loader, bundled, opened], m => Assert.False(m.CanDelete));
        foreach (var mod in new[] { loader, bundled, opened, game }) Assert.Contains("O programa não apaga o", Assert.Throws<InstallException>(() => _installer.PlanDelete(mod)).Message);
        Assert.Equal(before, Snapshot());
    }

    /// <summary>Sem o mod, não há mais o que desfazer na instalação dele, e ela sai da lista da tela Pacotes.</summary>
    [Fact]
    public async Task A_instalacao_de_um_download_se_encerra_quando_o_ultimo_mod_dele_e_apagado()
    {
        var record = await InstallAsync("Cabelos", ["Azul_P", "Rosa_P"]);

        Delete("Azul_P");
        Assert.Null(InstallRecord.Load(record).UndoneAt);
        Delete("Rosa_P");
        Assert.NotNull(InstallRecord.Load(record).UndoneAt);
        Assert.Contains("Não há instalação de Cabelos por desfazer", Assert.Throws<InstallException>(() => _installer.FindRecord("Cabelos")).Message);
    }

    /// <summary>O outro mod da instalação está só desligado, e ela continua sendo a dele.</summary>
    [Fact]
    public async Task Com_outro_mod_desligado_a_instalacao_continua()
    {
        var record = await InstallAsync("Cabelos", ["Azul_P", "Rosa_P"]);
        var off = _installer.PlanToggle([new ModToggle(Find("Rosa_P"), false)]);
        _installer.Switch(off, off.Code);

        Delete("Azul_P");

        Assert.Null(InstallRecord.Load(record).UndoneAt);
    }

    /// <summary>Desfazer a instalação ainda traz de volta o mod que ela desligou.</summary>
    [Fact]
    public async Task A_instalacao_que_desligou_outro_mod_continua_desfazivel()
    {
        var record = await InstallAsync("Cabelos", ["Azul_P"], Find("Fica_P"));
        Assert.False(Find("Fica_P").Enabled);

        Delete("Azul_P");

        Assert.Null(InstallRecord.Load(record).UndoneAt);
        _installer.Rollback(record, _installer.PlanRollback(record).Code);
        Assert.True(Find("Fica_P").Enabled);
    }

    private void Delete(string name)
    {
        var plan = _installer.PlanDelete(Find(name));
        _installer.Delete(plan, plan.Code);
    }

    private async Task<string> InstallAsync(string title, string[] mods, params ModPackage[] disable)
    {
        var archive = _root.Combine(title + ".zip");
        File.WriteAllText(archive, "o zip");
        var cache = Directory.CreateDirectory(_root.Combine("cache")).FullName;
        var extracted = mods.Select(m => new ExtractedMod(m, m, ModKind.Zen, [.. DiskMods.Extensions.Select(e =>
        {
            File.WriteAllText(Path.Combine(cache, m + e), m + e);
            return new ExtractedFile(Path.Combine(cache, m + e), m + e);
        })])).ToArray();
        var plan = await _installer.PlanDownloadAsync(new ExtractedDownload(archive, await FileHasher.Instance.Sha256Async(archive, Cancellation), title, extracted), disable, DisableMethod.Move, Cancellation);
        return _installer.Execute(plan, plan.Code);
    }

    /// <summary>Um mod de qualquer tipo, com um arquivo de texto no lugar de cada um dos dele.</summary>
    private static ModPackage Put(ModKind kind, string name, string folder, params string[] files)
    {
        var paths = files.Select(f => Path.Combine([folder, .. f.Split('/')])).ToList();
        foreach (var path in paths)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, name + Path.GetFileName(path));
        }
        return new ModPackage { Id = name, Name = name, Folder = folder, Kind = kind, Files = paths, Fingerprint = name };
    }

    private ModPackage Find(string name) => DiskMods.Scan(_game).Single(m => m.Name == name);

    private static IEnumerable<string> FilesIn(string folder) =>
        Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(folder, f).Replace('\\', '/')).Order(StringComparer.Ordinal);

    private SortedDictionary<string, string> Snapshot() => DiskMods.Snapshot(_game.Root);
}

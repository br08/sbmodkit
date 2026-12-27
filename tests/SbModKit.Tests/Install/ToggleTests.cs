using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Scanner;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;

namespace SbModKit.Tests.Install;

/// <summary>Ligar e desligar mods avulsos, sempre numa instalação falsa, em pasta temporária.</summary>
public sealed class ToggleTests : IDisposable
{
    private const string Package = "00_Merged_P";

    private readonly TempDirectory _root = new(Path.GetTempPath(), "sbmodkit-ligar");
    private readonly GameLayout _game;
    private readonly Installer _installer;

    public ToggleTests()
    {
        _game = new GameLayout(_root.Combine("Stellar Blade"));
        Directory.CreateDirectory(_game.Mods);
        _installer = new Installer(_game, FileHasher.Instance, _root.Combine("registros"));
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose() => _root.Dispose();

    /// <summary>Critério de aceite, com a varredura de verdade e os tipos de arquivo que há numa pasta real.</summary>
    [Fact]
    public async Task Desligar_e_religar_deixa_mods_identica_byte_a_byte()
    {
        var fixture = new GameFixture();
        fixture.RequireTools();
        DiskMods.Put(_game, "~mods/Cabelo #1/Azul_P", await Trio(1));
        DiskMods.Put(_game, "~mods/9_Trajes/Sub pasta/Traje (2)_P", await Trio(2));
        DiskMods.Put(_game, "~mods/9_Trajes/Sub pasta/Outro_P", await Trio(3));
        DiskMods.Put(_game, "~mods/Solto_P", await Trio(4));
        DiskMods.Put(_game, "~mods_disabled/9_Trajes/Antigo_P", await Trio(5), disabled: true);
        foreach (var file in (string[])["~mods/Cabelo #1/Readme.txt", "~mods/9_Trajes/Antigo_P.zip"]) await File.WriteAllTextAsync(Path.Combine(_game.Paks, file), file, Cancellation);
        Directory.CreateDirectory(Path.Combine(_game.Mods, "Vazia"));
        var before = DiskMods.Snapshot(_game.Paks);

        foreach (var name in (string[])["Azul_P", "Traje (2)_P", "Solto_P"])
        {
            Toggle(false, (await ScanAsync()).Single(m => m.Name == name));
            Assert.DoesNotContain(await ScanAsync(), m => m.Enabled && m.Name == name);
            Toggle(true, (await ScanAsync()).Single(m => m.Name == name));
            Assert.Equal(before, DiskMods.Snapshot(_game.Paks));
        }
        // Todos de uma vez: só fica o que não é mod, e as pastas que esvaziaram saem.
        Toggle(false, [.. (await ScanAsync()).Where(m => m.Enabled)]);
        Assert.DoesNotContain(await ScanAsync(), m => m.Enabled);
        Assert.Equal(["9_Trajes", "Cabelo #1", "Vazia"], Directory.GetDirectories(_game.Mods).Select(Path.GetFileName).Order());
        Assert.False(Directory.Exists(Path.Combine(_game.Mods, "9_Trajes", "Sub pasta")));
        Toggle(true, [.. (await ScanAsync()).Where(m => m.Name != "Antigo_P")]);
        Assert.Equal(before, DiskMods.Snapshot(_game.Paks));

        async Task<IReadOnlyList<ModPackage>> ScanAsync() =>
            (await new GameScanner(fixture.Retoc, fixture.Repak, FileHasher.Instance).ScanAsync(_game, new GameBuild(new string('0', 64), DateTimeOffset.UnixEpoch), cancellation: Cancellation)).Mods;

        Task<(string Name, byte[] Content)[]> Trio(int seed) => SyntheticMod.CreateAsync(fixture.Retoc, "Mod_P", seed, $"/Game/Local/Data/Tabela{seed}");
    }

    /// <summary>
    /// Centenas de instalações sorteadas, com mods repetidos, desativados no lugar e que disputam o mesmo caminho em
    /// <c>~mods_disabled</c>. Em cada uma: ir e voltar, desfazer, falhar num passo qualquer e parar num passo qualquer.
    /// </summary>
    [Fact]
    public void Em_qualquer_instalacao_religar_desfazer_falhar_e_parar_deixam_tudo_como_era()
    {
        var copies = RandomInstalls.Run<ToggleTests, bool>(400, (install, seed) => install.GoAndComeBack(seed));
        Assert.True(copies.Count > 300, $"Só {copies.Count} sorteios desligaram algo.");
        Assert.True(copies.Count(c => c) > 50, $"Só {copies.Count(c => c)} sorteios disputaram o lugar em ~mods_disabled.");
    }

    /// <summary>Uma instalação sorteada.</summary>
    /// <returns>Se um mod achou o lugar dele ocupado em <c>~mods_disabled</c>; nulo se não havia o que desligar.</returns>
    private bool? GoAndComeBack(int seed)
    {
        var random = new Random(seed);
        foreach (var folder in (string[])[_game.Paks, _root.Combine("registros")]) if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        Populate(random);
        var before = DiskMods.Snapshot(_game.Paks);
        var chosen = Scan().Where(m => m.Enabled && random.Next(3) > 0).ToList();
        if (chosen.Count == 0) return null;
        var plan = _installer.PlanToggle([.. chosen.Select(m => new ModToggle(m, false))]);
        AssertSame(seed, before);
        Assert.Equal(chosen.Count * 3, plan.Steps.Count);

        // Falha: alguém põe um arquivo no lugar depois do plano.
        var blocked = plan.Steps[random.Next(plan.Steps.Count)].Target;
        var made = Parents(blocked).Where(d => !Directory.Exists(d)).ToList();
        Directory.CreateDirectory(Path.GetDirectoryName(blocked)!);
        File.WriteAllText(blocked, "outro");
        var withOther = DiskMods.Snapshot(_game.Paks);
        Assert.StartsWith("A mudança dos mods ligados falhou e foi desfeita", Assert.Throws<InstallException>(() => { _installer.Switch(plan, plan.Code); }).Message);
        Assert.Equal(withOther, DiskMods.Snapshot(_game.Paks));
        File.Delete(blocked);
        foreach (var folder in made) Directory.Delete(folder);

        // Para no meio, e desfazer retoma.
        var record = _root.Combine("registros", "parou" + SwitchRecord.FileSuffix);
        new SwitchRecord { Profile = "", StartedAt = DateTimeOffset.Now, Steps = plan.Steps, Mods = plan.Mods, CreatedFolders = [.. plan.Steps.SelectMany(s => Parents(s.Target)).Distinct().Where(d => !Directory.Exists(d))] }.Save(record);
        foreach (var step in plan.Steps.Take(random.Next(1, plan.Steps.Count)))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(step.Target)!);
            File.Move(step.Source, step.Target);
        }
        Assert.StartsWith("A mudança dos mods ligados, de ", Assert.Throws<InstallException>(() => _installer.PlanToggle([])).Message);
        _installer.SwitchBack(record, _installer.PlanSwitchBack(record).Code);
        AssertSame(seed, before);

        // Desligar e desfazer.
        var path = _installer.Switch(plan, plan.Code);
        var after = Scan();
        Assert.Equal(chosen.Count, after.Count(m => plan.Steps.Select(s => s.Target).Contains(m.Files[0])));
        Assert.Equal(_count - chosen.Count, after.Count(m => m.Enabled));
        _installer.SwitchBack(path, _installer.PlanSwitchBack(path).Code);
        AssertSame(seed, before);

        // Desligar e religar.
        _installer.Switch(plan, plan.Code);
        Toggle(true, [.. Scan().Where(m => plan.Steps.Any(s => s.Target == m.Files[0]))]);
        AssertSame(seed, before);
        return plan.Steps.Any(s => s.Target.Contains("outra cópia", StringComparison.Ordinal));
    }

    private int _count;

    [Fact]
    public void O_plano_diz_o_que_muda_e_nao_mexe_no_que_ja_esta_como_pedido()
    {
        Add("A/A_P", "a");
        Add("B_P", "b");
        Add("C/C_P", "c", "~mods_disabled");
        var before = DiskMods.Snapshot(_game.Paks);

        var plan = _installer.PlanToggle([new(Mod("A_P"), false), new(Mod("B_P"), true), new(Mod("C_P"), true)]);

        Assert.True(plan.IsToggle);
        Assert.Equal([("A/A_P", SwitchChange.Leaves), ("C/C_P", SwitchChange.Enters)], plan.Mods.Select(m => (m.Mod, m.Change)));
        Assert.Equal([Path.Combine(_game.Mods, "A"), Path.Combine(_game.DisabledMods, "C")], plan.EmptyFolders.Order());
        // O .pak sai primeiro e entra por último: sem ele, o jogo não monta o resto.
        Assert.Equal([".pak", ".ucas", ".utoc", ".ucas", ".utoc", ".pak"], plan.Steps.Select(s => Path.GetExtension(GameLayout.ActiveName(s.Source))));
        Assert.Equal(before, DiskMods.Snapshot(_game.Paks));

        _installer.Switch(plan, plan.Code);
        Assert.Equal(["B_P", "C/C_P"], Scan().Where(m => m.Enabled).Select(m => m.Id));
        var nothing = _installer.PlanToggle([new(Mod("B_P"), true), new(Mod("A_P"), false)]);
        Assert.Empty(nothing.Steps);
        Assert.Equal("Não há nada a mover: os mods já estão como você pediu.", Assert.Throws<InstallException>(() => { _installer.Switch(nothing, nothing.Code); }).Message);
    }

    /// <summary>Sem .disabled no nome, o jogo ainda o carrega: desligar dá o nome certo, e ligar o leva de volta.</summary>
    [Fact]
    public void Um_mod_arrastado_para_mods_disabled_pode_ser_desligado_de_verdade_ou_religado()
    {
        Add("Cabelo/A_P", "a");
        var before = DiskMods.Snapshot(_game.Paks);
        Directory.CreateDirectory(_game.DisabledMods);
        Directory.Move(Path.Combine(_game.Mods, "Cabelo"), Path.Combine(_game.DisabledMods, "Cabelo"));

        Toggle(false, Mod("A_P"));
        Assert.Equal(["A_P.pak.disabled", "A_P.ucas.disabled", "A_P.utoc.disabled"], Directory.GetFiles(Path.Combine(_game.DisabledMods, "Cabelo")).Select(Path.GetFileName).Order());

        Toggle(true, Mod("A_P"));
        Assert.Equal(before, DiskMods.Snapshot(_game.Paks));
    }

    [Fact]
    public void Um_pak_sem_container_e_um_mod_pedido_duas_vezes()
    {
        var pak = Path.Combine(_game.Mods, "Velho", "Velho_P.pak");
        Directory.CreateDirectory(Path.GetDirectoryName(pak)!);
        File.WriteAllText(pak, "velho.pak");
        var mod = Mod("Velho_P") with { Kind = ModKind.LegacyPak, Enabled = true };

        var plan = _installer.PlanToggle([new(mod, false), new(mod, false)]);

        Assert.Equal(Path.Combine(_game.DisabledMods, "Velho", "Velho_P.pak.disabled"), Assert.Single(plan.Steps).Target);
        Assert.Single(plan.Mods);
    }

    [Fact]
    public void Um_mod_desativado_no_lugar_volta_a_valer_ali_mesmo()
    {
        Add("X/A_P", "a", disabled: true);
        Toggle(true, Mod("A_P"));
        Assert.Equal(("X/A_P", true), (Mod("A_P").Id, Mod("A_P").Enabled));
    }

    /// <summary>Duas versões disputam o mesmo lugar: só dá para ligar uma desligando a outra, e as duas cabem numa operação só.</summary>
    [Fact]
    public void Trocar_uma_versao_por_outra_no_mesmo_lugar()
    {
        Add("X/A_P", "v1");
        Add("X/A_P", "v2", "~mods_disabled");
        var before = DiskMods.Snapshot(_game.Paks);
        var v2 = Scan().Single(m => m.Fingerprint == "v2");
        Assert.StartsWith("Não dá para ligar o A_P: já existe outro arquivo em", Assert.Throws<InstallException>(() => _installer.PlanToggle([new(v2, true)])).Message);

        Swap("v1", "v2");
        Assert.Equal("v2", Scan().Single(m => m.Enabled).Fingerprint);
        Assert.Equal(6, Directory.GetFiles(_game.Paks, "*", SearchOption.AllDirectories).Length);

        // A volta vale também para a que foi para a pasta das outras cópias.
        Swap("v2", "v1");
        Assert.Equal(before, DiskMods.Snapshot(_game.Paks));

        void Swap(string off, string on)
        {
            var mods = Scan();
            var plan = _installer.PlanToggle([new(mods.Single(m => m.Fingerprint == on), true), new(mods.Single(m => m.Fingerprint == off), false)]);
            _installer.Switch(plan, plan.Code);
        }
    }

    [Fact]
    public void Uma_pasta_do_usuario_com_o_nome_da_das_copias_volta_com_o_nome_dela()
    {
        Add("outra cópia 2/A_P", "a");
        var before = DiskMods.Snapshot(_game.Paks);

        Toggle(false, Mod("A_P"));
        Toggle(true, Mod("A_P"));

        Assert.Equal(before, DiskMods.Snapshot(_game.Paks));
    }

    /// <summary>O pacote sai com o manifesto, e a instalação dele continua podendo ser desfeita depois de religado.</summary>
    [Fact]
    public async Task Um_pacote_do_SBModKit_se_liga_e_desliga_inteiro_e_os_mods_dele_tambem()
    {
        Add("Original/Original_P", "original");
        await InstallAsync(Mod("Original_P"));
        var installed = DiskMods.Snapshot(_game.Paks);

        Toggle(false, Mod(Package));
        Assert.True(File.Exists(Path.Combine(_game.DisabledMods, Package, "manifest.json.disabled")));
        Assert.False(Directory.Exists(Path.Combine(_game.Mods, Package)));
        var record = _installer.FindRecord(Package);
        Assert.Contains("Ligue-o antes", Assert.Throws<InstallException>(() => _installer.PlanRollback(record)).Message);
        Toggle(true, Mod(Package));
        Assert.Equal(installed, DiskMods.Snapshot(_game.Paks));

        // Um mod que a instalação tirou, religado à parte, fica; desfazer a instalação só tira o pacote.
        Toggle(true, Mod("Original_P"));
        _installer.Rollback(record, _installer.PlanRollback(record).Code);
        Assert.Equal([("Original/Original_P", true)], Scan().Select(m => (m.Id, m.Enabled)));
    }

    /// <summary>Quem renomeia os arquivos à mão esquece o manifesto, que o jogo não lê. Quem diz se o pacote vale é o trio.</summary>
    [Fact]
    public async Task O_manifesto_com_o_nome_de_outro_estado_nao_confunde()
    {
        Add("Original/Original_P", "original");
        await InstallAsync(Mod("Original_P"));
        var installed = DiskMods.Snapshot(_game.Paks);
        var folder = Path.Combine(_game.Mods, Package);
        Rename(f => !f.EndsWith("manifest.json", StringComparison.Ordinal), f => f + ".disabled");

        // Desligado à mão, só com o manifesto no nome de sempre: já está desligado, e ligar devolve tudo.
        Assert.Empty(_installer.PlanToggle([new(Mod(Package), false)]).Steps);
        var plan = _installer.PlanToggle([new(Mod(Package), true)]);
        Assert.Equal(3, plan.Steps.Count);
        _installer.Switch(plan, plan.Code);
        Assert.Equal(installed, DiskMods.Snapshot(_game.Paks));

        // O contrário: ligado, com o manifesto ainda renomeado.
        Rename(f => f.EndsWith("manifest.json", StringComparison.Ordinal), f => f + ".disabled");
        Assert.Empty(_installer.PlanToggle([new(Mod(Package), true)]).Steps);
        Toggle(false, Mod(Package));
        Assert.Equal(["00_Merged_P.pak.disabled", "00_Merged_P.ucas.disabled", "00_Merged_P.utoc.disabled", "manifest.json.disabled"], Directory.GetFiles(Path.Combine(_game.DisabledMods, Package)).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Toggle(true, Mod(Package));
        Assert.Equal(installed, DiskMods.Snapshot(_game.Paks));

        void Rename(Func<string, bool> which, Func<string, string> to)
        {
            foreach (var file in Directory.GetFiles(folder).Where(which)) File.Move(file, to(file));
        }
    }

    [Fact]
    public void Recusa_o_que_nao_e_um_pak_inteiro_de_mods()
    {
        Add("A_P", "a");
        var mod = Mod("A_P");
        var logic = mod with { Kind = ModKind.LogicMod, Files = [Path.Combine(_game.LogicMods, "A.pak")] };
        var outside = mod with { Files = [_root.Combine("fora", "A_P.pak")] };
        Assert.All(new[] { logic, outside }, m => Assert.Contains("não é um pak de ~mods", Assert.Throws<InstallException>(() => _installer.PlanToggle([new(m, false)])).Message));

        File.Move(Path.Combine(_game.Mods, "A_P.ucas"), Path.Combine(_game.Mods, "B.ucas"));
        Assert.Contains("não está mais onde estava", Assert.Throws<InstallException>(() => _installer.PlanToggle([new(mod, false)])).Message);
        Assert.Contains("está incompleto", Assert.Throws<InstallException>(() => _installer.PlanToggle([new(Mod("A_P"), false)])).Message);
    }

    /// <summary>Ligar e desligar entra na mesma fila das trocas de perfil: só a última mudança pode ser desfeita.</summary>
    [Fact]
    public void Depois_de_uma_troca_de_perfil_desfaz_primeiro_o_que_veio_por_ultimo()
    {
        Add("A_P", "a");
        Add("B_P", "b");
        var before = DiskMods.Snapshot(_game.Paks);
        var all = _installer.Capture("Tudo", Scan());
        var plan = _installer.PlanSwitch(all with { Name = "Só o A", Mods = [all.Mods[0]] }, Scan());
        var first = _installer.Switch(plan, plan.Code);
        var second = Toggle(true, Mod("B_P"));

        Assert.True(_installer.LastSwitch()!.Value.Record.IsToggle);
        Assert.Contains("Só a última mudança", Assert.Throws<InstallException>(() => _installer.PlanSwitchBack(first)).Message);
        _installer.SwitchBack(second, _installer.PlanSwitchBack(second).Code);
        _installer.SwitchBack(first, _installer.PlanSwitchBack(first).Code);
        Assert.Equal(before, DiskMods.Snapshot(_game.Paks));
        Assert.True(_installer.PlanSwitch(all, Scan()).IsCurrent);
    }

    private string Toggle(bool on, params ModPackage[] mods)
    {
        var plan = _installer.PlanToggle([.. mods.Select(m => new ModToggle(m, on))]);
        return _installer.Switch(plan, plan.Code);
    }

    private ModPackage Mod(string name) => Scan().Single(m => m.Name == name);

    private List<ModPackage> Scan() => DiskMods.Scan(_game);

    private void Add(string id, string content, string root = "~mods", bool disabled = false) => DiskMods.Add(_game, id, content, root, disabled);

    private IEnumerable<string> Parents(string file)
    {
        for (var folder = Path.GetDirectoryName(file)!; folder != _game.Paks; folder = Path.GetDirectoryName(folder)!) yield return folder;
    }

    private void AssertSame(int seed, SortedDictionary<string, string> expected)
    {
        var actual = DiskMods.Snapshot(_game.Paks);
        Assert.True(expected.SequenceEqual(actual), $"Semente {seed}. Faltou ou mudou: {string.Join(", ", expected.Except(actual).Select(f => f.Key))}. Sobrou: {string.Join(", ", actual.Except(expected).Select(f => f.Key))}.");
    }

    private void Populate(Random random)
    {
        Directory.CreateDirectory(_game.Mods);
        string[] folders = ["", "F/", "F/G/", "outra cópia 2/", "Ação/"];
        var used = new HashSet<string>();
        _count = 0;
        for (var i = random.Next(3, 10); i > 0; i--)
        {
            var id = folders[random.Next(folders.Length)] + (random.Next(2) == 0 ? "A_P" : "B_P");
            var (root, disabled) = random.Next(5) switch { 0 => ("~mods", true), 1 or 2 => ("~mods_disabled", true), _ => ("~mods", false) };
            if (!used.Add($"{root}{disabled}{id}")) continue;
            Add(id, $"{id} {random.Next(3)}", root, disabled);
            if (!disabled) _count++;
        }
        if (random.Next(2) == 0)
        {
            Directory.CreateDirectory(Path.Combine(_game.Mods, "F"));
            File.WriteAllText(Path.Combine(_game.Mods, "F", "leia.txt"), "do autor");
        }
        if (random.Next(2) == 0) Directory.CreateDirectory(Path.Combine(_game.Mods, "F", "Vazia"));
    }

    private async Task InstallAsync(params ModPackage[] disable)
    {
        var directory = Directory.CreateDirectory(_root.Combine("saida", Package)).FullName;
        var outputs = new List<FileRecord>();
        foreach (var extension in DiskMods.Extensions)
        {
            var file = Path.Combine(directory, Package + extension);
            File.WriteAllText(file, "v1" + extension);
            outputs.Add(new FileRecord(Path.GetFileName(file), new FileInfo(file).Length, await FileHasher.Instance.Sha256Async(file, Cancellation)));
        }
        var manifest = Interface.Samples.Manifest(Package, PackageKind.Merge, Interface.Samples.Build) with { Outputs = outputs };
        manifest.Save(Path.Combine(directory, BuildManifest.FileName));
        var plan = await _installer.PlanAsync(directory, manifest, disable, cancellation: Cancellation);
        _installer.Execute(plan, plan.Code);
    }
}

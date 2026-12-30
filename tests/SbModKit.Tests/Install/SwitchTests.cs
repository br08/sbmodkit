using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Scanner;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;

namespace SbModKit.Tests.Install;

/// <summary>Trocas de perfil, sempre numa instalação falsa, em pasta temporária.</summary>
public sealed class SwitchTests : IDisposable
{
    private const string Package = "00_Merged_P";

    private static readonly string[] Extensions = DiskMods.Extensions;

    private readonly TempDirectory _root = new(Path.GetTempPath(), "sbmodkit-perfis");
    private readonly GameLayout _game;
    private readonly Installer _installer;

    public SwitchTests()
    {
        _game = new GameLayout(_root.Combine("Stellar Blade"));
        Directory.CreateDirectory(_game.Mods);
        _installer = new Installer(_game, FileHasher.Instance, _root.Combine("registros"));
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose() => _root.Dispose();

    /// <summary>Critério de aceite dos perfis, com a varredura de verdade e os tipos de arquivo que há numa pasta real.</summary>
    [Fact]
    public async Task Salvar_trocar_e_voltar_deixa_mods_identica_byte_a_byte()
    {
        var fixture = new GameFixture();
        fixture.RequireTools();
        Put("~mods/Cabelo #1/Azul_P", await Trio(1));
        Put("~mods/9_Trajes/Sub pasta/Traje (2)_P", await Trio(2));
        Put("~mods/Solto_P", await Trio(3));
        Put("~mods/Renomeado/Velho_P", await Trio(4), disabled: true);
        Put("~mods_disabled/Dano/Dano_P", await Trio(5), disabled: true);
        Put("LogicMods/Corrida/Corrida_P", await Trio(6));
        foreach (var file in (string[])["~mods/Cabelo #1/Readme.txt", "~mods/9_Trajes/Antigo_P.zip", "~mods/Incompleto/Meio_P.utoc"]) Write(file, file);
        Directory.CreateDirectory(Path.Combine(_game.Mods, "Vazia"));
        await InstallAsync("v1", (await ScanAsync()).Single(m => m.Name == "Solto_P"));
        var before = Snapshot();

        var everything = _installer.Capture("Tudo", await ScanAsync());
        var only = everything with { Name = "Só o dano", Mods = [.. _installer.Capture("x", await ScanAsync()).Mods.Where(m => m.Name == "Azul_P"), await ProfileOfAsync("Dano_P", "Dano/Dano_P"), await ProfileOfAsync("Velho_P", "Vazia/Velho_P")] };
        Switch(only, await ScanAsync());

        // Só valem os três do perfil, e nada do que não é um mod saiu do lugar.
        Assert.Equal(["Cabelo #1/Azul_P", "Dano/Dano_P", "Vazia/Velho_P"], (await ScanAsync()).Where(m => m.Enabled && m.IsMergeable).Select(m => m.Id));
        Assert.False(Directory.Exists(Path.Combine(_game.Mods, Package)));
        Assert.False(Directory.Exists(Path.Combine(_game.Mods, "9_Trajes", "Sub pasta")));
        Assert.True(File.Exists(Path.Combine(_game.Mods, "9_Trajes", "Antigo_P.zip")));
        Assert.True(File.Exists(Path.Combine(_game.Mods, "Incompleto", "Meio_P.utoc")));
        Assert.True(_installer.PlanSwitch(only, await ScanAsync()).IsCurrent);
        Assert.False(_installer.PlanSwitch(everything, await ScanAsync()).IsCurrent);

        Switch(everything, await ScanAsync());

        Assert.Equal(before, Snapshot());
        Assert.True(_installer.PlanSwitch(everything, await ScanAsync()).IsCurrent);

        async Task<IReadOnlyList<ModPackage>> ScanAsync() =>
            (await new GameScanner(fixture.Retoc, fixture.Repak, FileHasher.Instance).ScanAsync(_game, new GameBuild(new string('0', 64), DateTimeOffset.UnixEpoch), cancellation: Cancellation)).Mods;

        async Task<ProfileMod> ProfileOfAsync(string name, string id) =>
            new(id, (await ScanAsync()).Single(m => m.Name == name).Fingerprint, [.. Extensions.Select(e => id + e)]);

        Task<(string Name, byte[] Content)[]> Trio(int seed) => SyntheticMod.CreateAsync(fixture.Retoc, "Mod_P", seed, $"/Game/Local/Data/Tabela{seed}");
    }

    /// <summary>
    /// Centenas de instalações sorteadas, com cópias do mesmo mod, versões que disputam o mesmo lugar e mods que trocam de
    /// pasta entre si. Em cada uma: ir e voltar, falhar num passo qualquer e ser interrompida num passo qualquer.
    /// </summary>
    [Fact]
    public void Em_qualquer_instalacao_a_volta_a_falha_e_a_interrupcao_deixam_tudo_como_era()
    {
        var waited = RandomInstalls.Run<SwitchTests, bool>(500, (install, seed) => install.GoAndComeBack(seed));
        Assert.True(waited.Count > 350, $"Só {waited.Count} trocas.");
        Assert.True(waited.Count(w => w) > 100, $"Só {waited.Count(w => w)} trocas em que um mod espera o lugar de outro.");
    }

    /// <summary>Uma instalação sorteada.</summary>
    /// <returns>Se um mod esperou o lugar de outro; nulo se não houve troca.</returns>
    private bool? GoAndComeBack(int seed)
    {
        var random = new Random(seed);
        foreach (var folder in (string[])[_game.Paks, _root.Combine("registros")]) if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        Populate(random);
        var before = Snapshot();
        var mods = Scan();
        var home = _installer.Capture("Casa", mods);
        var away = Shuffle(home, random);
        SwitchPlan plan;
        try
        {
            plan = _installer.PlanSwitch(away, mods);
        }
        catch (InstallException e) when (e.Message.Contains("já existe outro arquivo", StringComparison.Ordinal))
        {
            // O sorteio pôs um mod no lugar de um desativado que não é do perfil.
            AssertSame(seed, before, Snapshot());
            return null;
        }
        AssertSame(seed, before, Snapshot());
        if (plan.Steps.Count == 0) return null;

        // Falha: alguém põe um arquivo no lugar depois do plano.
        var blocked = plan.Steps[random.Next(plan.Steps.Count)].Target;
        if (!File.Exists(blocked))
        {
            var existed = Directory.Exists(Path.GetDirectoryName(blocked)!);
            Directory.CreateDirectory(Path.GetDirectoryName(blocked)!);
            File.WriteAllText(blocked, "outro");
            var withOther = Snapshot();
            Assert.Contains("falhou e foi desfeita", Assert.Throws<InstallException>(() => { _installer.Switch(plan, plan.Code); }).Message);
            AssertSame(seed, withOther, Snapshot());
            File.Delete(blocked);
            if (!existed) DeleteEmptyParents(blocked);
            AssertSame(seed, before, Snapshot());
        }

        // Interrupção: só uma parte dos passos foi feita, e o registro não tem fim.
        var done = random.Next(1, plan.Steps.Count);
        if (plan.Steps.Count > 1)
        {
            var record = Interrupt(plan, done);
            var halfway = Scan();
            Assert.Contains("foi interrompida no meio", Assert.Throws<InstallException>(() => _installer.PlanSwitch(home, halfway)).Message);
            Assert.Contains("foi interrompida no meio", Assert.Throws<InstallException>(() => _installer.Capture("x", halfway)).Message);
            var undo = _installer.PlanSwitchBack(record);
            Assert.Equal(done, undo.Steps.Count);
            _installer.SwitchBack(record, undo.Code);
            AssertSame(seed, before, Snapshot());
        }

        // Ida: só o que o perfil pede vale, no lugar que ele diz.
        var path = Switch(away, mods);
        var after = Scan();
        Assert.True(_installer.PlanSwitch(away, after).IsCurrent);
        Assert.Equal(away.Mods.Where(m => m.IsOn).Select(m => (m.Id, m.Fingerprint)).Order(), after.Where(m => m.Enabled).Select(m => (m.Id, m.Fingerprint)).Order());
        Assert.DoesNotContain(Snapshot().Keys, f => f.EndsWith(Installer.TempSuffix, StringComparison.Ordinal));

        // Volta: pelo perfil ou desfazendo.
        if (random.Next(2) == 0)
        {
            Switch(home, after);
            AssertSame(seed, InMods(before), InMods(Snapshot()));
        }
        else
        {
            _installer.SwitchBack(path, _installer.PlanSwitchBack(path).Code);
            AssertSame(seed, before, Snapshot());
        }
        return plan.Steps.Any(s => s.Target.EndsWith(Installer.TempSuffix, StringComparison.Ordinal));
    }

    [Fact]
    public void O_que_sai_vai_para_mods_disabled_e_o_plano_diz_o_que_muda_sem_tocar_em_nada()
    {
        Add("Fica/Fica_P", "fica");
        Add("Sai/Sai_P", "sai");
        Add("Muda/Muda_P", "muda");
        Add("Entra/Entra_P", "entra", "~mods_disabled");
        var profile = Profile(("Fica/Fica_P", "fica"), ("1_Muda/Muda_P", "muda"), ("Entra/Entra_P", "entra"));
        var before = Snapshot();

        var plan = _installer.PlanSwitch(profile, Scan());

        Assert.Equal(before, Snapshot());
        Assert.Equal([("Entra/Entra_P", SwitchChange.Enters), ("1_Muda/Muda_P", SwitchChange.Moves), ("Sai/Sai_P", SwitchChange.Leaves)], plan.Mods.Select(m => (m.Mod, m.Change)).OrderBy(m => m.Mod[0] == 'S').ThenByDescending(m => m.Mod, StringComparer.Ordinal));
        Assert.Equal(["~mods/Muda", "~mods/Sai", "~mods_disabled/Entra"], plan.EmptyFolders.Select(f => Path.GetRelativePath(_game.Paks, f).Replace('\\', '/')).Order(StringComparer.Ordinal));
        // Primeiro o que sai, e o .pak dele antes do resto; o .pak do que entra, depois.
        Assert.EndsWith("Sai_P.pak", plan.Steps[0].Source);
        Assert.All(plan.Steps.Where(s => s.Mod == "Entra/Entra_P").SkipLast(1), s => Assert.DoesNotContain(".pak", s.Source));

        Assert.Contains("confirmação não corresponde", Assert.Throws<InstallException>(() => { _installer.Switch(plan, "sim"); }).Message);
        Assert.Equal(before, Snapshot());
        _installer.Switch(plan, plan.Code);

        Assert.Equal("sai.pak", Read("~mods_disabled/Sai/Sai_P.pak.disabled"));
        Assert.Equal("muda.utoc", Read("~mods/1_Muda/Muda_P.utoc"));
        Assert.Contains("Não há nada a mover", Assert.Throws<InstallException>(() => { _installer.Switch(_installer.PlanSwitch(profile, Scan()), _installer.PlanSwitch(profile, Scan()).Code); }).Message);
    }

    [Fact]
    public async Task O_pacote_sai_com_o_manifesto_e_a_instalacao_dele_so_se_desfaz_com_ele_ligado()
    {
        Add("Original/Original_P", "original");
        Add("Outro/Outro_P", "outro");
        await InstallAsync("v1", Scan().Single(m => m.Name == "Original_P"));
        var installed = Snapshot();
        var with = _installer.Capture("Com o pacote", Scan());
        Switch(Profile(("Outro/Outro_P", "outro")), Scan());

        Assert.True(File.Exists(Path.Combine(_game.DisabledMods, Package, "manifest.json.disabled")));
        Assert.False(Directory.Exists(Path.Combine(_game.Mods, Package)));
        // Desfazer agora religaria o original e deixaria o pacote perdido em ~mods_disabled.
        var record = _installer.FindRecord(Package);
        var refused = Assert.Throws<InstallException>(() => _installer.PlanRollback(record)).Message;
        Assert.StartsWith($"{Package} está desligado, em {Path.Combine(_game.DisabledMods, Package)}.", refused);

        Switch(with, Scan());
        Assert.Equal(installed, Snapshot());
        _installer.Rollback(record, _installer.PlanRollback(record).Code);
        Assert.Equal(["Original/Original_P", "Outro/Outro_P"], Scan().Where(m => m.Enabled).Select(m => m.Id));
        Assert.False(Directory.Exists(_game.DisabledMods));
    }

    /// <summary>O manifesto com .disabled no nome não desliga o pacote: o jogo não o lê.</summary>
    [Fact]
    public async Task Um_pacote_ligado_com_o_manifesto_renomeado_e_guardado_como_ligado()
    {
        await InstallAsync("v1");
        File.Move(Path.Combine(_game.Mods, Package, "manifest.json"), Path.Combine(_game.Mods, Package, "manifest.json.disabled"));

        var profile = _installer.Capture("Ligado", Scan());

        Assert.True(Assert.Single(profile.Mods).IsOn);
        Directory.Delete(Path.Combine(_game.Mods, Package), recursive: true);
        Assert.Equal([$"{Package}/{Package}"], _installer.PlanSwitch(profile, Scan()).Missing);
    }

    [Fact]
    public async Task Pacote_que_o_usuario_apagou_a_mao_continua_podendo_ser_desfeito()
    {
        Add("Original/Original_P", "original");
        await InstallAsync("v1", Scan().Single());
        Directory.Delete(Path.Combine(_game.Mods, Package), recursive: true);
        // Uma versão antiga dele, com o mesmo .pak, não é a que foi instalada.
        Add($"{Package}/{Package}", "v0", "~mods_disabled");
        File.WriteAllText(Path.Combine(_game.DisabledMods, Package, Package + ".pak.disabled"), "v1.pak");
        var record = _installer.FindRecord(Package);

        _installer.Rollback(record, _installer.PlanRollback(record).Code);

        Assert.Equal(["Original/Original_P"], Scan().Where(m => m.Enabled).Select(m => m.Id));
    }

    [Fact]
    public void Um_mod_atualizado_vale_no_lugar_do_que_o_perfil_guardou()
    {
        Add("Dano/Dano_P", "dano 1");
        Add("Luz/Luz_P", "luz 1");
        Add("Cor/Cor_P", "cor 1");
        var profile = _installer.Capture("Guardado", Scan());
        Directory.Delete(_game.Mods, recursive: true);
        // Um no mesmo lugar, outro numa pasta nova e desligado, e o terceiro com duas versões que servem igualmente.
        Add("Dano/Dano_P", "dano 2");
        Add("Luz v2/Luz_P", "luz 2", "~mods_disabled");
        Add("Cor a/Cor_P", "cor a", "~mods_disabled");
        Add("Cor b/Cor_P", "cor b", "~mods_disabled");

        var plan = _installer.PlanSwitch(profile, Scan());

        Assert.Equal(["Dano/Dano_P", "Luz/Luz_P"], plan.Changed.Order());
        Assert.Equal(["Cor/Cor_P"], plan.Missing);
        Assert.False(plan.IsCurrent);
        _installer.Switch(plan, plan.Code);
        Assert.Equal([("Dano/Dano_P", "dano 2"), ("Luz/Luz_P", "luz 2")], Scan().Where(m => m.Enabled).Select(m => (m.Id, m.Fingerprint)));
    }

    [Fact]
    public void Sem_o_conteudo_guardado_um_mod_que_continua_la_com_outra_versao_nao_sai()
    {
        Add("Dano v2/Dano_P", "dano 2");
        var plan = _installer.PlanSwitch(Profile(("Dano/Dano_P", "dano 1")), Scan());

        Assert.Empty(plan.Steps);
        Assert.Equal(["Dano/Dano_P"], plan.Changed);
    }

    [Fact]
    public void Um_trio_incompleto_nao_serve_no_lugar_de_um_mod_que_sumiu()
    {
        Write("~mods_disabled/Dano/Dano_P.utoc.disabled", "dano 2.utoc");
        Write("~mods_disabled/Dano/Dano_P.pak.disabled", "dano 2.pak");
        var plan = _installer.PlanSwitch(Profile(("Dano/Dano_P", "dano 1")), Scan());

        Assert.Empty(plan.Steps);
        Assert.Equal((0, "Dano/Dano_P"), (plan.Changed.Count, Assert.Single(plan.Missing)));
    }

    [Fact]
    public void So_a_ultima_troca_pode_ser_desfeita_e_so_se_nada_mudou_depois()
    {
        Add("A_P", "a");
        Add("B_P", "b");
        var first = Switch(Profile(("A_P", "a")), Scan());
        var second = Switch(Profile(("B_P", "b")), Scan());

        Assert.Contains("Só a última mudança", Assert.Throws<InstallException>(() => _installer.PlanSwitchBack(first)).Message);
        var back = _installer.PlanSwitchBack(second);
        Assert.Equal([("A_P", SwitchChange.Enters), ("B_P", SwitchChange.Leaves)], back.Mods.Select(m => (m.Mod, m.Change)).Order());
        Assert.Throws<InvalidOperationException>(() => { _installer.Switch(back, back.Code); });

        File.Move(Path.Combine(_game.Mods, "B_P.ucas"), Path.Combine(_game.Mods, "C_P.ucas"));
        Assert.Contains("mudaram de lugar depois dela", Assert.Throws<InstallException>(() => _installer.PlanSwitchBack(second)).Message);
        File.Move(Path.Combine(_game.Mods, "C_P.ucas"), Path.Combine(_game.Mods, "B_P.ucas"));
        _installer.SwitchBack(second, _installer.PlanSwitchBack(second).Code);
        Assert.Equal(["A_P"], Scan().Where(m => m.Enabled).Select(m => m.Id));
        Assert.Contains("já foi desfeita", Assert.Throws<InstallException>(() => _installer.PlanSwitchBack(second)).Message);
        // Agora a primeira é a última que vale.
        Assert.NotEmpty(_installer.PlanSwitchBack(first).Steps);
        // Os registros das trocas não aparecem entre os das instalações.
        Assert.Empty(_installer.Records());
        Assert.Equal(2, _installer.Switches().Count);
    }

    [Fact]
    public async Task Com_uma_troca_pela_metade_nada_mais_mexe_nos_mods()
    {
        Add("A_P", "a");
        Add("B_P", "b");
        await InstallAsync("v1");
        var install = _installer.FindRecord(Package);
        var plan = _installer.PlanSwitch(Profile(("A_P", "a")), Scan());
        var record = Interrupt(plan, 2);

        Assert.Contains("foi interrompida no meio", (await Assert.ThrowsAsync<InstallException>(() => InstallAsync("v2"))).Message);
        Assert.Contains("foi interrompida no meio", Assert.Throws<InstallException>(() => _installer.PlanRollback(install)).Message);
        // A tela Pacotes diz o mesmo antes de alguém tentar.
        Assert.Equal(Assert.Throws<InstallException>(() => _installer.PlanRollback(install)).Message, Assert.Single(_installer.ForeseeUndo([InstallRecord.Load(install)])).Refusal);

        _installer.SwitchBack(record, _installer.PlanSwitchBack(record).Code);
        Assert.NotEmpty(_installer.PlanRollback(install).Steps);
    }

    /// <summary>
    /// Desfazer também pode ser interrompido. O registro precisa dizer isso antes do primeiro passo, ou os mods divididos
    /// entre duas pastas contariam como faltando.
    /// </summary>
    [Fact]
    public void Desfazer_uma_troca_que_para_no_meio_pode_ser_retomado()
    {
        Add("A_P", "a");
        Add("B_P", "b");
        Add("C_P", "c", "~mods_disabled");
        var before = Snapshot();
        var home = _installer.Capture("Casa", Scan());
        var record = Switch(Profile(("C_P", "c")), Scan());
        var after = Snapshot();

        // Sem conseguir anotar o começo, nada pode sair do lugar.
        if (!OperatingSystem.IsWindows())
        {
            var folder = Path.GetDirectoryName(record)!;
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            try
            {
                Assert.ThrowsAny<Exception>(() => _installer.SwitchBack(record, _installer.PlanSwitchBack(record).Code));
            }
            finally
            {
                File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
            Assert.Equal(after, Snapshot());
        }

        // Para em cada um dos passos da volta.
        var steps = _installer.PlanSwitchBack(record).Steps;
        for (var done = 1; done <= steps.Count; done++)
        {
            (SwitchRecord.Load(record) with { FinishedAt = null }).Save(record);
            foreach (var step in steps.Take(done))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(step.Target)!);
                File.Move(step.Source, step.Target);
            }
            if (done == steps.Count) break;
            Assert.Contains("foi interrompida no meio", Assert.Throws<InstallException>(() => _installer.PlanSwitch(home, Scan())).Message);
            _installer.SwitchBack(record, _installer.PlanSwitchBack(record).Code);
            AssertSame(done, before, Snapshot());
            record = Switch(Profile(("C_P", "c")), Scan());
            steps = _installer.PlanSwitchBack(record).Steps;
        }
        // Só faltou anotar o fim: não há o que desfazer, e nada mais fica travado.
        Assert.Null(_installer.LastSwitch());
        Assert.True(_installer.PlanSwitch(home, Scan()).IsCurrent);
    }

    /// <summary>Uma troca que parou antes do primeiro passo deixa um registro que outra, depois dela, não pode fazer parecer pela metade.</summary>
    [Fact]
    public void Um_registro_velho_sem_nada_feito_nao_trava_depois_de_outra_troca()
    {
        Add("A_P", "a");
        Add("B_P", "b");
        Add("C_P", "c");
        Interrupt(_installer.PlanSwitch(Profile(("C_P", "c")), Scan()), done: 0);

        var record = Switch(Profile(("B_P", "b"), ("C_P", "c")), Scan());

        Assert.Null(_installer.FindInterruption());
        Assert.Equal(record, _installer.LastSwitch()?.Path);
        _installer.SwitchBack(record, _installer.PlanSwitchBack(record).Code);
        Assert.Equal(3, Scan().Count(m => m.Enabled));
        Assert.Null(_installer.LastSwitch());
    }

    [Fact]
    public void Desfazer_que_falha_deixa_a_troca_como_estava()
    {
        Add("A_P", "a");
        Add("B_P", "b");
        var record = Switch(Profile(("A_P", "a")), Scan());
        var plan = _installer.PlanSwitchBack(record);
        var finished = SwitchRecord.Load(record).FinishedAt;
        if (OperatingSystem.IsWindows()) return;
        // O último arquivo não pode sair de onde está: a pasta dele não deixa.
        File.SetUnixFileMode(_game.DisabledMods, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            Assert.Contains("nada mudou", Assert.Throws<InstallException>(() => _installer.SwitchBack(record, plan.Code)).Message);
        }
        finally
        {
            File.SetUnixFileMode(_game.DisabledMods, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        Assert.Equal(finished, SwitchRecord.Load(record).FinishedAt);
        _installer.SwitchBack(record, _installer.PlanSwitchBack(record).Code);
        Assert.Equal(["A_P", "B_P"], Scan().Where(m => m.Enabled).Select(m => m.Id));
    }

    [Fact]
    public async Task Com_uma_instalacao_pela_metade_nao_se_desfaz_uma_troca()
    {
        Add("A_P", "a");
        Add("B_P", "b");
        var switched = Switch(Profile(("A_P", "a")), Scan());
        await InstallAsync("v1");
        var path = _installer.FindRecord(Package);
        (InstallRecord.Load(path) with { FinishedAt = null }).Save(path);

        Assert.Contains($"Desfaça-a antes: sbmod rollback {Package}", Assert.Throws<InstallException>(() => _installer.PlanSwitchBack(switched)).Message);
    }

    [Fact]
    public async Task Com_uma_instalacao_pela_metade_nao_se_troca_de_perfil()
    {
        Add("A_P", "a");
        await InstallAsync("v1");
        var path = _installer.FindRecord(Package);
        (InstallRecord.Load(path) with { FinishedAt = null }).Save(path);

        Assert.Contains($"Desfaça-a antes: sbmod rollback {Package}", Assert.Throws<InstallException>(() => _installer.PlanSwitch(Profile(("A_P", "a")), Scan())).Message);

        // Um registro velho, sem mais nada a desfazer, não trava as trocas para sempre.
        Directory.Delete(Path.Combine(_game.Mods, Package), recursive: true);
        Assert.True(_installer.PlanSwitch(Profile(("A_P", "a")), Scan()).IsCurrent);
    }

    [Fact]
    public void Perfil_ou_registro_editado_nao_consegue_mexer_fora_das_pastas_de_mods()
    {
        Add("A_P", "a");
        Assert.All((string[])["../../A_P", "Pasta/../../A_P", "/tmp/A_P", @"C:\A_P", @"..\A_P", "./A_P", ".. /A_P", "... /A_P"], id =>
            Assert.Contains("aponta para fora de ~mods", Assert.Throws<InstallException>(() => _installer.PlanSwitch(Profile((id, "a")), Scan())).Message));

        var record = Switch(Profile(("Nova/A_P", "a")), Scan());
        var loaded = SwitchRecord.Load(record);
        (loaded with { Steps = [.. loaded.Steps.Select(s => s with { Source = _root.Combine("fora", Path.GetFileName(s.Source)) })] }).Save(record);
        Assert.Contains("aponta para fora das pastas de mods", Assert.Throws<InstallException>(() => _installer.PlanSwitchBack(record)).Message);
    }

    [Fact]
    public void Perfis_sao_guardados_pelo_nome_sem_passar_por_cima_de_outro()
    {
        Add("Pasta/A_P", "a");
        Add("Pasta/B_P", "b", disabled: true);
        var store = new ProfileStore(_root.Combine("perfis"));
        Assert.Empty(store.All());
        var profile = _installer.Capture("  Só o Cabelo ", Scan());

        store.Save(profile);

        var saved = store.Get("só o cabelo");
        Assert.Equal("Só o Cabelo", saved.Name);
        Assert.Equal([("Pasta/A_P", "a", true), ("Pasta/B_P", "b", false)], saved.Mods.Select(m => (m.Id, m.Fingerprint, m.IsOn)));
        Assert.Equal(["Pasta/A_P.pak", "Pasta/A_P.ucas", "Pasta/A_P.utoc"], saved.Mods[0].Files);
        Assert.True(_installer.PlanSwitch(saved, Scan()).IsCurrent);

        Assert.Equal("Já existe um perfil chamado Só o Cabelo.", Assert.Throws<InstallException>(() => store.Save(profile with { Name = "SÓ O CABELO" })).Message);
        store.Save(profile with { Name = "SÓ O CABELO", Mods = [] }, replace: true);
        Assert.Equal(("SÓ O CABELO", 0), (Assert.Single(store.All()).Name, store.All()[0].Mods.Count));
        Assert.All((string[])["", " ", "a/b", "a:b", "fim.", "nul", "Com1.x", new string('x', 81)], name => Assert.Throws<InstallException>(() => store.Save(profile with { Name = name })));
        Assert.Single(Directory.GetFiles(_root.Combine("perfis")));

        File.WriteAllText(_root.Combine("perfis", "quebrado.json"), "{");
        var unreadable = new List<string>();
        Assert.Equal("SÓ O CABELO", Assert.Single(store.All(unreadable)).Name);
        Assert.Contains("quebrado.json", Assert.Single(unreadable));
        // O nome dele continua ocupado: guardar outro por cima só com o pedido.
        Assert.Equal("Já existe um perfil chamado quebrado.", Assert.Throws<InstallException>(() => store.Save(profile with { Name = "Quebrado" })).Message);
        Assert.Contains("quebrado.json", Assert.Throws<InstallException>(() => store.Get("quebrado")).Message);
    }

    [Fact]
    public void Um_perfil_pode_mudar_de_nome_e_ser_apagado_sem_mexer_nos_outros_nem_nos_mods()
    {
        Add("A_P", "a");
        var store = new ProfileStore(_root.Combine("perfis"));
        Assert.Equal("Não há um perfil chamado \"Tudo\": nenhum foi guardado ainda.", Assert.Throws<InstallException>(() => store.Delete("Tudo")).Message);
        store.Save(_installer.Capture("Tudo", Scan()));
        store.Save(_installer.Capture("Outro", Scan()));
        var before = Snapshot();

        Assert.Equal("Já existe um perfil chamado Outro.", Assert.Throws<InstallException>(() => store.Rename("tudo", "OUTRO")).Message);
        Assert.Throws<InstallException>(() => store.Rename("tudo", "a/b"));
        Assert.Equal("Combate", store.Rename("tudo", " Combate "));
        Assert.Equal("COMBATE", store.Rename("Combate", "COMBATE"));
        Assert.Equal(["COMBATE", "Outro"], store.All().Select(p => p.Name));
        Assert.Equal("a", store.Get("combate").Mods.Single().Fingerprint);
        Assert.Equal(2, Directory.GetFiles(_root.Combine("perfis")).Length);

        // Um arquivo copiado à mão é outro perfil, com o nome que ganhou.
        File.Copy(_root.Combine("perfis", "Outro.json"), _root.Combine("perfis", "Cópia.json"));
        Assert.Equal(["COMBATE", "Cópia", "Outro"], store.All().Select(p => p.Name));

        Assert.Equal("COMBATE", store.Delete("combate"));
        Assert.Equal("Não há um perfil chamado \"combate\". Os guardados são: Cópia, Outro.", Assert.Throws<InstallException>(() => store.Delete("combate")).Message);
        Assert.Equal(before, Snapshot());
    }

    private string Switch(ModProfile profile, IReadOnlyList<ModPackage> mods)
    {
        var plan = _installer.PlanSwitch(profile, mods);
        return _installer.Switch(plan, plan.Code);
    }

    /// <summary>Faz só os primeiros passos, como se a energia caísse no meio.</summary>
    private string Interrupt(SwitchPlan plan, int done)
    {
        var path = _root.Combine("registros", $"{Guid.NewGuid():N}{SwitchRecord.FileSuffix}");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var created = plan.Steps.SelectMany(s => Parents(s.Target)).Distinct().Where(d => !Directory.Exists(d)).ToList();
        new SwitchRecord { Profile = plan.Profile, StartedAt = DateTimeOffset.Now, Steps = plan.Steps, Mods = plan.Mods, CreatedFolders = created }.Save(path);
        foreach (var step in plan.Steps.Take(done))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(step.Target)!);
            File.Move(step.Source, step.Target);
        }
        return path;
    }

    private IEnumerable<string> Parents(string file)
    {
        for (var folder = Path.GetDirectoryName(file)!; folder != _game.Paks; folder = Path.GetDirectoryName(folder)!) yield return folder;
    }

    private void DeleteEmptyParents(string file)
    {
        foreach (var folder in Parents(file)) if (folder != _game.Mods && Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
    }

    private async Task InstallAsync(string content, params ModPackage[] disable)
    {
        var directory = Directory.CreateDirectory(_root.Combine("saida " + content, Package)).FullName;
        var outputs = new List<FileRecord>();
        foreach (var extension in Extensions)
        {
            var file = Path.Combine(directory, Package + extension);
            File.WriteAllText(file, content + extension);
            outputs.Add(new FileRecord(Path.GetFileName(file), new FileInfo(file).Length, await FileHasher.Instance.Sha256Async(file, Cancellation)));
        }
        var manifest = Interface.Samples.Manifest(Package, PackageKind.Merge, Interface.Samples.Build) with { Outputs = outputs };
        manifest.Save(Path.Combine(directory, BuildManifest.FileName));
        var plan = await _installer.PlanAsync(directory, manifest, disable, cancellation: Cancellation);
        _installer.Execute(plan, plan.Code);
    }

    private static ModProfile Profile(params (string Id, string Content)[] mods) => new()
    {
        Name = "Perfil", SavedAt = DateTimeOffset.UnixEpoch, Mods = [.. mods.Select(m => new ProfileMod(m.Id, m.Content, [.. Extensions.Select(e => m.Id + e)]))],
    };

    private void Add(string id, string content, string root = "~mods", bool disabled = false) => DiskMods.Add(_game, id, content, root, disabled);

    private void Put(string stem, (string Name, byte[] Content)[] trio, bool disabled = false) => DiskMods.Put(_game, stem, trio, disabled);

    private void Write(string path, string content)
    {
        var file = Path.Combine(_game.Paks, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content);
    }

    private string Read(string path) => File.ReadAllText(Path.Combine(_game.Paks, path));

    /// <summary>Espalha mods, alguns repetidos e alguns no mesmo caminho, por poucas pastas, para que se esbarrem.</summary>
    private void Populate(Random random)
    {
        Directory.CreateDirectory(_game.Mods);
        var used = new HashSet<string>();
        for (var i = random.Next(2, 9); i > 0; i--)
        {
            var id = RandomId(random);
            var (root, disabled) = random.Next(5) switch { 0 => ("~mods", true), 1 or 2 => ("~mods_disabled", true), _ => ("~mods", false) };
            if (used.Add($"{root}{disabled}{id}")) Add(id, $"{id[(id.LastIndexOf('/') + 1)..]} {random.Next(3)}", root, disabled);
        }
        if (random.Next(2) == 0) Write($"~mods/{RandomFolder(random)}leia.txt", "do autor");
        if (random.Next(2) == 0) Write($"~mods/{RandomFolder(random)}A_P.zip", "compactado");
        if (random.Next(2) == 0) Directory.CreateDirectory(Path.Combine(_game.Mods, RandomFolder(random), random.Next(2) == 0 ? "Vazia" : "F"));
    }

    private static string RandomFolder(Random random) => random.Next(4) switch { 0 => "", 1 => "E/", 2 => "E/Sub/", _ => "F/" };

    private static string RandomId(Random random) => RandomFolder(random) + random.Next(3) switch { 0 => "A_P", 1 => "B_P", _ => "C_P" };

    /// <summary>Outro perfil com os mods que existem: alguns ligados, uns no lugar em que estão e outros em lugares sorteados.</summary>
    private ModProfile Shuffle(ModProfile home, Random random)
    {
        var mods = new List<ProfileMod>();
        var used = new HashSet<string>();
        var all = Scan();
        // Às vezes, os ligados trocam de lugar entre si: cada um fica no do seguinte.
        var ring = random.Next(2) == 0 ? all.Where(m => m.Enabled).OrderBy(_ => random.Next()).ToList() : [];
        foreach (var mod in all.OrderBy(m => !ring.Contains(m)).ThenBy(_ => random.Next()))
        {
            if (random.Next(ring.Contains(mod) ? 8 : 3) == 0) continue;
            var id = ring.IndexOf(mod) is >= 0 and var at ? ring[(at + 1) % ring.Count].Id : random.Next(2) == 0 && mod.Folder.StartsWith(_game.Mods, StringComparison.Ordinal) ? mod.Id : RandomFolder(random) + mod.Name;
            if (used.Add(id)) mods.Add(new ProfileMod(id, mod.Fingerprint, [.. Extensions.Select(e => id + e)]));
        }
        return home with { Name = "Fora", Mods = mods };
    }

    /// <summary>A varredura, sem as ferramentas: o conteúdo do mod é o texto dos arquivos dele.</summary>
    private List<ModPackage> Scan() => DiskMods.Scan(_game);

    private SortedDictionary<string, string> Snapshot() => DiskMods.Snapshot(_game.Paks);

    private static void AssertSame(int seed, SortedDictionary<string, string> expected, SortedDictionary<string, string> actual) =>
        Assert.True(expected.SequenceEqual(actual), $"Semente {seed}. Faltou ou mudou: {string.Join(", ", expected.Except(actual).Select(f => f.Key))}. Sobrou: {string.Join(", ", actual.Except(expected).Select(f => f.Key))}.");

    private static SortedDictionary<string, string> InMods(SortedDictionary<string, string> files) => new(files.Where(f => f.Key.StartsWith("~mods/", StringComparison.Ordinal)).ToDictionary(), StringComparer.Ordinal);
}

using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;
using SbModKit.Workspace;

namespace SbModKit.Tests.Workspace;

/// <summary>O que a linha de comando e a janela usam dos perfis, numa instalação falsa em pasta temporária.</summary>
public sealed class ModProfilesTests : IDisposable
{
    private readonly TempDirectory _root = new(Path.GetTempPath(), "sbmodkit-guardados");
    private readonly GameLayout _game;
    private readonly ModProfiles _profiles;

    /// <summary>Se cada leitura da pasta pedida foi para ler de novo.</summary>
    private readonly List<bool> _scans = [];

    public ModProfilesTests()
    {
        _game = new GameLayout(_root.Combine("Stellar Blade"));
        Directory.CreateDirectory(_game.Mods);
        _profiles = new ModProfiles(_game, new Installer(_game, FileHasher.Instance, _root.Combine("registros")), new ProfileStore(_root.Combine("perfis")), (refresh, _) =>
        {
            _scans.Add(refresh);
            return Task.FromResult<IReadOnlyList<ModPackage>>(DiskMods.Scan(_game));
        });
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose() => _root.Dispose();

    [Fact]
    public async Task Guardar_trocar_desfazer_e_voltar_dizendo_sempre_qual_e_o_atual()
    {
        DiskMods.Add(_game, "Cabelo/A_P", "a");
        DiskMods.Add(_game, "B_P", "b");
        var empty = await _profiles.ViewAsync(cancellation: Cancellation);
        Assert.Equal((0, 2, null, false), (empty.Profiles.Count, empty.ModsOn, empty.LastSwitch, empty.IsSaved));

        await _profiles.SaveAsync("Tudo", cancellation: Cancellation);
        File.Delete(Path.Combine(_game.Mods, "B_P.pak"));
        File.Delete(Path.Combine(_game.Mods, "B_P.ucas"));
        File.Delete(Path.Combine(_game.Mods, "B_P.utoc"));
        await _profiles.SaveAsync("Só o cabelo", cancellation: Cancellation);
        DiskMods.Add(_game, "B_P", "b");
        var before = DiskMods.Snapshot(_game.Paks);

        var plan = await _profiles.PlanAsync("só o cabelo", Cancellation);
        Assert.True(plan.IsSaved);
        Assert.Equal((0, 1), (plan.Plan.Count(SwitchChange.Enters), plan.Plan.Count(SwitchChange.Leaves)));
        _profiles.Execute(plan, plan.Plan.Code);

        var view = await _profiles.ViewAsync(cancellation: Cancellation);
        Assert.Equal([("Só o cabelo", true), ("Tudo", false)], view.Profiles.Select(p => (p.Profile.Name, p.IsCurrent)));
        Assert.Equal((1, "Só o cabelo", null), (view.ModsOn, view.LastSwitch!.Record.Profile, view.LastSwitch.Problem));

        var undo = _profiles.PlanUndo();
        _profiles.Execute(undo, undo.Plan.Code);
        Assert.Equal(before, DiskMods.Snapshot(_game.Paks));
        Assert.Null((await _profiles.ViewAsync(cancellation: Cancellation)).LastSwitch);
        Assert.Contains("Não há uma troca", Assert.Throws<InstallException>(() => _profiles.PlanUndo()).Message);

        // O plano e o que se guarda vêm sempre da pasta como ela está na hora.
        Assert.Equal([false, true, true, true, false, false], _scans);
    }

    [Fact]
    public async Task Um_mod_que_falta_vem_com_os_compactados_que_tem_o_nome_dele()
    {
        DiskMods.Add(_game, "Cabelo/A_P", "a");
        DiskMods.Add(_game, "B_P", "b");
        await _profiles.SaveAsync("Tudo", cancellation: Cancellation);
        foreach (var file in Directory.GetFiles(_game.Mods, "*", SearchOption.AllDirectories)) File.Delete(file);
        var zip = Path.Combine(_game.Mods, "Cabelo", "A_P.zip");
        File.WriteAllText(zip, "zip");

        var plan = await _profiles.PlanAsync("Tudo", Cancellation);

        Assert.Equal([("B_P", ""), ("Cabelo/A_P", zip)], plan.Missing.Select(m => (m.Mod, string.Join('|', m.Archives))));
        Assert.False(plan.IsSaved);
        var state = Assert.Single((await _profiles.ViewAsync(cancellation: Cancellation)).Profiles);
        Assert.Equal((false, true), (state.IsCurrent, state.IsCurrentWithChanges));
    }

    [Fact]
    public async Task Um_perfil_que_nao_pode_ser_usado_ou_lido_nao_esconde_os_outros()
    {
        DiskMods.Add(_game, "A_P", "a");
        await _profiles.SaveAsync("Bom", cancellation: Cancellation);
        File.WriteAllText(_root.Combine("perfis", "Quebrado.json"), "{");
        File.WriteAllText(_root.Combine("perfis", "Fora.json"), File.ReadAllText(_root.Combine("perfis", "Bom.json")).Replace("\"A_P", "\"../A_P", StringComparison.Ordinal));

        var view = await _profiles.ViewAsync(cancellation: Cancellation);

        Assert.Equal(["Bom", "Fora"], view.Profiles.Select(p => p.Profile.Name));
        Assert.True(view.Profiles[0].IsCurrent);
        Assert.Contains("aponta para fora de ~mods", view.Profiles[1].Problem);
        Assert.Contains("Quebrado.json", Assert.Single(view.Unreadable));
        Assert.True((await _profiles.PlanAsync("Bom", Cancellation)).IsSaved);
    }

    /// <summary>Um perfil escrito à mão sem uma das listas, ou um registro que a queda de energia deixou vazio.</summary>
    [Fact]
    public async Task Um_arquivo_estragado_e_apontado_sem_derrubar_a_lista()
    {
        DiskMods.Add(_game, "A_P", "a");
        await _profiles.SaveAsync("Bom", cancellation: Cancellation);
        File.WriteAllText(_root.Combine("perfis", "Sem mods.json"), """{"format":1,"name":"x","savedAt":"2026-01-01T00:00:00Z","mods":null}""");
        File.WriteAllText(_root.Combine("perfis", "Sem arquivos.json"), """{"format":1,"name":"x","savedAt":"2026-01-01T00:00:00Z","mods":[{"id":"A_P","fingerprint":"a","files":null},null]}""");
        Assert.Equal(2, (await _profiles.ViewAsync(cancellation: Cancellation)).Unreadable.Count);

        Directory.CreateDirectory(_root.Combine("registros"));
        File.WriteAllText(_root.Combine("registros", "x" + SwitchRecord.FileSuffix), "");
        var view = await _profiles.ViewAsync(cancellation: Cancellation);
        Assert.Equal(["Bom"], view.Profiles.Select(p => p.Profile.Name));
        Assert.Contains("x" + SwitchRecord.FileSuffix, view.Interruption);
        Assert.Null(view.LastSwitch);
    }

    /// <summary>O jeito mais natural de montar um perfil à mão não desliga o mod: o jogo procura .pak em todas as subpastas.</summary>
    [Fact]
    public async Task Um_mod_arrastado_para_mods_disabled_sem_mudar_o_nome_e_apontado()
    {
        DiskMods.Add(_game, "A_P", "a");
        DiskMods.Add(_game, "Cabelo/B_P", "b");
        DiskMods.Add(_game, "C_P", "c", "~mods_disabled");
        Assert.Empty((await _profiles.ViewAsync(cancellation: Cancellation)).StillLoaded);
        Directory.Move(Path.Combine(_game.Mods, "Cabelo"), Path.Combine(_game.DisabledMods, "Cabelo"));

        Assert.Equal(["Cabelo/B_P"], (await _profiles.ViewAsync(cancellation: Cancellation)).StillLoaded);
    }

    [Fact]
    public async Task Uma_troca_interrompida_aparece_uma_vez_so_e_pode_ser_desfeita()
    {
        DiskMods.Add(_game, "A_P", "a");
        DiskMods.Add(_game, "B_P", "b");
        await _profiles.SaveAsync("Tudo", cancellation: Cancellation);
        var before = DiskMods.Snapshot(_game.Paks);
        File.WriteAllText(_root.Combine("perfis", "Nada.json"), """{"format":1,"name":"Nada","savedAt":"2026-01-01T00:00:00Z","mods":[]}""");
        var plan = (await _profiles.PlanAsync("Nada", Cancellation)).Plan;
        Directory.CreateDirectory(_root.Combine("registros"));
        new SwitchRecord { Profile = "Nada", StartedAt = DateTimeOffset.Now, Steps = plan.Steps, Mods = plan.Mods, CreatedFolders = [_game.DisabledMods] }.Save(_root.Combine("registros", "x" + SwitchRecord.FileSuffix));
        Directory.CreateDirectory(Path.GetDirectoryName(plan.Steps[0].Target)!);
        File.Move(plan.Steps[0].Source, plan.Steps[0].Target);

        var view = await _profiles.ViewAsync(cancellation: Cancellation);

        Assert.Contains("foi interrompida no meio", view.Interruption);
        Assert.All(view.Profiles, p => Assert.Equal((null, null), (p.Plan, p.Problem)));
        Assert.Null(view.LastSwitch!.Problem);
        var undo = _profiles.PlanUndo();
        _profiles.Execute(undo, undo.Plan.Code);
        Assert.Equal(before, DiskMods.Snapshot(_game.Paks));
    }

    /// <summary>Dois mods que trocam de lugar: um espera com um nome temporário, que não interessa a quem lê o plano.</summary>
    [Fact]
    public async Task O_plano_mostra_de_onde_para_onde_vai_cada_arquivo_sem_a_parada_no_meio()
    {
        DiskMods.Add(_game, "X/M_P", "a");
        DiskMods.Add(_game, "Y/M_P", "b");
        await _profiles.SaveAsync("Como era", cancellation: Cancellation);
        foreach (var file in Directory.GetFiles(_game.Mods, "*", SearchOption.AllDirectories)) File.Delete(file);
        DiskMods.Add(_game, "X/M_P", "b");
        DiskMods.Add(_game, "Y/M_P", "a");

        var plan = (await _profiles.PlanAsync("Como era", Cancellation)).Plan;

        Assert.True(plan.Steps.Count > 6);
        Assert.Equal(6, plan.Moves.Count());
        AssertWhole(plan);
        _profiles.Execute(new SwitchPreview(plan), plan.Code);
        AssertWhole(_profiles.PlanUndo().Plan);

        static void AssertWhole(SwitchPlan plan) =>
            Assert.DoesNotContain(plan.Moves, m => m.Source.EndsWith(Installer.TempSuffix, StringComparison.Ordinal) || m.Target.EndsWith(Installer.TempSuffix, StringComparison.Ordinal));
    }
}

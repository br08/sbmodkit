using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;
using SbModKit.Workspace;

namespace SbModKit.Tests.Workspace;

/// <summary>Desfazer a junção de um pacote, com o instalador de verdade numa instalação falsa.</summary>
public sealed class UnmergeTests : IDisposable
{
    private readonly TempDirectory _root = new(Path.GetTempPath(), "sbmodkit-separar");
    private readonly GameLayout _game;
    private readonly ModProfiles _profiles;

    /// <summary>Onde o workspace diria que há uma cópia de um mod que falta, pelo ID.</summary>
    private readonly Dictionary<string, string> _elsewhere = [];

    public UnmergeTests()
    {
        _game = new GameLayout(_root.Combine("Stellar Blade"));
        Directory.CreateDirectory(_game.Mods);
        _profiles = new ModProfiles(
            _game, new Installer(_game, FileHasher.Instance, _root.Combine("registros")), new ProfileStore(_root.Combine("perfis")),
            (_, _) => Task.FromResult<IReadOnlyList<ModPackage>>(DiskMods.Scan(_game)), findElsewhere: i => _elsewhere.GetValueOrDefault(i.Mod));
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose() => _root.Dispose();

    /// <summary>Os mods voltam para o lugar deles, o pacote fica desligado com o manifesto, e a mudança inteira se desfaz.</summary>
    [Fact]
    public async Task Os_mods_originais_voltam_e_o_pacote_fica_desligado()
    {
        DiskMods.Add(_game, "Cabelo/A_P", "a");
        DiskMods.Add(_game, "B_P", "b");
        DiskMods.Add(_game, "Outro_P", "o");
        var original = DiskMods.Snapshot(_game.Mods);
        foreach (var id in (string[])["Cabelo/A_P", "B_P"]) await ToggleAsync(id, isOn: false);
        DiskMods.AddMerge(_game, "Junto/00_Junto_P", "junto", [("Cabelo/A_P", "a", null), ("B_P", "b", null)]);
        var merged = DiskMods.Snapshot(_game.Paks);

        var preview = await _profiles.PlanUnmergeAsync(Find("00_Junto_P"), Cancellation);

        Assert.Equal(merged, DiskMods.Snapshot(_game.Paks));
        Assert.Equal(("Junto/00_Junto_P", 2, 1), (preview.Unmerged, preview.Plan.Count(SwitchChange.Enters), preview.Plan.Count(SwitchChange.Leaves)));
        Assert.Empty(preview.Notes);
        _profiles.Execute(preview, preview.Plan.Code);
        Assert.Equal(original, DiskMods.Snapshot(_game.Mods));
        Assert.Equal(["00_Junto_P.pak.disabled", "00_Junto_P.ucas.disabled", "00_Junto_P.utoc.disabled", "manifest.json.disabled"], Directory.GetFiles(Path.Combine(_game.DisabledMods, "Junto")).Select(Path.GetFileName).Order());

        // Desligado, ele continua dizendo de que foi feito, e não há mais o que desfazer.
        Assert.Empty((await _profiles.PlanUnmergeAsync(Find("00_Junto_P"), Cancellation)).Plan.Steps);
        var undo = _profiles.PlanUndo();
        _profiles.Execute(undo, undo.Plan.Code);
        Assert.Equal(merged, DiskMods.Snapshot(_game.Paks));
    }

    /// <summary>Com o pacote já desligado, falta só ligar os mods. Um que já está ligado fica como está.</summary>
    [Fact]
    public async Task Com_o_pacote_desligado_so_os_mods_que_faltam_sao_ligados()
    {
        DiskMods.AddMerge(_game, "00_Junto_P", "junto", [("A_P", "a", null), ("B_P", "b", null)], "~mods_disabled");
        DiskMods.Add(_game, "A_P", "a", "~mods_disabled");
        DiskMods.Add(_game, "B_P", "b");

        var preview = await _profiles.PlanUnmergeAsync(Find("00_Junto_P"), Cancellation);

        Assert.Equal([new SwitchedMod("A_P", SwitchChange.Enters)], preview.Plan.Mods);
    }

    /// <summary>Uma junção de junções volta um nível por vez: o que entra é o pacote que foi juntado.</summary>
    [Fact]
    public async Task Uma_juncao_dentro_de_outra_volta_inteira()
    {
        DiskMods.Add(_game, "A_P", "a", "~mods_disabled");
        DiskMods.Add(_game, "B_P", "b", "~mods_disabled");
        DiskMods.AddMerge(_game, "Dentro/Dentro_P", "dentro", [("A_P", "a", null)], "~mods_disabled");
        DiskMods.AddMerge(_game, "Fora/Fora_P", "fora", [("Dentro/Dentro_P", "dentro", null), ("B_P", "b", null)]);

        var preview = await _profiles.PlanUnmergeAsync(Find("Fora_P"), Cancellation);
        _profiles.Execute(preview, preview.Plan.Code);

        Assert.Equal(["B_P", "Dentro_P"], DiskMods.Scan(_game).Where(m => m.Enabled).Select(m => m.Name));
        Assert.True(File.Exists(Path.Combine(_game.Mods, "Dentro", BuildManifest.FileName)));
    }

    [Fact]
    public async Task Os_que_nao_voltam_sao_ditos_um_por_um_com_o_lugar_em_que_ha_uma_copia()
    {
        DiskMods.Add(_game, "A_P", "a", "~mods_disabled");
        DiskMods.Add(_game, "Traje/Novo_P", "novo", "~mods_disabled");
        File.WriteAllText(Path.Combine(_game.Mods, "Zipado_P.zip"), "zip");
        _elsewhere["Baixado_P"] = "Ele veio de X.zip.";
        DiskMods.AddMerge(_game, "00_Junto_P", "junto", [("A_P", "a", null), ("Traje/Novo_P", "antigo", null), ("Zipado_P", "z", null), ("Baixado_P", "x", "X.zip"), ("Sumiu_P", "s", null), ("Outra/Perdido_P", "p", null)]);

        var preview = await _profiles.PlanUnmergeAsync(Find("00_Junto_P"), Cancellation);

        Assert.Equal(
        [
            $"O Zipado_P não está em ~mods nem em ~mods_disabled e não volta agora: sem o pacote, as mudanças dele deixam de valer. Ele está compactado em {Path.Combine("~mods", "Zipado_P.zip")}: extraia-o antes. Se foi a instalação do pacote que o compactou, desfazer a instalação o traz de volta sozinho.",
            "O Baixado_P não está em ~mods nem em ~mods_disabled e não volta agora: sem o pacote, as mudanças dele deixam de valer. Ele veio de X.zip.",
            "2 mods não estão mais em ~mods nem em ~mods_disabled e não voltam: Sumiu_P e Perdido_P. Sem o pacote, as mudanças deles deixam de valer.",
            "O Novo_P foi atualizado ou trocado depois da junção. Vale o de agora.",
        ], preview.Notes);
        Assert.Equal(["A_P", "Traje/Novo_P"], preview.Plan.Mods.Where(m => m.Change == SwitchChange.Enters).Select(m => m.Mod));
    }

    [Fact]
    public async Task Sem_nenhum_original_ou_sem_ser_uma_juncao_e_recusado_com_o_motivo()
    {
        DiskMods.Add(_game, "Solto_P", "solto");
        DiskMods.AddMerge(_game, "Junto/00_Junto_P", "junto", [("A_P", "a", null), ("B_P", "b", null)]);
        var before = DiskMods.Snapshot(_game.Paks);

        Assert.Equal("O Solto_P não é resultado de uma junção feita pelo programa.", (await Assert.ThrowsAsync<InstallException>(() => _profiles.PlanUnmergeAsync(Find("Solto_P"), Cancellation))).Message);
        Assert.StartsWith("Nenhum dos mods de que o 00_Junto_P foi feito está em ~mods ou em ~mods_disabled, então não há o que restaurar.", (await Assert.ThrowsAsync<InstallException>(() => _profiles.PlanUnmergeAsync(Find("00_Junto_P"), Cancellation))).Message);
        Assert.Equal(before, DiskMods.Snapshot(_game.Paks));
    }

    /// <summary>Outra versão ligada ocupa o lugar de um dos mods: nada é feito pela metade.</summary>
    [Fact]
    public async Task Com_o_lugar_ocupado_nada_muda()
    {
        DiskMods.Add(_game, "A_P", "a", "~mods_disabled");
        DiskMods.Add(_game, "A_P", "outra versão");
        DiskMods.AddMerge(_game, "Junto/00_Junto_P", "junto", [("A_P", "a", null)]);
        var before = DiskMods.Snapshot(_game.Paks);

        Assert.StartsWith("Não dá para ligar o A_P: já existe outro arquivo em", (await Assert.ThrowsAsync<InstallException>(() => _profiles.PlanUnmergeAsync(Find("00_Junto_P"), Cancellation))).Message);
        Assert.Equal(before, DiskMods.Snapshot(_game.Paks));
    }

    private ModPackage Find(string name) => DiskMods.Scan(_game).Single(m => m.Name == name);

    private async Task ToggleAsync(string id, bool isOn)
    {
        var preview = await _profiles.PlanToggleAsync([new ModToggle(DiskMods.Scan(_game).Single(m => m.Id == id), isOn)], Cancellation);
        _profiles.Execute(preview, preview.Plan.Code);
    }
}

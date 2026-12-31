using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Tests.Interface;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;
using SbModKit.Workspace;

namespace SbModKit.Tests.Workspace;

/// <summary>Os avisos antes de ligar e desligar mods, com o plano do instalador de verdade numa instalação falsa.</summary>
public sealed class ToggleAdvisorTests : IDisposable
{
    private const string Skin = "/Game/Mods/Pele/Pele";
    private const string Dress = "/Game/Art/Traje";
    private const ulong SkinId = 10;
    private const ulong DressId = 20;
    private const ulong InGame = 99;

    private readonly TempDirectory _root = new(Path.GetTempPath(), "sbmodkit-avisos");
    private readonly GameLayout _game;
    private readonly Installer _installer;
    private readonly ToggleAdvisor _advisor;

    /// <summary>O que cada mod traz e usa, pelo conteúdo dele.</summary>
    private readonly Dictionary<string, ProvidedAsset[]> _brings = [];
    private readonly Dictionary<string, HashSet<ulong>> _uses = [];

    /// <summary>Os mods de que a lista de arquivos só aparece ao abrir.</summary>
    private readonly HashSet<string> _unread = [];
    private readonly HashSet<string> _broken = [];
    private readonly List<string> _importsRead = [];

    /// <summary>Os mods que a varredura não conseguiu ler.</summary>
    private readonly HashSet<string> _unreadable = [];

    public ToggleAdvisorTests()
    {
        _game = new GameLayout(_root.Combine("Stellar Blade"));
        Directory.CreateDirectory(_game.Mods);
        _installer = new Installer(_game, FileHasher.Instance, _root.Combine("registros"));
        var index = new PackageIndex([new ContainerChunk("jogo", "", ContainerChunk.ExportBundle, InGame, 1, null, "SB/Content/Art/Malha.uasset", [])]);
        _advisor = new ToggleAdvisor(
            _game,
            _ => Task.FromResult<IPackageIndex>(index),
            (mod, _) => _broken.Contains(mod.Name) ? throw new ToolchainException("o retoc não abriu") : Task.FromResult(mod with { Folder = "/cache", Assets = _brings[mod.Fingerprint] }),
            (mod, _) =>
            {
                lock (_importsRead) _importsRead.Add(mod.Name);
                return _broken.Contains(mod.Name) ? throw new ToolchainException("o retoc não abriu") : Task.FromResult<IReadOnlySet<ulong>>(_uses.GetValueOrDefault(mod.Fingerprint) ?? []);
            });
    }

    public void Dispose() => _root.Dispose();

    [Fact]
    public async Task Desligar_diz_que_mods_ligados_ficam_sem_um_arquivo_que_so_ele_tem()
    {
        Add("Pele/Base_P", [(Skin, SkinId)]);
        for (var i = 1; i <= 7; i++) Add($"Trajes/T{i}_P", [($"{Dress}{i}", DressId + (ulong)i)], uses: [SkinId, InGame]);
        Add("Trajes/Desligado_P", [(Dress, DressId)], uses: [SkinId], disabled: true);
        Add("Solto_P", [("/Game/X", 30)], uses: [InGame, 12345]);

        Assert.Equal(["7 mods que continuam ligados usam arquivos do Base_P que o jogo não tem: T1_P, T2_P, T3_P, T4_P, T5_P e mais 2. Sem eles, podem aparecer com defeito."], await NotesAsync(off: ["Base_P"]));
        // Quem sai junto não fica sem nada.
        Assert.Equal(["O T7_P, que continua ligado, usa arquivos do Base_P que o jogo não tem. Sem eles, pode aparecer com defeito."], await NotesAsync(off: ["Base_P", "T1_P", "T2_P", "T3_P", "T4_P", "T5_P", "T6_P"]));
        Assert.Empty(await NotesAsync(off: ["Base_P", "T1_P", "T2_P", "T3_P", "T4_P", "T5_P", "T6_P", "T7_P"]));
    }

    [Fact]
    public async Task Desligar_nao_avisa_se_o_jogo_ou_outro_mod_ligado_tem_o_arquivo()
    {
        Add("Malha_P", [("/Game/Art/Malha", InGame)]);
        Add("Pele/Base_P", [(Skin, SkinId)]);
        Add("Pele/Outra_P", [(Skin, SkinId)]);
        Add("Traje_P", [(Dress, DressId)], uses: [SkinId, InGame]);

        Assert.Empty(await NotesAsync(off: ["Malha_P"]));
        Assert.Empty(await NotesAsync(off: ["Outra_P"]));
        // Nada do que eles trazem faria falta: não é preciso ler o que os outros usam, o que leva segundos.
        Assert.Empty(_importsRead);
        // Trocar uma pela outra, na mesma mudança.
        Add("Pele/Nova_P", [(Skin, SkinId)], disabled: true);
        Assert.DoesNotContain(await NotesAsync(off: ["Base_P", "Outra_P"], on: ["Nova_P"]), n => n.Contains("defeito", StringComparison.Ordinal));
        Assert.Equal(2, (await NotesAsync(off: ["Base_P", "Outra_P"])).Count(n => n.StartsWith("O Traje_P, que continua ligado, usa arquivos", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Ligar_diz_de_que_mod_desligado_ele_precisa()
    {
        Add("Pele/Base_P", [(Skin, SkinId)], disabled: true);
        Add("Traje_P", [(Dress, DressId)], uses: [SkinId, InGame, 777], disabled: true);
        Add("Solto_P", [("/Game/X", 30)], uses: [777], disabled: true);

        Assert.Equal(["O Traje_P usa arquivos do Base_P, que está desligado. Ligue também o Base_P, ou o Traje_P pode aparecer com defeito."], await NotesAsync(on: ["Traje_P"]));
        Assert.Empty(await NotesAsync(on: ["Traje_P", "Base_P"]));
        // Ninguém tem o 777: é assim que o autor o fez, e não há o que ligar.
        Assert.Empty(await NotesAsync(on: ["Solto_P"]));

        Add("Pele/Outra_P", [(Skin, SkinId)], disabled: true);
        Assert.Equal(["O Traje_P usa arquivos de um destes mods, que estão desligados: Base_P ou Outra_P. Sem um deles, pode aparecer com defeito."], await NotesAsync(on: ["Traje_P"]));
        Add("Dois_P", [("/Game/Y", 40)], uses: [SkinId, 50], disabled: true);
        Add("Metade_P", [("/Game/Z", 50)], disabled: true);
        Assert.Equal(["O Dois_P usa arquivos de outros mods, que estão desligados: Base_P, Metade_P e Outra_P. Sem eles, pode aparecer com defeito."], await NotesAsync(on: ["Dois_P"]));
    }

    [Fact]
    public async Task Ligar_diz_quem_vai_valer_nos_arquivos_em_comum()
    {
        Add("B/Ligado_P", [("/Game/1", 1), ("/Game/2", 2), ("/Game/3", 3)]);
        Add("C/Perde_P", [("/Game/1", 1), ("/Game/9", 9)], disabled: true);
        Add("C/Some_P", [("/Game/2", 2)], disabled: true);
        Add("A/Vence_P", [("/Game/2", 2), ("/Game/3", 3), ("/Game/8", 8)], disabled: true);
        Add("C/SemContainer_P", [("/Game/1", null)], disabled: true);

        Assert.Equal(["Em 1 dos 2 arquivos do Perde_P, continua valendo o Ligado_P."], await NotesAsync(on: ["Perde_P"]));
        Assert.Equal(["O Some_P não vai ter efeito: no único arquivo dele, vale o Ligado_P."], await NotesAsync(on: ["Some_P"]));
        Assert.Equal(["Em 2 arquivos, o Vence_P passa a valer no lugar de outro mod: Ligado_P."], await NotesAsync(on: ["Vence_P"]));
        // Sai um e entra o outro: não há disputa.
        Assert.Empty(await NotesAsync(off: ["Ligado_P"], on: ["Perde_P"]));
    }

    [Fact]
    public async Task Ligar_usa_o_lugar_em_que_o_mod_vai_ficar_e_ignora_o_que_e_igual()
    {
        Add("M/Ligado_P", [("/Game/1", 1)]);
        // A pasta que separa as cópias começa por "o", mas o mod volta para "a", que vem antes do outro.
        Add("outra cópia 2/a/Vence_P", [("/Game/1", 1)], disabled: true);
        Assert.Equal(["Em 1 arquivo, o Vence_P passa a valer no lugar de outro mod: Ligado_P."], await NotesAsync(on: ["Vence_P"]));

        Add("A/Igual_P", [("/Game/1", 1), ("/Game/5", 5)], disabled: true);
        _brings["A/Igual_P"][0] = _brings["A/Igual_P"][0] with { ContentHash = _brings["M/Ligado_P"][0].ContentHash };
        Assert.Empty(await NotesAsync(on: ["Igual_P"]));
    }

    [Fact]
    public async Task Pacote_e_os_mods_de_que_ele_foi_feito()
    {
        Add("Dano_P", [("/Game/T", 1)]);
        Add("Aparo_P", [("/Game/T", 1)], disabled: true);
        Add("ZZ_Merged_P/ZZ_Merged_P", [("/Game/T", 1)], disabled: true);
        Package("ZZ_Merged_P", "Dano_P", "Aparo_P");

        Assert.Equal(
            [
                "O ZZ_Merged_P já traz as mudanças de Dano_P. Com os dois ligados, elas não se somam: desligue o mod separado.",
                "O ZZ_Merged_P não vai ter efeito: no único arquivo dele, vale o Dano_P.",
            ],
            await NotesAsync(on: ["ZZ_Merged_P"]));
        Assert.Empty(await NotesAsync(on: ["ZZ_Merged_P"], off: ["Dano_P"]));

        Switch(on: ["ZZ_Merged_P"], off: ["Dano_P"]);
        Assert.Equal(["O ZZ_Merged_P traz as mudanças de Aparo_P e Dano_P, e sem ele elas também deixam de valer. Para usar esses mods separados, ligue-os."], await NotesAsync(off: ["ZZ_Merged_P"]));
        Assert.Empty(await NotesAsync(off: ["ZZ_Merged_P"], on: ["Dano_P"]));
        Assert.Equal("O Dano_P já faz parte do ZZ_Merged_P, que está ligado. Com os dois ligados, as mudanças não se somam.", (await NotesAsync(on: ["Dano_P"]))[0]);
    }

    [Fact]
    public async Task Mod_desligado_que_nunca_foi_lido_e_aberto_e_o_que_nao_abre_vira_aviso()
    {
        Add("B/Ligado_P", [("/Game/1", 1)]);
        Add("C/Novo_P", [("/Game/1", 1)], disabled: true);
        _unread.Add("C/Novo_P");
        Assert.Equal(["O Novo_P não vai ter efeito: no único arquivo dele, vale o Ligado_P."], await NotesAsync(on: ["Novo_P"]));

        _broken.Add("Novo_P");
        Assert.Equal(["Não consegui ver o que há no Novo_P, e não sei dizer que outros mods mudam com ele: o retoc não abriu"], await NotesAsync(on: ["Novo_P"]));

        // Um mod ligado que o retoc não lê não esconde o aviso sobre os outros.
        Add("Pele/Base_P", [(Skin, SkinId)]);
        Add("Traje_P", [(Dress, DressId)], uses: [SkinId]);
        Add("Estragado_P", [], uses: [SkinId]);
        _broken.Add("Estragado_P");
        Assert.StartsWith("O Traje_P, que continua ligado,", Assert.Single(await NotesAsync(off: ["Base_P"])));
    }

    [Fact]
    public void Mudar_as_pastas_diz_so_onde_deixa_de_valer_o_mesmo_mod()
    {
        Add("A/Azul_P", [("/Game/1", 1), ("/Game/2", 2)]);
        Add("B/Rosa_P", [("/Game/1", 1), ("/Game/2", 2), ("/Game/3", 3), ("/Game/5", 5)]);
        Add("C/Verde_P", [("/Game/3", 3), ("/Game/4", 4)]);
        // O número no nome do arquivo conta antes da pasta.
        Add("D/Forte_9_P", [("/Game/4", 4)]);
        Add("Desligado_P", [("/Game/1", 1)], disabled: true);

        Assert.Equal(["Em 2 arquivos, passa a valer o Hair no lugar do Zebra, por causa da ordem das pastas. O Zebra deixa de ter efeito no jogo."], FolderNotes(("Azul_P", "Zebra"), ("Rosa_P", "Hair")));
        // O Rosa_P ainda vale no arquivo que só ele traz.
        Assert.Equal(["Em 1 arquivo, passa a valer o Alface no lugar do Rosa_P, por causa da ordem das pastas."], FolderNotes(("Azul_P", "Aa"), ("Rosa_P", "Rosa_P"), ("Verde_P", "Alface")).Where(n => n.Contains("Alface")));
        // Nomes novos na mesma ordem, e um mod de número maior no fim da lista: vale quem já valia.
        Assert.Empty(FolderNotes(("Azul_P", "F1"), ("Rosa_P", "F2"), ("Verde_P", "F3"), ("Forte_9_P", "Z"), ("Desligado_P", "0")));

        // Dois com o mesmo conteúdo: tanto faz qual vale.
        _brings["B/Rosa_P"] = [.. _brings["B/Rosa_P"].Zip((string[])["a", "b", "c", "d"], (a, h) => a with { ContentHash = h })];
        _brings["A/Azul_P"] = [.. _brings["A/Azul_P"].Zip((string[])["a", "b"], (a, h) => a with { ContentHash = h })];
        Assert.Empty(FolderNotes(("Azul_P", "Zebra"), ("Rosa_P", "Hair"), ("Verde_P", "Ilha")));
    }

    /// <summary>Ao desligar, nenhum aviso diz que outro mod passa a valer: quem conta isso à janela é o conflito.</summary>
    [Fact]
    public async Task Desligar_tem_conflito_so_com_outro_carregado_de_conteudo_diferente()
    {
        Add("A/Vale_P", [("/Game/X", 30), ("/Game/Y", 31)]);
        Add("B/Perde_P", [("/Game/X", 30)]);
        Add("C/Sozinho_P", [("/Game/Z", 32)]);
        Add("D/Desligado_P", [("/Game/Z", 32)], disabled: true);

        Assert.True(await HasConflictAsync(off: ["Vale_P"]));
        Assert.True(await HasConflictAsync(off: ["Perde_P"]));
        // O outro que tem o arquivo está desligado.
        Assert.False(await HasConflictAsync(off: ["Sozinho_P"]));

        // Sem .disabled no nome, o jogo ainda o carrega.
        foreach (var file in Directory.GetFiles(Path.Combine(_game.DisabledMods, "D"))) File.Move(file, GameLayout.ActiveName(file));
        Assert.True(await HasConflictAsync(off: ["Sozinho_P"]));
        Assert.True(await HasConflictAsync(off: ["Desligado_P"]));

        // Com o mesmo conteúdo nos dois, tanto faz qual deles vale.
        _brings["A/Vale_P"] = [.. _brings["A/Vale_P"].Select(a => a with { ContentHash = "igual" })];
        _brings["B/Perde_P"] = [.. _brings["B/Perde_P"].Select(a => a with { ContentHash = "igual" })];
        Assert.False(await HasConflictAsync(off: ["Vale_P"]));
    }

    /// <summary>Um mod arrastado para <c>~mods_disabled</c> sem <c>.disabled</c> no nome: os avisos o contam como desligado, e o jogo o carrega.</summary>
    [Fact]
    public async Task Ligar_tem_conflito_com_um_desligado_que_o_jogo_ainda_carrega()
    {
        Add("A/Entra_P", [("/Game/X", 30)], disabled: true);
        Add("B/Outro_P", [("/Game/X", 30)], disabled: true);
        // A lista dele só aparece ao abrir.
        _unread.Add("A/Entra_P");
        Assert.False(await HasConflictAsync(on: ["Entra_P"]));

        foreach (var file in Directory.GetFiles(Path.Combine(_game.DisabledMods, "B"))) File.Move(file, GameLayout.ActiveName(file));
        Assert.Empty(await NotesAsync(on: ["Entra_P"]));
        Assert.True(await HasConflictAsync(on: ["Entra_P"]));

        // O Entra_P continua desligado de verdade, e não disputa nada.
        Assert.False(await HasConflictAsync(off: ["Outro_P"]));
    }

    /// <summary>A versão antiga, arrastada para <c>~mods_disabled</c> sem mudar o nome, tem o mesmo ID da nova, e o jogo carrega as duas.</summary>
    [Fact]
    public async Task Duas_versoes_no_mesmo_lugar_das_duas_pastas_tem_conflito()
    {
        Add("X/Versao_P", [("/Game/X", 30)]);
        DiskMods.Add(_game, "X/Versao_P", "antiga", "~mods_disabled");
        foreach (var file in Directory.GetFiles(Path.Combine(_game.DisabledMods, "X"), "*" + GameLayout.DisabledSuffix)) File.Move(file, GameLayout.ActiveName(file));
        _brings["antiga"] = [.. _brings["X/Versao_P"].Select(a => a with { ContentHash = "antiga" })];
        _uses["antiga"] = [];
        Assert.Single(Scan().Select(m => m.Id).Distinct());

        Assert.True(await HasConflictAsync(isOn: false));
        // Desligada ali mesmo, só com o final no nome.
        foreach (var file in Directory.GetFiles(Path.Combine(_game.Mods, "X"))) File.Move(file, file + GameLayout.DisabledSuffix);
        Assert.True(await HasConflictAsync(isOn: true));

        // Com o mesmo conteúdo, tanto faz.
        _brings["antiga"] = _brings["X/Versao_P"];
        Assert.False(await HasConflictAsync(isOn: true));

        async Task<bool> HasConflictAsync(bool isOn)
        {
            var mods = Scan();
            var plan = _installer.PlanToggle([new ModToggle(mods.Single(m => m.Fingerprint == "X/Versao_P"), isOn)]);
            return (await _advisor.AdviseAsync(plan, mods, TestContext.Current.CancellationToken)).HasConflict;
        }
    }

    /// <summary>Sem a lista de arquivos, não dá para saber de quem os outros dependem nem com quem ele disputa.</summary>
    [Fact]
    public async Task Desligar_um_mod_que_nao_pode_ser_lido_avisa()
    {
        Add("Estragado_P", []);
        Add("Vazio_P", []);
        _unreadable.Add("Estragado_P");

        Assert.Equal(["Não consegui ver o que há no Estragado_P, e não sei dizer que outros mods mudam com ele: o retoc não abriu"], await NotesAsync(off: ["Estragado_P"]));
        Assert.Empty(await NotesAsync(off: ["Vazio_P"]));
    }

    /// <summary>O que o kit e a linha de comando dizem, com um mod e com vários.</summary>
    [Fact]
    public void As_frases_do_que_muda()
    {
        SwitchedMod on = new("Cabelo/Azul_P", SwitchChange.Enters), off = new("Dano_P", SwitchChange.Leaves);
        Assert.Equal("Desligar o Dano_P", ToggleText.ToDo([off]));
        Assert.Equal("Ligar 2 mods e desligar o Dano_P", ToggleText.ToDo([off, on, on]));
        Assert.Equal("O Azul_P foi ligado", ToggleText.Done([on]));
        Assert.Equal("O Azul_P foi ligado e 2 mods foram desligados", ToggleText.Done([on, off, off]));
    }

    private void Add(string id, (string GamePath, ulong? Id)[] assets, ulong[]? uses = null, bool disabled = false)
    {
        DiskMods.Add(_game, id, id, disabled ? "~mods_disabled" : "~mods");
        _brings[id] = [.. assets.Select(a => new ProvidedAsset(a.GamePath, a.Id is null ? a.GamePath : a.GamePath + ".uasset", a.Id, "SkeletalMesh", false, 1, false, $"{id}-{a.Id}"))];
        _uses[id] = [.. uses ?? []];
    }

    private void Package(string name, params string[] inputs) =>
        (Samples.Manifest(name, PackageKind.Merge, Samples.Build) with { Inputs = [.. inputs.Select(i => new ManifestInput(i, i, null, []))] })
            .Save(Path.Combine(_game.DisabledMods, name, BuildManifest.FileName + GameLayout.DisabledSuffix));

    private List<ModPackage> Scan() => [.. DiskMods.Scan(_game).Select(m => m with { Assets = _unread.Contains(m.Fingerprint) ? [] : _brings[m.Fingerprint], Detail = _unreadable.Contains(m.Name) ? Message.Raw("o retoc não abriu") : null })];

    private SwitchPlan Plan(List<ModPackage> mods, string[]? off, string[]? on) =>
        _installer.PlanToggle([.. (off ?? []).Select(n => new ModToggle(mods.Single(m => m.Name == n), false)), .. (on ?? []).Select(n => new ModToggle(mods.Single(m => m.Name == n), true))]);

    private Task<IReadOnlyList<string>> NotesAsync(string[]? off = null, string[]? on = null)
    {
        var mods = Scan();
        return _advisor.FindNotesAsync(Plan(mods, off, on), mods, TestContext.Current.CancellationToken);
    }

    private async Task<bool> HasConflictAsync(string[]? off = null, string[]? on = null)
    {
        var mods = Scan();
        return (await _advisor.AdviseAsync(Plan(mods, off, on), mods, TestContext.Current.CancellationToken)).HasConflict;
    }

    /// <summary>Os avisos de dar às pastas estes nomes.</summary>
    private IReadOnlyList<string> FolderNotes(params (string File, string Name)[] names)
    {
        var mods = new GivenNames(names.ToDictionary(n => n.File, n => n.Name)).ApplyTo(Scan());
        return ToggleAdvisor.FindFolderNotes(_game, _installer.PlanFolders(mods), mods);
    }

    private void Switch(string[]? off = null, string[]? on = null)
    {
        var plan = Plan(Scan(), off, on);
        _installer.Switch(plan, plan.Code);
    }
}

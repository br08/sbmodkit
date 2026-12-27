using System.Collections.Concurrent;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Tests.Interface;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;

namespace SbModKit.Tests.Install;

/// <summary>Dar à pasta de cada mod o nome dele, sempre numa instalação falsa, em pasta temporária.</summary>
public sealed class FoldersTests : IDisposable
{
    private const string Package = "00_Merged_P";

    private readonly TempDirectory _root = new(Path.GetTempPath(), "sbmodkit-pastas");
    private readonly GameLayout _game;
    private readonly Installer _installer;

    /// <summary>O nome de cada mod, pelo do arquivo.</summary>
    private readonly Dictionary<string, string> _names = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>O nome da página de cada mod, pelo conteúdo: dois com o mesmo nome de arquivo podem ser de páginas diferentes.</summary>
    private readonly Dictionary<string, string> _pages = [];

    public FoldersTests()
    {
        _game = new GameLayout(_root.Combine("Stellar Blade"));
        Directory.CreateDirectory(_game.Mods);
        _installer = new Installer(_game, FileHasher.Instance, _root.Combine("registros"));
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose() => _root.Dispose();

    [Fact]
    public void A_pasta_de_cada_mod_ganha_o_nome_dele_e_desfazer_devolve_tudo()
    {
        Add("9_Trajes/Vermelho/Traje_P", "traje");
        Add("9_Trajes/Luva_P", "luva");
        Add("Cabelo/Azul_P", "azul");
        Add("Solto_P", "solto");
        Add("Certo/Certo_P", "certo");
        Add("9_Trajes/Antigo_P", "antigo", "~mods_disabled");
        Add("outra cópia 2/Cabelo/Azul_P", "azul velho", "~mods_disabled");
        Write("~mods/9_Trajes/Leia-me.txt", "do autor");
        Write("~mods/9_Trajes/Vermelho/foto.png", "foto");
        (_names["Traje_P"], _names["Luva_P"], _names["Antigo_P"]) = ("Trajes: da Eve", "Trajes: da Eve", "Trajes: da Eve");
        (_names["Azul_P"], _names["Certo_P"]) = ("Cabelo Azul", "Certo");
        var before = Snapshot();

        var plan = _installer.PlanFolders(Scan());

        Assert.Equal(before, Snapshot());
        Assert.True(plan is { IsFolders: true, IsToggle: false, Rename: null });
        Assert.All(plan.Mods, m => Assert.Equal(SwitchChange.Moves, m.Change));
        var record = _installer.Switch(plan, plan.Code);
        Assert.Equal(
            [
                "~mods/Cabelo Azul/Azul_P.pak", "~mods/Certo/Certo_P.pak", "~mods/Solto_P/Solto_P.pak", "~mods/Trajes_ da Eve/Leia-me.txt", "~mods/Trajes_ da Eve/Luva_P.pak",
                "~mods/Trajes_ da Eve/Vermelho/Traje_P.pak", "~mods/Trajes_ da Eve/Vermelho/foto.png", "~mods_disabled/Trajes_ da Eve/Antigo_P.pak.disabled",
                "~mods_disabled/outra cópia 2/Cabelo Azul/Azul_P.pak.disabled",
            ],
            Files());
        // As pastas que esvaziaram saem.
        Assert.Equal(["Cabelo Azul", "Certo", "Solto_P", "Trajes_ da Eve"], Directory.GetDirectories(_game.Mods).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.DoesNotContain(Scan(), Installer.IsInOtherFolder);
        Assert.Empty(_installer.PlanFolders(Scan()).Steps);

        Assert.True(_installer.LastSwitch()!.Value.Record.IsFolders);
        _installer.SwitchBack(record, _installer.PlanSwitchBack(record).Code);
        Assert.Equal(before, Snapshot());
    }

    /// <summary>
    /// Centenas de instalações sorteadas, com mods que têm o nome da pasta de outro, cópias e textos soltos. Em cada uma: ir e
    /// voltar, falhar num passo qualquer e parar num passo qualquer.
    /// </summary>
    [Fact]
    public void Em_qualquer_instalacao_as_pastas_ficam_com_o_nome_e_a_volta_a_falha_e_a_interrupcao_deixam_tudo_como_era()
    {
        var found = new ConcurrentBag<(bool Waited, bool Numbered)>();
        // Várias ao mesmo tempo, cada uma na sua pasta: no Windows, uma depois da outra levaria minutos.
        Parallel.For(0, 400, () => new FoldersTests(), (seed, _, install) =>
        {
            if (install.GoAndComeBack(seed) is { } cases) found.Add(cases);
            return install;
        }, install => install.Dispose());
        // O sorteio só vale se passou pelos casos difíceis.
        var (moved, waited, numbered) = (found.Count, found.Count(f => f.Waited), found.Count(f => f.Numbered));
        Assert.True(moved > 300 && waited > 20 && numbered > 20, $"{moved} com mudança, {waited} em que um arquivo espera o lugar de outro e {numbered} com pasta numerada.");
    }

    /// <summary>Uma instalação sorteada.</summary>
    /// <returns>Se um arquivo esperou o lugar de outro e se uma pasta ganhou número; nulo se não havia o que mudar.</returns>
    private (bool Waited, bool Numbered)? GoAndComeBack(int seed)
    {
        var random = new Random(seed);
        foreach (var folder in (string[])[_game.Paks, _root.Combine("registros")]) if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        Populate(random);
        var before = Snapshot();
        var mods = Scan();
        var plan = _installer.PlanFolders(mods);
        AssertSame(seed, before);
        Assert.Equal(mods.Count(Installer.IsInOtherFolder), plan.Mods.Count);
        if (plan.Steps.Count == 0) return null;

        // Falha: alguém põe um arquivo no lugar depois do plano.
        var blocked = plan.Moves.Select(m => m.Target).Where(t => !File.Exists(t)).Order(StringComparer.Ordinal).ToList() is { Count: > 0 } free ? free[random.Next(free.Count)] : null;
        if (blocked is not null)
        {
            var made = Parents(blocked).Where(d => !Directory.Exists(d)).ToList();
            Directory.CreateDirectory(Path.GetDirectoryName(blocked)!);
            File.WriteAllText(blocked, "outro");
            var withOther = Snapshot();
            Assert.StartsWith("A mudança do nome das pastas falhou e foi desfeita", Assert.Throws<InstallException>(() => { _installer.Switch(plan, plan.Code); }).Message);
            AssertSame(seed, withOther);
            File.Delete(blocked);
            foreach (var folder in made) Directory.Delete(folder);
        }

        // Para no meio, e desfazer retoma.
        var stopped = _root.Combine("registros", "parou" + SwitchRecord.FileSuffix);
        new SwitchRecord { Profile = "", IsFolders = true, StartedAt = DateTimeOffset.Now, Steps = plan.Steps, Mods = plan.Mods, CreatedFolders = [.. plan.Steps.SelectMany(s => Parents(s.Target)).Distinct().Where(d => !Directory.Exists(d))] }.Save(stopped);
        foreach (var step in plan.Steps.Take(random.Next(1, plan.Steps.Count)))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(step.Target)!);
            File.Move(step.Source, step.Target);
        }
        Assert.StartsWith("A mudança do nome das pastas, de ", Assert.Throws<InstallException>(() => _installer.PlanFolders([])).Message);
        _installer.SwitchBack(stopped, _installer.PlanSwitchBack(stopped).Code);
        AssertSame(seed, before);

        var record = _installer.Switch(plan, plan.Code);
        var (after, renamed) = (Snapshot(), Scan());
        Assert.True(!renamed.Any(Installer.IsInOtherFolder), $"Semente {seed}.");
        Assert.Empty(_installer.PlanFolders(renamed).Steps);
        // Nenhum arquivo some, muda de conteúdo ou muda de nome.
        Assert.Equal(ContentsOf(before), ContentsOf(after));
        Assert.DoesNotContain(after.Keys, f => f.EndsWith(Installer.TempSuffix, StringComparison.Ordinal));
        _installer.SwitchBack(record, _installer.PlanSwitchBack(record).Code);
        AssertSame(seed, before);
        return (plan.Steps.Any(s => s.Target.EndsWith(Installer.TempSuffix, StringComparison.Ordinal)), renamed.Any(m => m.Folder.EndsWith(" (2)", StringComparison.Ordinal)));
    }

    [Fact]
    public void Os_outros_arquivos_da_pasta_so_vao_junto_se_todos_os_mods_dela_vao_para_o_mesmo_lugar()
    {
        Add("Junto/A_P", "a");
        Add("Junto/B_P", "b");
        Add("Dividida/C_P", "c");
        Add("Dividida/Sub/D_P", "d");
        Add("Outra/E_P", "e");
        foreach (var file in (string[])["Junto/leia.txt", "Junto/fotos/1.png", "Dividida/leia.txt", "Dividida/Sub/leia.txt", "Outra/leia.txt", "Sem mods/leia.txt", "solto.txt"]) Write("~mods/" + file, file);
        (_names["A_P"], _names["B_P"], _names["C_P"], _names["D_P"], _names["E_P"]) = ("Nome", "Nome", "Três", "Quatro", "Nome");

        var plan = _installer.PlanFolders(Scan());
        _installer.Switch(plan, plan.Code);

        // O segundo leia.txt fica onde estava: o lugar dele já tem outro, e nenhum arquivo muda de nome.
        Assert.Equal(
            ["Dividida/leia.txt", "Nome/fotos/1.png", "Nome/leia.txt", "Outra/leia.txt", "Quatro/Sub/leia.txt", "Sem mods/leia.txt", "solto.txt"],
            Files().Where(f => f.StartsWith("~mods/", StringComparison.Ordinal) && !f.EndsWith(".pak", StringComparison.Ordinal)).Select(f => f["~mods/".Length..]));
        Assert.Equal("Junto/leia.txt", File.ReadAllText(Path.Combine(_game.Mods, "Nome", "leia.txt")));
    }

    [Fact]
    public void Mudar_o_nome_de_um_mod_so_move_a_pasta_dele_e_o_registro_guarda_o_nome_de_antes()
    {
        Add("Pasta/A_P", "a");
        Add("Pasta/B_P", "b");
        Add("Pasta/A_P", "a velho", "~mods_disabled");
        _names["A_P"] = "Meu nome";
        var before = Snapshot();

        var plan = _installer.PlanFolders(Scan(), new NameChange("a_p", "Antes", "Meu nome"));
        var other = _installer.PlanFolders(Scan(), new NameChange("A_P", "Antes", "Meu nome?"));

        // O nome faz parte do que é confirmado.
        Assert.NotEqual(plan.Code, other.Code);
        var record = _installer.Switch(plan, plan.Code);
        Assert.Equal(["~mods/Meu nome/A_P.pak", "~mods/Pasta/B_P.pak", "~mods_disabled/Meu nome/A_P.pak.disabled"], Files());
        var undo = _installer.PlanSwitchBack(record);
        Assert.Equal(new NameChange("a_p", "Meu nome", "Antes"), undo.Rename);
        _installer.SwitchBack(record, undo.Code);
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void Um_perfil_guardado_antes_continua_sendo_o_de_agora_e_leva_os_mods_para_as_pastas_novas()
    {
        Add("Velha/Sub/A_P", "a");
        Add("B/B_P", "b");
        var (all, one) = (_installer.Capture("Tudo", Scan()), _installer.Capture("Só o B", Scan()) with { Mods = [new ProfileMod("B/B_P", "b", [.. DiskMods.Extensions.Select(e => "B/B_P" + e)])] });
        (_names["A_P"], _names["B_P"]) = ("Nome novo", "Outro nome");
        var plan = _installer.PlanFolders(Scan());
        _installer.Switch(plan, plan.Code);
        var after = Snapshot();

        Assert.True(_installer.PlanSwitch(all, Scan()).IsCurrent);
        var leave = _installer.PlanSwitch(one, Scan());
        Assert.Equal([("Nome novo/Sub/A_P", SwitchChange.Leaves)], leave.Mods.Select(m => (m.Mod, m.Change)));
        _installer.Switch(leave, leave.Code);
        var back = _installer.PlanSwitch(all, Scan());
        Assert.Equal([SwitchChange.Enters], back.Mods.Select(m => m.Change));
        _installer.Switch(back, back.Code);

        Assert.Equal(after, Snapshot());
        // Um mod que o usuário deixou numa pasta com outro nome volta para onde o perfil diz, como sempre.
        _names["B_P"] = "Ainda outro";
        Assert.Equal(["B/B_P"], _installer.PlanSwitch(all, Scan()).Moves.Where(m => m.Source.EndsWith(".pak", StringComparison.Ordinal)).Select(m => Path.ChangeExtension(Path.GetRelativePath(_game.Mods, m.Target), null).Replace('\\', '/')));
    }

    /// <summary>Um pacote que junta dois mods: instalar, mudar as pastas, reinstalar outra versão e desfazer tudo.</summary>
    [Fact]
    public async Task Depois_de_a_pasta_mudar_um_pacote_e_reinstalado_nela_e_as_instalacoes_continuam_podendo_ser_desfeitas()
    {
        Add("Fonte/A_P", "a");
        Add("Fica/B_P", "b");
        await InstallAsync("um", Scan().Single(m => m.Name == "A_P"));
        var first = _installer.Records()[0].Path;
        (_names[Package], _names["A_P"]) = ("Tudo junto", "Nome do A");
        var folders = _installer.PlanFolders(Scan().Where(m => m.Name != "B_P").ToList());
        _installer.Switch(folders, folders.Code);
        Assert.Equal(["~mods/Fica/B_P.pak", $"~mods/Tudo junto/{Package}.pak", "~mods/Tudo junto/manifest.json", "~mods_disabled/Nome do A/A_P.pak.disabled"], Files());
        var installed = Snapshot();

        await InstallAsync("dois", name: "Tudo junto", backup: _root.Combine("cópias"));
        Assert.Equal($"dois.utoc", File.ReadAllText(Path.Combine(_game.Mods, "Tudo junto", Package + ".utoc")));
        Assert.Equal(["Fica", "Tudo junto"], Directory.GetDirectories(_game.Mods).Select(Path.GetFileName).Order());
        Rollback(_installer.Records()[0].Path);
        AssertContents(installed);

        Rollback(first);
        // O A voltou ligado, na pasta que já tem o nome dele, e não sobrou nenhuma vazia.
        Assert.Equal(["~mods/Fica/B_P.pak", "~mods/Nome do A/A_P.pak"], Files());
        Assert.Equal(["Fica", "Nome do A"], Directory.GetDirectories(_game.Mods).Select(Path.GetFileName).Order());
        Assert.False(Directory.Exists(_game.DisabledMods));
    }

    [Fact]
    public async Task Um_pacote_com_nome_dado_entra_numa_pasta_com_ele_e_dois_com_o_mesmo_nome_nao_se_misturam()
    {
        await InstallAsync("um", name: "Tudo: junto");
        Assert.Equal([$"~mods/Tudo_ junto/{Package}.pak", "~mods/Tudo_ junto/manifest.json"], Files());
        await InstallAsync("outro", name: "Tudo: junto", package: "Outro_P");
        Assert.Equal([$"~mods/Tudo_ junto (2)/Outro_P.pak", "~mods/Tudo_ junto (2)/manifest.json", $"~mods/Tudo_ junto/{Package}.pak", "~mods/Tudo_ junto/manifest.json"], Files());
        // Um pacote com o nome da pasta de outro não toma o manifesto dele.
        await InstallAsync("terceiro", name: null, package: "Tudo_ junto");
        Assert.Equal("um.utoc", File.ReadAllText(Path.Combine(_game.Mods, "Tudo_ junto", Package + ".utoc")));
        Assert.Equal(Package, BuildManifest.Load(Path.Combine(_game.Mods, "Tudo_ junto", BuildManifest.FileName)).Package);
        Assert.True(File.Exists(Path.Combine(_game.Mods, "Tudo_ junto (3)", "Tudo_ junto.pak")));
        foreach (var record in _installer.Records()) Rollback(record.Path);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_game.Mods));
    }

    [Fact]
    public async Task Os_mods_de_um_download_que_foram_para_pastas_diferentes_saem_ao_desfazer()
    {
        var mods = new List<ExtractedMod>();
        foreach (var name in (string[])["A_P", "B_P", "C_P"])
        {
            var files = DiskMods.Extensions.Select(e => new ExtractedFile(_root.Combine("cache", name + e), name + e)).ToList();
            Directory.CreateDirectory(_root.Combine("cache"));
            foreach (var file in files) File.WriteAllText(file.Source, name + Path.GetExtension(file.Path));
            mods.Add(new ExtractedMod(name, name, ModKind.Zen, files) { Title = name == "C_P" ? "Meu C" : "Página" });
        }
        var archive = _root.Combine("baixado.zip");
        File.WriteAllText(archive, "zip");
        var before = Snapshot();
        var plan = await _installer.PlanDownloadAsync(new ExtractedDownload(archive, await FileHasher.Instance.Sha256Async(archive, Cancellation), "baixado", mods), [], cancellation: Cancellation);
        var record = _installer.Execute(plan, plan.Code);
        Assert.Equal(["~mods/Meu C/C_P.pak", "~mods/Página/A_P.pak", "~mods/Página/B_P.pak"], Files());

        // Os dois trocam de pasta entre si, e um deles muda de novo: o caminho de cada um é seguido passo a passo.
        (_names["A_P"], _names["B_P"], _names["C_P"]) = ("Meu C", "Só o B", "Página");
        var folders = _installer.PlanFolders(Scan());
        _installer.Switch(folders, folders.Code);
        _names["B_P"] = "Só o B, outra vez";
        folders = _installer.PlanFolders(Scan());
        _installer.Switch(folders, folders.Code);
        Assert.Equal(["~mods/Meu C/A_P.pak", "~mods/Página/C_P.pak", "~mods/Só o B, outra vez/B_P.pak"], Files());

        Rollback(record);
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void Um_trio_incompleto_e_um_mod_de_outra_pasta_ficam_onde_estao()
    {
        Add("Pasta/A_P", "a");
        File.Delete(Path.Combine(_game.Mods, "Pasta", "A_P.ucas"));
        _names["A_P"] = "Nome";
        ModPackage[] mods = [.. Scan(), Samples.Mod("LogicMods/Luz/Luz") with { Kind = ModKind.LogicMod, CustomName = "Outro" }];

        Assert.DoesNotContain(mods, Installer.IsInOtherFolder);
        var plan = _installer.PlanFolders(mods);
        Assert.Empty(plan.Steps);
        Assert.Equal("Não há nada a mover: a pasta de cada mod já tem o nome dele.", Assert.Throws<InstallException>(() => _installer.Switch(plan, plan.Code)).Message);
    }

    private void Rollback(string record) => _installer.Rollback(record, _installer.PlanRollback(record).Code);

    private async Task InstallAsync(string content, ModPackage? disable = null, string? name = null, string? backup = null, string package = Package)
    {
        var directory = Directory.CreateDirectory(_root.Combine("saida " + content, package)).FullName;
        var outputs = new List<FileRecord>();
        foreach (var extension in DiskMods.Extensions)
        {
            var file = Path.Combine(directory, package + extension);
            File.WriteAllText(file, extension == ".pak" ? "igual em todos" : content + extension);
            outputs.Add(new FileRecord(Path.GetFileName(file), new FileInfo(file).Length, await FileHasher.Instance.Sha256Async(file, Cancellation)));
        }
        var manifest = Samples.Manifest(package, PackageKind.Merge, Samples.Build) with { Outputs = outputs };
        manifest.Save(Path.Combine(directory, BuildManifest.FileName));
        var plan = await _installer.PlanAsync(directory, manifest, disable is null ? [] : [disable], backupFolder: backup, cancellation: Cancellation, name: name);
        Assert.StartsWith(ModFolder.NameFor(name ?? package), plan.Folder);
        _installer.Execute(plan, plan.Code);
    }

    private void Populate(Random random)
    {
        Directory.CreateDirectory(_game.Mods);
        string[] folders = ["", "E/", "E/Sub/", "F/", "G/", "outra cópia 2/E/"];
        var used = new HashSet<string>();
        _names.Clear();
        _pages.Clear();
        if (random.Next(3) == 0) _names["A_P"] = "Dado pelo usuário";
        for (var i = random.Next(2, 10); i > 0; i--)
        {
            var (root, disabled) = random.Next(5) switch { 0 => ("~mods", true), 1 => ("~mods_disabled", true), _ => ("~mods", false) };
            var name = ((string[])["A_P", "B_P", "C_P"])[random.Next(3)];
            if (random.Next(5) > 0) _pages[$"{name} {i}"] = ((string[])["E", "F", "G", "Nome", "Outro: nome"])[random.Next(5)];
            var id = folders[random.Next(root == "~mods" ? folders.Length - 1 : folders.Length)] + name;
            if (used.Add($"{root}{disabled}{id}")) Add(id, $"{name} {i}", root, disabled);
        }
        for (var i = random.Next(4); i > 0; i--) Write($"~mods/{folders[random.Next(5)]}{(random.Next(3) == 0 ? "Fotos/" : "")}leia.txt", $"texto {i}");
    }

    private IEnumerable<string> Parents(string file)
    {
        for (var folder = Path.GetDirectoryName(file)!; folder != _game.Paks; folder = Path.GetDirectoryName(folder)!) yield return folder;
    }

    private void Add(string id, string content, string root = "~mods", bool disabled = false) => DiskMods.Add(_game, id, content, root, disabled);

    private void Write(string path, string content)
    {
        var file = Path.Combine(_game.Paks, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content);
    }

    /// <summary>Os mods, com o nome que o teste deu a cada um.</summary>
    private List<ModPackage> Scan() => [.. new GivenNames(_names).ApplyTo(DiskMods.Scan(_game).Select(m => _pages.TryGetValue(m.Fingerprint, out var page) ? m with { Archive = new SourceArchive("a.zip", null, null) { PageName = page } } : m))];

    private SortedDictionary<string, string> Snapshot() => DiskMods.Snapshot(_game.Paks);

    /// <summary>Um arquivo de cada mod e todos os outros.</summary>
    private List<string> Files() => [.. Snapshot().Where(f => f.Value != "pasta" && !f.Key.Contains(".ucas", StringComparison.Ordinal) && !f.Key.Contains(".utoc", StringComparison.Ordinal)).Select(f => f.Key)];

    private static List<string> ContentsOf(SortedDictionary<string, string> snapshot) => [.. snapshot.Where(f => f.Value != "pasta").Select(f => $"{Path.GetFileName(f.Key)} {f.Value}").Order(StringComparer.Ordinal)];

    private void AssertSame(int seed, SortedDictionary<string, string> expected)
    {
        var actual = Snapshot();
        Assert.True(expected.SequenceEqual(actual), $"Semente {seed}. Faltou ou mudou: {string.Join(", ", expected.Except(actual).Select(f => f.Key))}. Sobrou: {string.Join(", ", actual.Except(expected).Select(f => f.Key))}.");
    }

    /// <summary>Os mesmos arquivos com o mesmo conteúdo; a data de um que voltou de uma cópia é outra.</summary>
    private void AssertContents(SortedDictionary<string, string> expected) => Assert.Equal(expected.Select(f => (f.Key, f.Value.Split(' ')[0])), Snapshot().Select(f => (f.Key, f.Value.Split(' ')[0])));
}

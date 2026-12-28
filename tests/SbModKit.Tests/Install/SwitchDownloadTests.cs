using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;

namespace SbModKit.Tests.Install;

/// <summary>Trocas de perfil em que os mods que faltam vêm de arquivos baixados, numa instalação falsa.</summary>
public sealed class SwitchDownloadTests : IDisposable
{
    private readonly TempDirectory _root = new(Path.GetTempPath(), "sbmodkit-faltantes");
    private readonly GameLayout _game;
    private readonly Installer _installer;
    private readonly string _archive;

    public SwitchDownloadTests()
    {
        _game = new GameLayout(_root.Combine("Stellar Blade"));
        Directory.CreateDirectory(_game.Mods);
        _installer = new Installer(_game, FileHasher.Instance, _root.Combine("registros"));
        _archive = _root.Combine("Cabelos-77-1-0.zip");
        File.WriteAllText(_archive, "o zip");
    }

    public void Dispose() => _root.Dispose();

    [Fact]
    public void O_mod_achado_entra_no_lugar_que_o_perfil_guardou_e_desfazer_o_tira_do_jogo()
    {
        DiskMods.Add(_game, "Sai_P", "sai");
        DiskMods.Add(_game, "Volta_P", "volta", "~mods_disabled");
        var before = Snapshot();
        var profile = Profile(("Cabelo/Azul_P", "azul"), ("Volta_P", "volta"), ("Sumiu_P", "sumiu"));

        var plan = _installer.PlanSwitch(profile, Scan(), [Downloaded("Cabelo/Azul_P", "azul")]);

        Assert.Equal(before, Snapshot());
        Assert.Equal(["Sumiu_P"], plan.Missing);
        Assert.Equal([new SwitchedDownload("Cabelo/Azul_P", _archive, Hash(_archive))], plan.Downloads);
        Assert.Equal((2, 1, 6), (plan.Count(SwitchChange.Enters), plan.Count(SwitchChange.Leaves), plan.Moves.Count()));
        Assert.Equal(DiskMods.Extensions.Select(e => $"~mods/Cabelo/Azul_P{e}").Order(), plan.Copies.Select(c => Relative(c.File)).Order());
        // Outro conteúdo é outro plano: a confirmação de um não vale para o outro.
        Assert.NotEqual(plan.Code, _installer.PlanSwitch(profile, Scan()).Code);

        var record = _installer.Switch(plan, plan.Code);

        Assert.Equal([("Cabelo/Azul_P", "azul"), ("Volta_P", "volta")], Scan().Where(m => m.Enabled).Select(m => (m.Id, m.Fingerprint)));
        // Os arquivos extraídos saem do cache depois da troca, e o registro continua servindo.
        Directory.Delete(_root.Combine("cache"), recursive: true);
        Assert.Null(_installer.FindInterruption());
        var undo = _installer.PlanSwitchBack(record);
        Assert.Equal((plan.Downloads.Single(), 3, 6), (undo.Downloads.Single(), undo.Copies.Count(), undo.Moves.Count()));
        _installer.SwitchBack(record, undo.Code);
        Assert.Equal(before, Snapshot());
        Assert.Equal("o zip", File.ReadAllText(_archive));
    }

    /// <summary>O lugar guardado pode ser o de um mod que a mesma troca tira dali.</summary>
    [Fact]
    public void O_lugar_do_mod_achado_pode_ser_o_de_um_que_sai()
    {
        DiskMods.Add(_game, "Cabelo/Azul_P", "outro", disabled: false);
        DiskMods.Add(_game, "Cópia/Azul_P", "outro");
        var profile = Profile(("Cabelo/Rosa_P", "outro"), ("Cópia/Azul_P", "outro"), ("Cabelo/Azul_P", "azul"));
        var before = Snapshot();

        var plan = _installer.PlanSwitch(profile, Scan(), [Downloaded("Cabelo/Azul_P", "azul")]);
        var record = _installer.Switch(plan, plan.Code);

        Assert.Equal([("Cabelo/Azul_P", "azul"), ("Cabelo/Rosa_P", "outro"), ("Cópia/Azul_P", "outro")], Scan().Where(m => m.Enabled).Select(m => (m.Id, m.Fingerprint)));
        _installer.SwitchBack(record, _installer.PlanSwitchBack(record).Code);
        Assert.Equal(before, Snapshot());
    }

    /// <summary>
    /// O perfil é de antes de as pastas terem o nome dos mods: as de antes não voltam, nem as subpastas se perdem. Num perfil
    /// de depois, vale o lugar exato, mesmo que a pasta tenha outro nome.
    /// </summary>
    [Fact]
    public void Num_perfil_de_antes_das_pastas_com_nome_o_mod_achado_vai_para_a_pasta_com_o_nome_dele()
    {
        DiskMods.Add(_game, "Fica_P/Fica_P", "fica");
        DiskMods.Add(_game, "Página/Dois_P", "de outro");
        var profile = Profile(("1_Antiga/Fica_P", "fica"), ("9_Antiga/Um_P", "um"), ("9_Antiga/Dois_P", "dois"), ("0_Antiga/Sub/Um_P", "um de novo"), ("8_Antiga/Um_P", "um repetido"), ("Página (3)/Já_P", "já"), ("Solto_P", "solto"), ("Dois_P", "de outro"));
        DownloadedMod[] found = [Downloaded("9_Antiga/Um_P", "um"), Downloaded("9_Antiga/Dois_P", "dois"), Downloaded("0_Antiga/Sub/Um_P", "um de novo"), Downloaded("8_Antiga/Um_P", "um repetido"), Downloaded("Página (3)/Já_P", "já"), Downloaded("Solto_P", "solto", "Outra: página")];
        var before = Snapshot();

        var plan = _installer.PlanSwitch(profile, Scan(), found);
        var record = _installer.Switch(plan, plan.Code);

        Assert.Equal(
            ["Dois_P", "Fica_P/Fica_P", "Outra_ página/Solto_P", "Página (2)/Um_P", "Página (3)/Já_P", "Página/Dois_P", "Página/Sub/Um_P", "Página/Um_P"],
            Scan().Where(m => m.Enabled).Select(m => m.Id).Order(StringComparer.Ordinal));
        Assert.True(_installer.PlanSwitch(profile, Scan().ConvertAll(m => m.Id.StartsWith("Página") ? m with { CustomName = "Página" } : m.Name == "Solto_P" ? m with { CustomName = "Outra: página" } : m)).IsCurrent);
        _installer.SwitchBack(record, _installer.PlanSwitchBack(record).Code);
        Assert.Equal(before, Snapshot());

        var same = Profile(("Fica_P/Fica_P", "fica"), ("9_Antiga/Um_P", "um"), ("Página/Dois_P", "de outro"));
        Assert.All(_installer.PlanSwitch(same, Scan(), [found[0]]).Copies, c => Assert.StartsWith("~mods/9_Antiga/Um_P", Relative(c.File)));
    }

    /// <summary>Em cada um dos passos: um arquivo no caminho, e uma queda de energia logo depois.</summary>
    [Fact]
    public void Falhar_ou_parar_em_qualquer_passo_deixa_tudo_como_era()
    {
        DiskMods.Add(_game, "Trajes/Sai_P", "sai");
        DiskMods.Add(_game, "Volta_P", "volta", "~mods_disabled");
        var before = Snapshot();
        var profile = Profile(("Cabelo/Azul_P", "azul"), ("Volta_P", "volta"), ("Trajes/Longo_P", "longo"));
        var plan = Plan();
        Assert.Equal(12, plan.Steps.Count);

        for (var i = 0; i < plan.Steps.Count; i++)
        {
            var blocked = plan.Steps[i].Target;
            var existed = Directory.Exists(Path.GetDirectoryName(blocked));
            Directory.CreateDirectory(Path.GetDirectoryName(blocked)!);
            File.WriteAllText(blocked, "outro");
            var withOther = Snapshot();
            Assert.Contains("falhou e foi desfeita", Assert.Throws<InstallException>(() => { _installer.Switch(plan, plan.Code); }).Message);
            Assert.Equal(withOther, Snapshot());
            File.Delete(blocked);
            if (!existed) Directory.Delete(Path.GetDirectoryName(blocked)!);
            Assert.Equal(before, Snapshot());
        }

        for (var done = 1; done < plan.Steps.Count; done++)
        {
            var record = Interrupt(plan, done);
            Assert.Contains("foi interrompida no meio", _installer.FindInterruption());
            _installer.SwitchBack(record, _installer.PlanSwitchBack(record).Code);
            Assert.Equal(before, Snapshot());
            Assert.Null(_installer.FindInterruption());
        }

        SwitchPlan Plan() => _installer.PlanSwitch(profile, Scan(), [Downloaded("Cabelo/Azul_P", "azul"), Downloaded("Trajes/Longo_P", "longo")]);
    }

    /// <summary>A energia caiu na volta, com uma cópia já escondida para ser apagada.</summary>
    [Fact]
    public void Uma_volta_interrompida_continua_de_onde_parou_e_nao_deixa_restos()
    {
        DiskMods.Add(_game, "Sai_P", "sai");
        var before = Snapshot();
        var plan = _installer.PlanSwitch(Profile(("Cabelo/Azul_P", "azul")), Scan(), [Downloaded("Cabelo/Azul_P", "azul")]);
        var record = _installer.Switch(plan, plan.Code);
        var first = _installer.PlanSwitchBack(record).Steps[0];
        Assert.Equal(StepKind.Delete, first.Kind);
        File.Move(first.Source, Installer.HiddenPath(first.Source, first.Sha256));
        (SwitchRecord.Load(record) with { FinishedAt = null }).Save(record);
        Assert.Contains("foi interrompida no meio", _installer.FindInterruption());

        _installer.SwitchBack(record, _installer.PlanSwitchBack(record).Code);

        Assert.Equal(before, Snapshot());
    }

    /// <summary>Sem o arquivo baixado, a cópia do jogo é a única: ela não é apagada, e o mod pode ser só desligado.</summary>
    [Fact]
    public void Sem_o_arquivo_baixado_de_antes_desfazer_e_recusado_e_trocar_de_perfil_guarda_o_mod()
    {
        DiskMods.Add(_game, "Fica_P", "fica");
        var home = _installer.Capture("Casa", Scan());
        var plan = _installer.PlanSwitch(Profile(("Fica_P", "fica"), ("Azul_P", "azul")), Scan(), [Downloaded("Azul_P", "azul")]);
        var record = _installer.Switch(plan, plan.Code);
        var after = Snapshot();

        File.WriteAllText(_archive, "outro zip");
        Assert.Contains($"o Azul_P veio de {_archive}, que não está mais lá como era", Assert.Throws<InstallException>(() => _installer.PlanSwitchBack(record)).Message);
        // Para a lista de perfis, que não lê o arquivo inteiro, basta que ele exista.
        Assert.True(_installer.PlanSwitchBack(record, readsArchives: false).IsUndo);
        File.Delete(_archive);
        Assert.Throws<InstallException>(() => _installer.PlanSwitchBack(record, readsArchives: false));
        Assert.Equal(after, Snapshot());

        var back = _installer.PlanSwitch(home, Scan());
        _installer.Switch(back, back.Code);
        Assert.Equal([("Azul_P", false), ("Fica_P", true)], Scan().Select(m => (m.Id, m.Enabled)));
    }

    [Fact]
    public void Um_arquivo_que_mudou_depois_da_troca_nao_e_apagado()
    {
        var plan = _installer.PlanSwitch(Profile(("Azul_P", "azul")), Scan(), [Downloaded("Azul_P", "azul")]);
        var record = _installer.Switch(plan, plan.Code);
        File.WriteAllText(Path.Combine(_game.Mods, "Azul_P.ucas"), "mexido");
        var after = Snapshot();

        Assert.Contains("mudou depois do plano; nada foi apagado", Assert.Throws<InstallException>(() => _installer.SwitchBack(record, _installer.PlanSwitchBack(record).Code)).Message);

        Assert.Equal(after, Snapshot());
    }

    [Fact]
    public void Um_mod_que_nao_falta_mais_nao_e_copiado()
    {
        DiskMods.Add(_game, "Azul_P", "azul", "~mods_disabled");

        var plan = _installer.PlanSwitch(Profile(("Azul_P", "azul")), Scan(), [Downloaded("Azul_P", "azul")]);

        Assert.Empty(plan.Downloads);
        Assert.All(plan.Steps, s => Assert.Equal(StepKind.Move, s.Kind));
    }

    /// <summary>Um registro editado não consegue mandar apagar um mod que a troca não copiou.</summary>
    [Fact]
    public void Um_registro_editado_nao_apaga_o_que_a_troca_nao_copiou()
    {
        DiskMods.Add(_game, "Fica_P", "fica");
        var plan = _installer.PlanSwitch(Profile(("Fica_P", "fica"), ("Azul_P", "azul")), Scan(), [Downloaded("Azul_P", "azul")]);
        var record = _installer.Switch(plan, plan.Code);
        var loaded = SwitchRecord.Load(record);

        (loaded with { Downloads = [] }).Save(record);
        Assert.Contains("aponta para fora das pastas de mods", Assert.Throws<InstallException>(() => _installer.PlanSwitchBack(record)).Message);
        (loaded with { Steps = [.. loaded.Steps.Select(s => s with { Target = _root.Combine("fora", Path.GetFileName(s.Target)) })] }).Save(record);
        Assert.Throws<InstallException>(() => _installer.PlanSwitchBack(record));
    }

    /// <summary>Faz só os primeiros passos, como se a energia caísse no meio. A cópia seguinte pode ter ficado pela metade.</summary>
    private string Interrupt(SwitchPlan plan, int done)
    {
        var path = _root.Combine("registros", $"{Guid.NewGuid():N}{SwitchRecord.FileSuffix}");
        var created = new List<string>();
        foreach (var target in plan.Steps.Select(s => s.Target))
        {
            for (var folder = Path.GetDirectoryName(target)!; folder != _game.Paks && !Directory.Exists(folder); folder = Path.GetDirectoryName(folder)!) created.Add(folder);
        }
        new SwitchRecord { Profile = plan.Profile, StartedAt = DateTimeOffset.Now, Steps = plan.Steps, Mods = plan.Mods, Downloads = plan.Downloads, CreatedFolders = [.. created.Distinct()] }.Save(path);
        foreach (var step in plan.Steps.Take(done))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(step.Target)!);
            if (step.Kind == StepKind.Copy) File.Copy(step.Source, step.Target);
            else File.Move(step.Source, step.Target);
        }
        if (plan.Steps[done] is { Kind: StepKind.Copy } next)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(next.Target)!);
            File.WriteAllText(next.Target + Installer.TempSuffix, "met");
        }
        return path;
    }

    /// <summary>Um mod como sai da pasta de downloads: extraído para o cache, com o nome que o programa dá lá.</summary>
    private DownloadedMod Downloaded(string id, string content, string title = "Página")
    {
        var folder = Directory.CreateDirectory(_root.Combine("cache", content)).FullName;
        var files = new Dictionary<string, string>();
        foreach (var extension in DiskMods.Extensions)
        {
            var file = Path.Combine(folder, "mod" + extension);
            File.WriteAllText(file, content + extension);
            files[file] = Hash(file);
        }
        return new DownloadedMod(new SwitchedDownload(id, _archive, Hash(_archive)), title, files);
    }

    private static string Hash(string file) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file)));

    private static ModProfile Profile(params (string Id, string Content)[] mods) => new()
    {
        Name = "Perfil", SavedAt = DateTimeOffset.UnixEpoch, Mods = [.. mods.Select(m => new ProfileMod(m.Id, m.Content, [.. DiskMods.Extensions.Select(e => m.Id + e)]))],
    };

    private string Relative(string file) => Path.GetRelativePath(_game.Paks, file).Replace('\\', '/');

    private List<ModPackage> Scan() => DiskMods.Scan(_game);

    private SortedDictionary<string, string> Snapshot() => DiskMods.Snapshot(_game.Paks);
}

using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;

namespace SbModKit.Tests.Install;

/// <summary>A instalação de mods baixados, numa instalação falsa. Nenhum teste toca na pasta do jogo de verdade.</summary>
public sealed class DownloadInstallTests : IDisposable
{
    private const string Mods = "SB/Content/Paks/~mods";
    private const string Off = "SB/Content/Paks/~mods_disabled";
    private const string Logic = "SB/Content/Paks/LogicMods";
    private const string Scripts = "SB/Binaries/Win64/ue4ss/Mods";
    private const string Plugins = "SB/Binaries/Win64/CPS/Plugins";

    private readonly TempDirectory _root = new(Path.GetTempPath(), "sbmodkit-baixados");
    private readonly GameLayout _game;
    private readonly Installer _installer;
    private readonly string _archive;

    public DownloadInstallTests()
    {
        _game = new GameLayout(_root.Combine("Stellar Blade"));
        _installer = new Installer(_game, FileHasher.Instance, _root.Combine("registros"));
        DiskMods.Add(_game, "Fica/Fica_P", "fica");
        Directory.CreateDirectory(_game.Ue4ssMods);
        File.WriteAllText(Path.Combine(_game.Ue4ssMods, "mods.txt"), "Keybinds : 1");
        Directory.CreateDirectory(_game.CpsPlugins);
        _archive = _root.Combine("Cabelos-77-1-0.zip");
        File.WriteAllText(_archive, "o zip");
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose() => _root.Dispose();

    [Fact]
    public async Task Planejar_nao_toca_em_nada_e_cada_tipo_vai_para_o_seu_lugar()
    {
        var before = Snapshot();

        var plan = await PlanAsync("Cabelos", [Pak("Cores/Azul_P"), Pak("LogicMods/Menu", ModKind.LogicMod), Script("Luz", "Scripts/main.lua", "enabled.txt", "Luz.cfg"), Plugin("Foto.cps")]);

        Assert.Equal(before, Snapshot());
        Assert.Equal(("Cabelos", _archive, false), (plan.Package, plan.Archive, plan.IsUndo));
        Assert.Equal(
            new[]
            {
                $"{Mods}/Cabelos/Azul_P.pak", $"{Mods}/Cabelos/Azul_P.ucas", $"{Mods}/Cabelos/Azul_P.utoc", $"{Logic}/Cabelos/Menu.pak", $"{Logic}/Cabelos/Menu.ucas", $"{Logic}/Cabelos/Menu.utoc",
                $"{Scripts}/Luz/Scripts/main.lua", $"{Scripts}/Luz/enabled.txt", $"{Scripts}/Luz/Luz.cfg", $"{Plugins}/Foto.cps",
            }.Order(StringComparer.Ordinal),
            plan.Steps.Select(s => Relative(s.Target)).Order(StringComparer.Ordinal));
        // O que faz o jogo, ou o UE4SS, carregar o mod é copiado por último.
        Assert.All(plan.Steps.TakeLast(3), s => Assert.True(s.Target.EndsWith(".utoc", StringComparison.Ordinal) || s.Target.EndsWith("enabled.txt", StringComparison.Ordinal)));
        Assert.All(plan.Steps, s => Assert.Equal(StepKind.Copy, s.Kind));
    }

    [Fact]
    public async Task Instalar_e_desfazer_deixa_o_jogo_como_era()
    {
        var before = Snapshot();
        var plan = await PlanAsync("Cabelos", [Pak("Cores/Azul_P"), Pak("LogicMods/Menu", ModKind.LogicMod), Script("Luz", "Scripts/main.lua", "enabled.txt"), Plugin("Foto.cps")]);

        var record = _installer.Execute(plan, plan.Code);

        Assert.Equal("Azul_P.pak", File.ReadAllText(InGame($"{Mods}/Cabelos/Azul_P.pak")));
        Assert.Equal("Scripts/main.lua", File.ReadAllText(InGame($"{Scripts}/Luz/Scripts/main.lua")));
        Assert.Equal((_archive, 3), (InstallRecord.Load(record).Archive, InstallRecord.Load(record).Format));
        Assert.Equal(record, _installer.FindRecord("Cabelos"));

        // Os arquivos extraídos já saíram do cache: quem ainda guarda os mods é o zip.
        Directory.Delete(_root.Combine("cache"), recursive: true);
        var undo = _installer.PlanRollback(record);
        Assert.Empty(undo.UniqueFiles);
        Assert.Equal($"O que a instalação copiou é apagado do jogo, e o arquivo baixado continua em {_archive}. Nenhum outro arquivo é apagado.", undo.UndoPromise);
        Assert.Equal(["Cores/Azul_P", "Foto", "LogicMods/Menu", "Luz"], undo.Steps.Select(s => s.Mod).Distinct().Order(StringComparer.Ordinal));
        var result = _installer.Rollback(record, undo.Code);

        Assert.Empty(result.UndeletedFiles);
        Assert.Equal(before, Snapshot());
        Assert.True(File.Exists(_archive));
    }

    [Fact]
    public async Task Sem_a_confirmacao_do_plano_nada_acontece()
    {
        var plan = await PlanAsync("Cabelos", [Pak("Azul_P")]);
        var before = Snapshot();

        Assert.Contains("confirmação não corresponde", Assert.Throws<InstallException>(() => { _installer.Execute(plan, "sim"); }).Message);

        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public async Task Uma_falha_no_meio_devolve_tudo_ao_lugar()
    {
        DiskMods.Add(_game, "Antigo/Azul_P", "antigo");
        var plan = await PlanAsync("Cabelos", [Pak("Azul_P"), Script("Luz", "Scripts/main.lua", "enabled.txt")], disable: [Installed("Antigo/Azul_P")]);
        var before = Snapshot();
        // O antivírus tirou um dos arquivos extraídos entre o plano e a confirmação.
        File.Delete(plan.Steps.Single(s => s.Target.EndsWith("enabled.txt", StringComparison.Ordinal)).Source);

        Assert.Throws<InstallException>(() => { _installer.Execute(plan, plan.Code); });

        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public async Task O_que_mudou_depois_da_instalacao_so_sai_com_aviso_ou_com_uma_copia()
    {
        var record = await InstallAsync("Luzes", [Script("Luz", "Scripts/main.lua", "enabled.txt", "Luz.cfg")]);
        var config = InGame($"{Scripts}/Luz/Luz.cfg");
        File.WriteAllText(config, "Temperature=7500");

        var plan = _installer.PlanRollback(record);
        Assert.Equal([config], plan.UniqueFiles);
        Assert.Contains("um dos arquivos não existe igual em nenhum outro lugar", plan.UndoPromise);

        var kept = _root.Combine("copias");
        var withCopy = _installer.PlanRollback(record, backupFolder: kept);
        Assert.Empty(withCopy.UniqueFiles);
        _installer.Rollback(record, withCopy.Code, backupFolder: kept);
        Assert.Equal("Temperature=7500", File.ReadAllText(Path.Combine(kept, "Luzes", "SB", "Binaries", "Win64", "ue4ss", "Mods", "Luz", "Luz.cfg")));
        Assert.False(Directory.Exists(InGame($"{Scripts}/Luz")));
    }

    [Fact]
    public async Task Sem_o_arquivo_baixado_desfazer_avisa_que_nao_fica_outra_copia()
    {
        var record = await InstallAsync("Cabelos", [Pak("Azul_P")]);
        // Outro arquivo com o mesmo nome não é o de onde o mod veio.
        File.WriteAllText(_archive, "outra versão");
        Assert.Equal(3, _installer.PlanRollback(record).UniqueFiles.Count);

        File.Delete(_archive);
        var plan = _installer.PlanRollback(record);
        Assert.Equal(3, plan.UniqueFiles.Count);
        Assert.Contains("3 arquivos não existem iguais em nenhum outro lugar", plan.UndoPromise);
    }

    [Fact]
    public async Task O_que_o_script_criou_na_pasta_dele_fica()
    {
        var record = await InstallAsync("Luzes", [Script("Luz", "Scripts/main.lua", "enabled.txt")]);
        File.WriteAllText(InGame($"{Scripts}/Luz/registro.log"), "do script");

        _installer.Rollback(record, _installer.PlanRollback(record).Code);

        Assert.Equal(["registro.log"], Directory.GetFileSystemEntries(InGame($"{Scripts}/Luz")).Select(Path.GetFileName));
    }

    [Theory]
    [InlineData(DisableMethod.Move)]
    [InlineData(DisableMethod.Rename)]
    [InlineData(DisableMethod.Zip)]
    public async Task A_versao_antiga_que_o_usuario_marcou_e_desligada_e_volta_ao_desfazer(DisableMethod method)
    {
        // No mesmo lugar em que a nova vai entrar.
        DiskMods.Add(_game, "Cabelos/Azul_P", "antigo");
        var before = Snapshot();

        var plan = await PlanAsync("Cabelos", [Pak("Azul_P")], disable: [Installed("Cabelos/Azul_P")], method: method);
        Assert.Equal(["Cabelos/Azul_P"], plan.Disabled);
        var record = _installer.Execute(plan, plan.Code);

        Assert.Equal("Azul_P.pak", File.ReadAllText(InGame($"{Mods}/Cabelos/Azul_P.pak")));
        if (method == DisableMethod.Move) Assert.Equal("antigo.pak", File.ReadAllText(InGame($"{Off}/Cabelos/Azul_P.pak.disabled")));
        if (method == DisableMethod.Rename) Assert.Equal("antigo.pak", File.ReadAllText(InGame($"{Mods}/Cabelos/Azul_P.pak.disabled")));
        if (method == DisableMethod.Zip) Assert.True(File.Exists(InGame($"{Mods}/Cabelos/Azul_P.zip")));

        _installer.Rollback(record, _installer.PlanRollback(record).Code);
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public async Task Com_o_lugar_ocupado_o_mod_vai_para_uma_pasta_com_numero()
    {
        DiskMods.Add(_game, "Cabelos/Azul_P", "antigo");
        var before = File.ReadAllText(InGame($"{Mods}/Cabelos/Azul_P.pak"));

        // Outro mod do mesmo download cabe na pasta que já existe.
        await InstallAsync("Cabelos", [Pak("Rosa_P")]);
        await InstallAsync("Cabelos", [Pak("Azul_P")]);

        Assert.True(File.Exists(InGame($"{Mods}/Cabelos/Rosa_P.pak")));
        Assert.True(File.Exists(InGame($"{Mods}/Cabelos (2)/Azul_P.pak")));
        Assert.Equal(before, File.ReadAllText(InGame($"{Mods}/Cabelos/Azul_P.pak")));
    }

    [Fact]
    public async Task Dois_mods_de_mesmo_nome_ficam_nas_pastas_do_download()
    {
        var plan = await PlanAsync("Trajes", [Pak("Com alça/Traje_P"), Pak("Sem alça/Traje_P"), Pak("Extra/Luva_P")]);

        Assert.Equal(
            [$"{Mods}/Trajes/Com alça/Traje_P.pak", $"{Mods}/Trajes/Luva_P.pak", $"{Mods}/Trajes/Sem alça/Traje_P.pak"],
            plan.Steps.Select(s => Relative(s.Target)).Where(f => f.EndsWith(".pak", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
        // O UE4SS acha um Blueprint pelo nome do pak: dois iguais não funcionam juntos.
        Assert.Contains("dois Blueprints chamados Menu", await FailAsync("Menus", Pak("LogicMods/A/Menu", ModKind.LogicMod), Pak("LogicMods/B/Menu", ModKind.LogicMod)));
    }

    [Theory]
    [InlineData("Traje: \"Noite\" / Dia?", "Traje_ _Noite_ _ Dia_")]
    [InlineData("Cabelo v1. ", "Cabelo v1")]
    [InlineData("..", "Mod")]
    [InlineData("../../fora", ".._.._fora")]
    public async Task O_nome_do_download_vira_um_nome_de_pasta_que_o_Windows_aceita(string title, string folder)
    {
        var plan = await PlanAsync(title, [Pak("Azul_P")]);

        Assert.Equal(folder, plan.Package);
        Assert.All(plan.Steps, s => Assert.Equal($"{Mods}/{folder}", Relative(Path.GetDirectoryName(s.Target)!)));
    }

    [Theory]
    [InlineData("../fora.lua")]
    [InlineData("Scripts/../../fora.lua")]
    [InlineData("C:/fora.lua")]
    [InlineData("Scripts//main.lua")]
    [InlineData("Scripts/con?.lua")]
    [InlineData("Scripts/..\\fora.lua")]
    [InlineData("Scripts/fim. ")]
    public async Task Um_caminho_suspeito_nao_e_instalado(string path)
    {
        var before = Snapshot();

        Assert.Contains("um nome que o Windows não aceita", await FailAsync("Luzes", Script("Luz", "Scripts/main.lua", path)));

        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public async Task Sem_o_carregador_ou_com_o_lugar_ocupado_explica_o_que_falta()
    {
        Directory.CreateDirectory(InGame($"{Scripts}/Luz/Scripts"));
        File.WriteAllText(InGame($"{Plugins}/Foto.cps"), "outro");
        Assert.Contains("Já existe a pasta", await FailAsync("Luzes", Script("Luz", "Scripts/main.lua")));
        Assert.Contains("Já existe", await FailAsync("Fotos", Plugin("Foto.cps")));

        Directory.Delete(_game.Ue4ssMods, recursive: true);
        Directory.Delete(_game.CpsPlugins, recursive: true);
        Assert.Contains("precisa do UE4SS", await FailAsync("Luzes", Script("Luz", "Scripts/main.lua")));
        Assert.Contains("precisa do CPS", await FailAsync("Fotos", Plugin("Foto.cps")));
        Assert.Equal("Não dá para instalar o dwmapi.dll por aqui.", await FailAsync("UE4SS", new ExtractedMod("dwmapi", "dwmapi.dll", ModKind.DllProxy, [File_("dwmapi.dll")])));
        Assert.Equal("Nenhum mod foi escolhido.", await FailAsync("Nada"));
    }

    [Fact]
    public async Task Com_um_dos_mods_desligado_desfazer_pede_para_liga_lo_antes()
    {
        var record = await InstallAsync("Cabelos", [Pak("Azul_P"), Pak("Rosa_P")]);
        var toggle = _installer.PlanToggle([new ModToggle(Installed("Cabelos/Rosa_P"), false)]);
        _installer.Switch(toggle, toggle.Code);
        var before = Snapshot();

        var error = Assert.Throws<InstallException>(() => { _installer.PlanRollback(record); }).Message;

        Assert.StartsWith("O Rosa_P, desta instalação, está desligado, em ", error);
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public async Task Desfazer_nunca_apaga_nada_na_pasta_de_downloads()
    {
        var record = await InstallAsync("Cabelos", [Pak("Azul_P")]);

        Assert.Contains("nada na pasta de downloads é apagado", Assert.Throws<InstallException>(() => { _installer.PlanRollback(record, deletePackage: true); }).Message);
        Assert.Null(_installer.PlanRollback(record).PackageFolder);
    }

    [Fact]
    public async Task Um_registro_editado_nao_aponta_para_fora_das_pastas_de_mods()
    {
        var record = await InstallAsync("Cabelos", [Pak("Azul_P")]);
        var outside = Path.Combine(_game.Binaries, "SB-Win64-Shipping.exe");
        File.WriteAllText(outside, "o jogo");
        var loaded = InstallRecord.Load(record);
        (loaded with { Steps = [.. loaded.Steps, loaded.Steps[0] with { Target = outside }] }).Save(record);

        Assert.Contains("aponta para fora das pastas de mods", Assert.Throws<InstallException>(() => { _installer.PlanRollback(record); }).Message);
    }

    private static readonly string[] Trio = [".pak", ".ucas", ".utoc"];

    private ExtractedMod Pak(string id, ModKind kind = ModKind.Zen) => new(id, Path.GetFileName(id), kind, [.. Trio.Select(e => File_(Path.GetFileName(id) + e))]);

    private ExtractedMod Script(string name, params string[] files) => new(name, name, ModKind.Ue4ssLua, [.. files.Select(File_)]);

    private ExtractedMod Plugin(string name) => new(Path.GetFileNameWithoutExtension(name), name, ModKind.CpsPlugin, [File_(name)]);

    /// <summary>Um arquivo no cache, com um número no lugar do nome; o conteúdo é o caminho dele no download.</summary>
    private ExtractedFile File_(string path)
    {
        var folder = Directory.CreateDirectory(_root.Combine("cache")).FullName;
        var file = Path.Combine(folder, Directory.GetFiles(folder).Length.ToString());
        File.WriteAllText(file, path);
        return new ExtractedFile(file, path);
    }

    private async Task<InstallPlan> PlanAsync(string title, ExtractedMod[] mods, ModPackage[]? disable = null, DisableMethod method = DisableMethod.Move) =>
        await _installer.PlanDownloadAsync(new ExtractedDownload(_archive, await FileHasher.Instance.Sha256Async(_archive, Cancellation), title, mods), disable ?? [], method, Cancellation);

    private async Task<string> InstallAsync(string title, ExtractedMod[] mods)
    {
        var plan = await PlanAsync(title, mods);
        return _installer.Execute(plan, plan.Code);
    }

    private async Task<string> FailAsync(string title, params ExtractedMod[] mods) => (await Assert.ThrowsAsync<InstallException>(() => PlanAsync(title, mods))).Message;

    private ModPackage Installed(string id) => DiskMods.Scan(_game).Single(m => m.Id == id && m.Enabled);

    /// <summary>Com a barra do sistema: no Windows, o plano escreve o caminho com a outra.</summary>
    private string InGame(string path) => Path.Combine([_game.Root, .. path.Split('/')]);

    private string Relative(string path) => Path.GetRelativePath(_game.Root, path).Replace('\\', '/');

    private SortedDictionary<string, string> Snapshot() => DiskMods.Snapshot(_game.Root);
}

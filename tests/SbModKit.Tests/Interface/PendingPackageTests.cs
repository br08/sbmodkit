using SbModKit.App.ViewModels;
using SbModKit.Install;

namespace SbModKit.Tests.Interface;

/// <summary>
/// O pacote de um merge só vai para a pasta de saída quando a instalação é confirmada, com o instalador de verdade num
/// jogo falso: o que está nela com o mesmo nome só muda se tudo der certo.
/// </summary>
public sealed class PendingPackageTests : IDisposable
{
    private const string Package = "00_Merged_P";

    private readonly DiskKit _kit = new();
    private readonly FakePlatform _platform;
    private readonly ShellViewModel _shell;

    public PendingPackageTests()
    {
        _platform = new FakePlatform(_ => _kit);
        _shell = new ShellViewModel(_platform);
    }

    private string Output => _kit.Outside("Backup");

    private string Installed => Path.Combine(_kit.Game.Mods, Package);

    public void Dispose() => _kit.Dispose();

    /// <summary>Cada arquivo que está na pasta, com o conteúdo dele; vazio se ela não existe.</summary>
    private static Dictionary<string, string> Contents(string folder) => Directory.Exists(folder)
        ? Directory.GetFiles(folder, "*", SearchOption.AllDirectories).ToDictionary(f => Path.GetRelativePath(folder, f), File.ReadAllText)
        : [];

    private string TextOf(string folder, string extension) => File.ReadAllText(Path.Combine(folder, $"{Package}.{extension}"));

    [Fact]
    public async Task Agora_nao_nao_deixa_nada_na_pasta_de_saida()
    {
        await _shell.StartAsync();
        var pending = _kit.Prepare(Output, Package, "v1");
        await _shell.InstallAsync(pending);
        Assert.False(Directory.Exists(Output));

        _shell.Dialog!.CancelCommand.Execute(null);

        Assert.False(Directory.Exists(Output));
        Assert.False(Directory.Exists(pending.Built.Directory));
        Assert.Empty(Contents(_kit.Game.Mods));
    }

    [Fact]
    public async Task Agora_nao_mantem_o_pacote_que_ja_tinha_o_nome()
    {
        await _shell.StartAsync();
        _kit.Generate(Output, Package, "outro");
        var before = Contents(Output);
        await _shell.InstallAsync(_kit.Prepare(Output, Package, "v1"));

        _shell.Dialog!.CancelCommand.Execute(null);

        Assert.Equal(before, Contents(Output));
    }

    [Fact]
    public async Task Ao_instalar_o_pacote_fica_nas_duas_pastas_e_da_para_desfazer()
    {
        await _shell.StartAsync();
        // Um pacote anterior com o mesmo nome, e um arquivo que não é dele.
        _kit.Generate(Output, Package, "outro");
        File.WriteAllText(Path.Combine(Output, Package, "res.json"), "decisões");
        var pending = _kit.Prepare(Output, Package, "v1");
        await _shell.InstallAsync(pending);

        await _shell.Dialog!.ConfirmCommand.ExecuteAsync(null);

        Assert.Null(_shell.Dialog);
        Assert.False(Directory.Exists(pending.Built.Directory));
        Assert.Equal("v1.ucas", TextOf(Installed, "ucas"));
        var saved = Path.Combine(Output, Package);
        Assert.Equal("v1.ucas", TextOf(saved, "ucas"));
        Assert.Equal(["00_Merged_P.pak", "00_Merged_P.ucas", "00_Merged_P.utoc", "manifest.json", "res.json"], Contents(saved).Keys.Order(StringComparer.Ordinal));
        // O registro cita a pasta de saída, e não a temporária: a cópia que fica lá é reconhecida ao desfazer.
        var (path, _) = Assert.Single(await _kit.FindInstallationsAsync(TestContext.Current.CancellationToken));
        var undo = await _kit.PlanRollbackAsync(path, deletePackage: false, backupFolder: null, TestContext.Current.CancellationToken);
        Assert.Equal(saved, undo.PackageFolder);
        Assert.Empty(undo.UniqueFiles);
    }

    /// <summary>
    /// A cópia da versão instalada que está na pasta de saída vai dar lugar à nova. Ela não conta como cópia: sem o aviso, a
    /// versão anterior se perderia.
    /// </summary>
    [Fact]
    public async Task A_versao_que_vai_ser_trocada_na_pasta_de_saida_nao_conta_como_copia()
    {
        await _shell.StartAsync();
        await _shell.InstallAsync(_kit.Prepare(Output, Package, "v1"));
        await _shell.Dialog!.ConfirmCommand.ExecuteAsync(null);
        await _shell.InstallAsync(_kit.Prepare(Output, Package, "v2"));
        var dialog = _shell.Dialog!;
        Assert.True(dialog.WarnsLoss);
        Assert.False(dialog.ConfirmCommand.CanExecute(null));

        // Na pasta de saída, a cópia ganha outro nome: o do pacote é o do novo, que ainda não está lá.
        Directory.Delete(Path.Combine(Output, Package), recursive: true);
        _platform.PickedFolder = Output;
        await dialog.ChooseBackupCommand.ExecuteAsync(null);
        var backup = Path.Combine(Output, Package + " (2)");
        Assert.Equal(backup, dialog.Plan!.BackupDirectory);
        await dialog.ConfirmCommand.ExecuteAsync(null);

        Assert.Null(_shell.Dialog);
        Assert.Equal("v1.ucas", TextOf(backup, "ucas"));
        Assert.Equal("v2.ucas", TextOf(Path.Combine(Output, Package), "ucas"));
        Assert.Equal("v2.ucas", TextOf(Installed, "ucas"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Se_a_instalacao_falha_a_pasta_de_saida_volta_ao_que_era(bool hadPackage)
    {
        await _shell.StartAsync();
        if (hadPackage) _kit.Generate(Output, Package, "outro");
        var before = Contents(Output);
        var pending = _kit.Prepare(Output, Package, "v1");
        await _shell.InstallAsync(pending);
        // O arquivo muda depois do plano: a cópia para ~mods confere o hash e recusa.
        File.WriteAllText(Path.Combine(pending.Built.Directory, Package + ".utoc"), "estragado");

        await _shell.Dialog!.ConfirmCommand.ExecuteAsync(null);

        Assert.StartsWith("A instalação falhou e foi desfeita", _shell.Dialog!.Notice!.Text, StringComparison.Ordinal);
        Assert.Equal(before, Contents(Output));
        Assert.Equal(hadPackage, Directory.Exists(Path.Combine(Output, Package)));
        Assert.Empty(Contents(_kit.Game.Mods));
        // Com a janela ainda aberta, desistir também não deixa nada.
        _shell.Dialog.CancelCommand.Execute(null);
        Assert.Equal(before, Contents(Output));
        Assert.False(Directory.Exists(pending.Built.Directory));
    }

    /// <summary>O final _P é só dos arquivos: a janela, a pasta em ~mods e o recado do fim usam o nome que o usuário digitou.</summary>
    [Fact]
    public async Task O_pacote_aparece_com_o_nome_digitado_ja_antes_de_instalar()
    {
        const string file = "Combate do meu jeito_P", title = "Combate do meu jeito";
        await _shell.StartAsync();
        await _shell.InstallAsync(_kit.Prepare(Output, file, "v1", title));
        Assert.Equal(title, Assert.Single(_shell.Dialog!.Lines).Mod);
        // Sem instalar, o nome não fica guardado.
        Assert.Empty(_kit.Given);

        await _shell.Dialog.ConfirmCommand.ExecuteAsync(null);

        Assert.StartsWith($"{title} foi instalado.", _shell.Notice!.Text, StringComparison.Ordinal);
        Assert.Equal(["manifest.json", $"{file}.pak", $"{file}.ucas", $"{file}.utoc"], Contents(Path.Combine(_kit.Game.Mods, title)).Keys.Order(StringComparer.OrdinalIgnoreCase).OrderBy(f => f != "manifest.json"));
        Assert.True(File.Exists(Path.Combine(Output, file, $"{file}.utoc")));
    }

    [Fact]
    public async Task Com_o_jogo_aberto_nada_vai_para_a_pasta_de_saida()
    {
        await _shell.StartAsync();
        await _shell.InstallAsync(_kit.Prepare(Output, Package, "v1"));
        _platform.IsGameRunning = true;
        await _shell.Dialog!.ConfirmCommand.ExecuteAsync(null);
        Assert.False(Directory.Exists(Output));

        _platform.IsGameRunning = false;
        await _shell.Dialog!.ConfirmCommand.ExecuteAsync(null);
        Assert.Equal("v1.ucas", TextOf(Installed, "ucas"));
        Assert.Equal("v1.ucas", TextOf(Path.Combine(Output, Package), "ucas"));
    }
}

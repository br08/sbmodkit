using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Toolchain;
using SbModKit.Workspace;

namespace SbModKit.Tests.Install;

/// <summary>A janela, no Windows, e a linha de comando, no WSL, usam os mesmos registros.</summary>
public sealed class SharedRecordTests : IDisposable
{
    private const string WindowsMods = @"D:\Games\Stellar Blade\SB\Content\Paks\~mods\A_P\A_P.pak";
    private const string WslMods = "/mnt/d/Games/Stellar Blade/SB/Content/Paks/~mods/A_P/A_P.pak";

    private readonly TempDirectory _root = new(Path.GetTempPath(), "sbmodkit-registro");

    public void Dispose() => _root.Dispose();

    [Fact]
    public void No_WSL_as_configuracoes_e_os_registros_sao_os_do_Windows()
    {
        var folders = new[] { WorkspaceOptions.SettingsPath, WorkspaceOptions.RecordsFolder, WorkspaceOptions.ProfilesFolder }.Select(p => Path.GetDirectoryName(p)!).Distinct();

        var folder = Assert.Single(folders);
        Assert.Equal("SbModKit", Path.GetFileName(folder));
        if (HostPath.IsWsl) Assert.Matches("^/mnt/[a-z]/.+/AppData/Roaming/SbModKit$", folder);
    }

    /// <summary>O que inicia o jogo fica com o caminho do Windows, sem mexer no resto, e apagar a escolha tira só ela.</summary>
    [Fact]
    public void O_que_inicia_o_jogo_e_guardado_sem_mexer_no_resto()
    {
        var file = _root.Combine("settings.json");
        File.WriteAllText(file, """{ "language": "pt-BR" }""");
        Assert.Null(WorkspaceOptions.ReadLauncher(file));

        var launcher = HostPath.FromRecord(@"C:\Bin\sb.bat");
        WorkspaceOptions.SaveLauncher(file, launcher);
        Assert.Equal((@"C:\Bin\sb.bat", "pt-BR"), (WorkspaceOptions.ReadSettings(file)!.Launcher, WorkspaceOptions.ReadSettings(file)!.Language));
        Assert.Equal(launcher, WorkspaceOptions.ReadLauncher(file));

        WorkspaceOptions.SaveLauncher(file, null);
        Assert.Null(WorkspaceOptions.ReadLauncher(file));
        Assert.Equal("pt-BR", WorkspaceOptions.ReadSettings(file)!.Language);
    }

    [Fact]
    public void A_instalacao_e_guardada_com_os_caminhos_do_Windows_e_lida_com_os_daqui()
    {
        var here = HostPath.FromRecord(WindowsMods);
        Assert.Equal(HostPath.IsWsl ? WslMods : WindowsMods, here);
        var file = _root.Combine("a" + InstallRecord.FileSuffix);
        var record = new InstallRecord
        {
            Package = "A_P", StartedAt = DateTimeOffset.UnixEpoch, Disabled = ["B_P"], Archive = here, CreatedFolders = [here],
            Steps = [new InstallStep(StepKind.Copy, "A_P", here, here, "hash"), new InstallStep(StepKind.Delete, "A_P", here, "")],
            UndoSteps = [new InstallStep(StepKind.Delete, "A_P", here, "")],
        };

        record.Save(file);

        var text = File.ReadAllText(file);
        Assert.DoesNotContain("/mnt/", text);
        Assert.Contains(WindowsMods.Replace(@"\", @"\\"), text);
        var read = InstallRecord.Load(file);
        Assert.Equal(here, read.Archive);
        Assert.Equal([here], read.CreatedFolders);
        // Sem cópia igual em outro lugar, o destino fica vazio, e não vira um caminho.
        Assert.Equal(record.Steps, read.Steps);
        Assert.Equal(record.UndoSteps, read.UndoSteps);
    }

    [Fact]
    public void A_troca_tambem()
    {
        var here = HostPath.FromRecord(WindowsMods);
        var file = _root.Combine("a" + SwitchRecord.FileSuffix);
        var record = new SwitchRecord { Profile = "Um", StartedAt = DateTimeOffset.UnixEpoch, Mods = [new SwitchedMod("A_P", SwitchChange.Leaves)], CreatedFolders = [here], Steps = [new InstallStep(StepKind.Move, "A_P", here, here + ".disabled")] };

        record.Save(file);

        Assert.DoesNotContain("/mnt/", File.ReadAllText(file));
        var read = SwitchRecord.Load(file);
        Assert.Equal(record.Steps, read.Steps);
        Assert.Equal([here], read.CreatedFolders);
    }
}

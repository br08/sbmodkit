using System.ComponentModel;
using System.Diagnostics;
using SbModKit.Core;
using SbModKit.Toolchain;

namespace SbModKit.Tests.Toolchain;

public class GameProcessTests
{
    [Fact]
    public async Task Ve_o_programa_que_esta_aberto()
    {
        // No WSL, os processos que contam são os do Windows, e este sempre está aberto.
        var open = HostPath.IsWsl ? "svchost.exe" : Process.GetCurrentProcess().ProcessName + ".exe";

        Assert.True(await GameProcess.IsRunningAsync(open, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Nao_ve_o_que_esta_fechado() =>
        Assert.False(await GameProcess.IsRunningAsync("SbModKit-programa-que-nao-existe.exe", TestContext.Current.CancellationToken));

    /// <summary>Um .bat do usuário conta com a pasta de trabalho, como num atalho.</summary>
    [Fact(Timeout = 60000)]
    public async Task Abre_um_arquivo_na_pasta_dele()
    {
        using var folder = new TempDirectory(Path.GetTempPath(), "sbmodkit-abrir");
        var isWindows = OperatingSystem.IsWindows();
        var script = folder.Combine(isWindows ? "abrir.bat" : "abrir.sh");
        await File.WriteAllTextAsync(script, isWindows ? "@echo off\r\necho aqui> pronto.txt\r\n" : "#!/bin/sh\necho aqui > pronto.txt\n", TestContext.Current.CancellationToken);
        if (!isWindows) File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        GameProcess.Start(script);

        while (!File.Exists(folder.Combine("pronto.txt"))) await Task.Delay(20, TestContext.Current.CancellationToken);
        // Ele ainda pode estar com a pasta aberta, e o Windows não a apagaria.
        await Task.Delay(300, TestContext.Current.CancellationToken);
    }

    /// <summary>O arquivo existe, e o sistema não o abre: um .exe vazio no Windows; no Linux, um script de um interpretador que não há.</summary>
    [Fact(Timeout = 60000)]
    public async Task Um_arquivo_que_o_sistema_nao_abre_diz_qual_e_e_por_que()
    {
        using var folder = new TempDirectory(Path.GetTempPath(), "sbmodkit-abrir");
        var isWindows = OperatingSystem.IsWindows();
        var file = folder.Combine(isWindows ? "ruim.exe" : "ruim.sh");
        await File.WriteAllTextAsync(file, isWindows ? "" : "#!/sbmodkit/nao-existe\n", TestContext.Current.CancellationToken);
        if (!isWindows) File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        var error = Assert.Throws<ToolchainException>(() => GameProcess.Start(file));

        var cause = Assert.IsType<Win32Exception>(error.InnerException);
        Assert.Contains(file, error.Message);
        Assert.EndsWith(cause.Message, error.Message);
    }

    [Fact]
    public void Um_arquivo_que_nao_existe_diz_qual_e()
    {
        var file = Path.Combine(Path.GetTempPath(), "sbmodkit-nao-existe", "sb.bat");
        Assert.Contains(file, Assert.Throws<ToolchainException>(() => GameProcess.Start(file)).Message);
    }
}

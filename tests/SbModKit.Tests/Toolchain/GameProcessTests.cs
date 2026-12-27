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
}

using SbModKit.Toolchain;

namespace SbModKit.Tests.Toolchain;

public sealed class ToolProcessTests : IDisposable
{
    private readonly TempDirectory _directory = new(Path.GetTempPath(), "sbmodkit-processo");

    public void Dispose() => _directory.Dispose();

    [Fact]
    public async Task Falha_do_WSL_ao_abrir_o_programa_e_repetida()
    {
        var result = await RunAsync("[ $(wc -l < vezes) -ge 2 ] || { echo '<3>WSL (1 - ) ERROR: UtilAcceptVsock:273: accept4 failed 110' >&2; exit 1; }; echo pronto");

        Assert.Equal((0, "pronto"), (result.ExitCode, result.StdOut.Trim()));
        Assert.Equal(2, Runs);
    }

    [Fact]
    public async Task Erro_da_propria_ferramenta_nao_e_repetido()
    {
        var result = await RunAsync("echo 'arquivo invalido' >&2; exit 3");

        Assert.Equal(3, result.ExitCode);
        Assert.Equal(1, Runs);
        Assert.Contains("arquivo invalido", Assert.Throws<ToolchainException>(result.EnsureSuccess).Message);
    }

    private int Runs => File.ReadAllLines(_directory.Combine("vezes")).Length;

    private async Task<ToolResult> RunAsync(string script)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "O programa de mentira é um script de shell.");
        var path = _directory.Combine("ferramenta.sh");
        File.WriteAllText(path, $"cd \"$(dirname \"$0\")\"\necho x >> vezes\n{script}\n");
        return await ToolProcess.RunAsync("/bin/sh", [path], TestContext.Current.CancellationToken);
    }
}

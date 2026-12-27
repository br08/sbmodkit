using System.Diagnostics;
using SbModKit.Core;

namespace SbModKit.Toolchain;

/// <summary>Diz se um programa do Windows, como o jogo, está aberto.</summary>
public static class GameProcess
{
    private const string Extension = ".exe";

    /// <param name="executable">O nome do arquivo, com <c>.exe</c> e sem a pasta.</param>
    public static async Task<bool> IsRunningAsync(string executable, CancellationToken cancellation = default)
    {
        if (HostPath.IsWsl)
        {
            // O Linux não vê os processos do Windows. Sem nenhum com esse nome, a resposta é uma frase, no idioma do Windows.
            var result = await ToolProcess.RunAsync("tasklist.exe", ["/FI", $"IMAGENAME eq {executable}", "/NH", "/FO", "CSV"], cancellation);
            return result.EnsureSuccess().StdOut.Contains($"\"{executable}\"", StringComparison.OrdinalIgnoreCase);
        }
        var name = executable.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) ? executable[..^Extension.Length] : executable;
        var found = Process.GetProcessesByName(name);
        foreach (var process in found) process.Dispose();
        return found.Length > 0;
    }
}

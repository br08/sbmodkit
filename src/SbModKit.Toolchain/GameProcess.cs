using System.ComponentModel;
using System.Diagnostics;
using SbModKit.Core;

namespace SbModKit.Toolchain;

/// <summary>Abre o jogo e diz se ele está aberto.</summary>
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

    /// <summary>
    /// Abre um arquivo como se o usuário clicasse duas vezes nele: vale também para um <c>.bat</c>. A pasta de trabalho é a do
    /// arquivo, e o que ele abre continua aberto sem este programa.
    /// </summary>
    public static void Start(string file)
    {
        if (!File.Exists(file)) throw new ToolchainException(Tr($"Couldn't start the game: {file} doesn't exist. Choose another file at the bottom of the window."));
        try
        {
            using var _ = Process.Start(new ProcessStartInfo(file) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(file)! });
        }
        catch (Win32Exception e)
        {
            throw new ToolchainException(Tr($"Couldn't start the game with {file}: {e.Message}"), e);
        }
    }
}

using System.Diagnostics;
using System.Text;

namespace SbModKit.Toolchain;

public sealed record ToolResult(string Tool, int ExitCode, string StdOut, string StdErr)
{
    /// <summary>As últimas linhas das duas saídas, para mensagens de erro.</summary>
    public string Tail(int lines = 12)
    {
        var all = (StdOut + "\n" + StdErr).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return string.Join("\n", all.TakeLast(lines));
    }

    public ToolResult EnsureSuccess()
    {
        if (ExitCode != 0) throw new ToolchainException($"{Tool} terminou com código {ExitCode}:\n{Tail()}");
        return this;
    }
}

public static class ToolProcess
{
    /// <summary>
    /// Limite da linha de comando do Windows é 32767 caracteres. Quem monta listas longas de
    /// argumentos precisa quebrá-las em lotes abaixo disto.
    /// </summary>
    public const int SafeCommandLength = 24_000;

    private const int MaxAttempts = 3;

    public static async Task<ToolResult> RunAsync(string executable, IReadOnlyCollection<string> arguments, CancellationToken cancellation = default)
    {
        for (var attempt = 1; ; attempt++)
        {
            var result = await RunOnceAsync(executable, arguments, cancellation);
            if (attempt == MaxAttempts || !FailedToStart(result)) return result;
            await Task.Delay(TimeSpan.FromSeconds(attempt), cancellation);
        }
    }

    /// <summary>
    /// Com a máquina ocupada, o WSL às vezes desiste de esperar o Windows abrir o .exe. A ferramenta
    /// não chegou a rodar, então dá para tentar de novo.
    /// </summary>
    private static bool FailedToStart(ToolResult result) =>
        result.ExitCode != 0 && result.StdOut.Length == 0 && result.StdErr.Contains("UtilAcceptVsock", StringComparison.Ordinal);

    private static async Task<ToolResult> RunOnceAsync(string executable, IReadOnlyCollection<string> arguments, CancellationToken cancellation)
    {
        var info = new ProcessStartInfo(executable)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);

        var name = Path.GetFileNameWithoutExtension(executable);
        using var process = new Process { StartInfo = info };
        try
        {
            process.Start();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException)
        {
            throw new ToolchainException($"Não consegui executar {executable}: {e.Message}", e);
        }

        // As ferramentas leem o stdin herdado e consumiriam a entrada de quem nos chamou.
        process.StandardInput.Close();
        var stdout = process.StandardOutput.ReadToEndAsync(cancellation);
        var stderr = process.StandardError.ReadToEndAsync(cancellation);
        try
        {
            await process.WaitForExitAsync(cancellation);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }
        return new ToolResult(name, process.ExitCode, await stdout, await stderr);
    }
}

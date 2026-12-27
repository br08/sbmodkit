namespace SbModKit.Core;

/// <summary>
/// As ferramentas são executáveis do Windows, e a janela do programa também roda nele. No WSL, os caminhos têm outro
/// formato; aqui fica a tradução.
/// </summary>
public static class HostPath
{
    private static readonly string? Distro = Environment.GetEnvironmentVariable("WSL_DISTRO_NAME");

    public static bool IsWsl { get; } = OperatingSystem.IsLinux() && !string.IsNullOrEmpty(Distro);

    /// <summary>Caminho absoluto no formato que a ferramenta externa entende.</summary>
    public static string ForTool(string path)
    {
        var full = Path.GetFullPath(path);
        return IsWsl ? ToWindows(full, Distro!) : full;
    }

    /// <summary>
    /// O caminho como é guardado nos registros e nas configurações: sempre no formato do Windows, mesmo no WSL, porque a
    /// janela do programa e a linha de comando leem os mesmos arquivos. Um texto vazio ou relativo fica como está.
    /// </summary>
    public static string ForRecord(string path) => IsWsl && path.StartsWith('/') ? ToWindows(path, Distro!) : path;

    /// <summary>Um caminho guardado por <see cref="ForRecord"/>, no formato do sistema em que o programa está rodando.</summary>
    public static string FromRecord(string path) => FromUser(path);

    /// <summary><c>D:\Games</c> → <c>/mnt/d/Games</c>, para aceitar caminhos do Windows na linha de comando.</summary>
    public static string FromUser(string path) => IsWsl ? FromWindows(path, Distro!) : path;

    /// <summary>
    /// <c>/mnt/d/Games</c> → <c>D:\Games</c>; qualquer outro caminho do Linux vira
    /// <c>\\wsl.localhost\Distro\…</c>.
    /// </summary>
    public static string ToWindows(string fullPath, string distro)
    {
        if (fullPath.StartsWith("/mnt/", StringComparison.Ordinal)
            && fullPath.Length >= 6
            && char.IsAsciiLetter(fullPath[5])
            && (fullPath.Length == 6 || fullPath[6] == '/'))
        {
            var rest = fullPath.Length > 7 ? fullPath[7..].Replace('/', '\\') : "";
            return $"{char.ToUpperInvariant(fullPath[5])}:\\{rest}";
        }
        return $@"\\wsl.localhost\{distro}{fullPath.Replace('/', '\\')}";
    }

    /// <summary>O contrário de <see cref="ToWindows"/>. O que não é um caminho do Windows, ou é de outra distribuição, volta como veio.</summary>
    public static string FromWindows(string path, string distro)
    {
        if (path.Length >= 2 && path[1] == ':' && char.IsAsciiLetter(path[0])) return $"/mnt/{char.ToLowerInvariant(path[0])}{path[2..].Replace('\\', '/')}";
        foreach (var root in (string[])[$@"\\wsl.localhost\{distro}\", $@"\\wsl$\{distro}\"])
        {
            if (path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return path[(root.Length - 1)..].Replace('\\', '/');
        }
        return path;
    }
}

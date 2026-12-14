namespace SbModKit.Toolchain;

/// <summary>
/// As ferramentas são executáveis do Windows. No WSL elas rodam pela interoperabilidade, mas só
/// entendem caminhos do Windows; aqui fica a tradução.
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

    /// <summary><c>D:\Games</c> → <c>/mnt/d/Games</c>, para aceitar caminhos do Windows na linha de comando.</summary>
    public static string FromUser(string path)
    {
        if (IsWsl && path.Length >= 2 && path[1] == ':' && char.IsAsciiLetter(path[0]))
        {
            return $"/mnt/{char.ToLowerInvariant(path[0])}{path[2..].Replace('\\', '/')}";
        }
        return path;
    }
}

using System.Text.RegularExpressions;
using SbModKit.Core;

namespace SbModKit.Scanner;

/// <summary>Encontra a instalação do jogo.</summary>
public static partial class GameLocator
{
    private static readonly string[] RelativeLocations =
    [
        "Games/Stellar Blade",
        "Games/StellarBlade",
        "SteamLibrary/steamapps/common/StellarBlade",
        "Steam/steamapps/common/StellarBlade",
        "Program Files (x86)/Steam/steamapps/common/StellarBlade",
        "Program Files/Epic Games/StellarBlade",
    ];

    /// <summary>Primeira instalação válida entre o caminho informado e os locais conhecidos.</summary>
    public static GameLayout? Find(string? explicitPath = null)
    {
        if (!string.IsNullOrWhiteSpace(explicitPath))
        {
            var layout = new GameLayout(explicitPath);
            return layout.IsInstalled ? layout : null;
        }
        return Candidates().Select(p => new GameLayout(p)).FirstOrDefault(l => l.IsInstalled);
    }

    /// <summary>Pasta de downloads de mods em algum dos locais de costume; nulo se não houver.</summary>
    public static string? FindDownloads() => DriveRoots()
        .Select(root => Path.Combine(root, "Modding", "Stellar Blade", "Downloads"))
        .FirstOrDefault(Directory.Exists);

    private static IEnumerable<string> Candidates()
    {
        foreach (var root in DriveRoots())
        {
            foreach (var location in RelativeLocations) yield return Path.Combine(root, location.Replace('/', Path.DirectorySeparatorChar));
            foreach (var steam in (string[])["Steam", "Program Files (x86)/Steam"])
            {
                var library = Path.Combine(root, steam.Replace('/', Path.DirectorySeparatorChar), "steamapps", "libraryfolders.vdf");
                foreach (var path in SteamLibraries(library)) yield return Path.Combine(path, "steamapps", "common", "StellarBlade");
            }
        }
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        yield return Path.Combine(home, ".steam", "steam", "steamapps", "common", "StellarBlade");
        yield return Path.Combine(home, ".local", "share", "Steam", "steamapps", "common", "StellarBlade");
    }

    private static IEnumerable<string> DriveRoots()
    {
        if (OperatingSystem.IsWindows())
        {
            return DriveInfo.GetDrives().Where(d => d is { DriveType: DriveType.Fixed, IsReady: true }).Select(d => d.RootDirectory.FullName);
        }
        // No WSL, as unidades do Windows aparecem em /mnt/<letra>.
        return Directory.Exists("/mnt")
            ? Directory.EnumerateDirectories("/mnt").Where(d => Path.GetFileName(d).Length == 1).Order()
            : [];
    }

    private static IEnumerable<string> SteamLibraries(string vdf)
    {
        if (!File.Exists(vdf)) return [];
        return LibraryPathPattern().Matches(File.ReadAllText(vdf))
            .Select(m => Toolchain.HostPath.FromUser(m.Groups[1].Value.Replace(@"\\", @"\")));
    }

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"")]
    private static partial Regex LibraryPathPattern();
}

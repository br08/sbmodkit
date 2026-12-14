using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SbModKit.Core;
using SbModKit.Core.Domain;

namespace SbModKit.Scanner;

/// <summary>Mods que não são paks: UE4SS (Lua), plugins do CPS e DLLs que se passam por DLLs do Windows.</summary>
internal sealed class RuntimeModScanner(IFileHasher hasher)
{
    /// <summary>Mods que já vêm no pacote do UE4SS.</summary>
    private static readonly HashSet<string> BundledUe4ss = new(StringComparer.OrdinalIgnoreCase)
    {
        "ActorDumperMod", "BPML_GenericFunctions", "BPModLoaderMod", "CheatManagerEnablerMod", "ConsoleCommandsMod",
        "ConsoleEnablerMod", "EventViewerMod", "jsbLuaProfilerMod", "Keybinds", "KismetDebuggerMod", "LineTraceMod", "SplitScreenMod",
    };

    private static readonly string[] ProxyNames =
    [
        "dwmapi.dll", "winmm.dll", "version.dll", "dxgi.dll", "d3d11.dll", "d3d12.dll", "dinput8.dll", "dsound.dll",
        "winhttp.dll", "wininet.dll", "xinput1_3.dll", "xinput1_4.dll", "xinput9_1_0.dll",
    ];

    public async Task<(IReadOnlyList<ModPackage> Mods, IReadOnlyList<ScanWarning> Warnings)> ScanAsync(GameLayout game, CancellationToken cancellation)
    {
        var mods = new List<ModPackage>();
        var warnings = new List<ScanWarning>();
        var ue4ss = new[] { game.Ue4ssMods, Path.Combine(game.Binaries, "Mods") }.FirstOrDefault(d => Directory.Exists(d) && (File.Exists(Path.Combine(d, "mods.txt")) || File.Exists(Path.Combine(d, "mods.json"))));
        if (ue4ss is not null) mods.AddRange(await ScanUe4ssAsync(ue4ss, warnings, cancellation));
        if (Directory.Exists(game.CpsPlugins))
        {
            foreach (var file in Directory.EnumerateFiles(game.CpsPlugins, "*.cps").Order(StringComparer.OrdinalIgnoreCase))
            {
                mods.Add(await SingleFileAsync(file, ModKind.CpsPlugin, "CPS/", null, cancellation));
            }
        }
        foreach (var name in ProxyNames)
        {
            var file = Path.Combine(game.Binaries, name);
            if (File.Exists(file)) mods.Add(await SingleFileAsync(file, ModKind.DllProxy, "dll/", Loader(game, name), cancellation));
        }
        return (mods, warnings);
    }

    private static string? Loader(GameLayout game, string dll)
    {
        if (dll == "dwmapi.dll" && File.Exists(Path.Combine(game.Binaries, "ue4ss", "UE4SS.dll"))) return "carregador do UE4SS";
        if (dll == "winmm.dll" && File.Exists(Path.Combine(game.Binaries, "CPS", "CPS.dll"))) return "carregador do CPS";
        return null;
    }

    private async Task<ModPackage> SingleFileAsync(string file, ModKind kind, string prefix, string? detail, CancellationToken cancellation) => new()
    {
        Id = prefix + Path.GetFileNameWithoutExtension(file),
        Name = Path.GetFileName(file),
        Folder = Path.GetDirectoryName(file)!,
        Kind = kind,
        Files = [file],
        Fingerprint = await hasher.Sha256Async(file, cancellation),
        Detail = detail,
    };

    private static Task<ModPackage[]> ScanUe4ssAsync(string root, List<ScanWarning> warnings, CancellationToken cancellation)
    {
        var text = ReadModsTxt(Path.Combine(root, "mods.txt"));
        var json = ReadModsJson(Path.Combine(root, "mods.json"), warnings);
        var folders = Directory.EnumerateDirectories(root)
            // "shared" é biblioteca comum, não um mod.
            .Where(f => !Path.GetFileName(f).Equals("shared", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase);
        return Task.WhenAll(folders.Select(folder => Task.Run(() => DescribeAsync(folder), cancellation)));

        async Task<ModPackage> DescribeAsync(string folder)
        {
            var name = Path.GetFileName(folder);
            var forced = File.Exists(Path.Combine(folder, "enabled.txt"));
            bool? inText = text.TryGetValue(name, out var t) ? t : null;
            bool? inJson = json.TryGetValue(name, out var j) ? j : null;
            if (!forced && inText is not null && inJson is not null && inText != inJson)
            {
                lock (warnings) warnings.Add(new ScanWarning("ue4ss/" + name, $"mods.txt diz {(inText.Value ? "ligado" : "desligado")} e mods.json diz o contrário."));
            }
            var files = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase).ToList();
            return new ModPackage
            {
                Id = "ue4ss/" + name,
                Name = name,
                Folder = folder,
                Kind = ModKind.Ue4ssLua,
                Files = files,
                Fingerprint = await FingerprintAsync(folder, files, cancellation),
                Enabled = forced || (inText ?? inJson ?? false),
                EnabledSource = forced ? "enabled.txt" : inText is not null ? "mods.txt" : inJson is not null ? "mods.json" : "não está em mods.txt",
                Detail = BundledUe4ss.Contains(name) ? "vem com o UE4SS" : Directory.Exists(Path.Combine(folder, "dlls")) ? "mod em C++" : null,
            };
        }
    }

    internal static Dictionary<string, bool> ReadModsTxt(string path)
    {
        var result = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(path)) return result;
        foreach (var raw in File.ReadLines(path))
        {
            var line = raw.Split(';')[0];
            var separator = line.LastIndexOf(':');
            if (separator <= 0) continue;
            result[line[..separator].Trim()] = line[(separator + 1)..].Trim() == "1";
        }
        return result;
    }

    private static Dictionary<string, bool> ReadModsJson(string path, List<ScanWarning> warnings)
    {
        var result = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(path)) return result;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            foreach (var entry in document.RootElement.EnumerateArray())
            {
                if (entry.TryGetProperty("mod_name", out var name) && entry.TryGetProperty("mod_enabled", out var enabled))
                {
                    result[name.GetString() ?? ""] = enabled.ValueKind == JsonValueKind.True;
                }
            }
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            warnings.Add(new ScanWarning("ue4ss/mods.json", $"Não consegui ler: {e.Message}"));
        }
        return result;
    }

    private static async Task<string> FingerprintAsync(string folder, IReadOnlyList<string> files, CancellationToken cancellation)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var file in files)
        {
            hash.AppendData(Encoding.UTF8.GetBytes(Path.GetRelativePath(folder, file).Replace('\\', '/') + "\n"));
            hash.AppendData(await File.ReadAllBytesAsync(file, cancellation));
        }
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }
}

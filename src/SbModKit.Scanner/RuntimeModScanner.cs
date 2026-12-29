using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SbModKit.Core;
using SbModKit.Core.Domain;

namespace SbModKit.Scanner;

/// <summary>Mods que não são paks: UE4SS (Lua), plugins do CPS e DLLs que se passam por DLLs do Windows.</summary>
/// <param name="archives">Os arquivos baixados, para saber de qual veio cada mod.</param>
internal sealed class RuntimeModScanner(IFileHasher hasher, Task<ArchiveCatalog> archives)
{
    /// <summary>Mods que já vêm no pacote do UE4SS.</summary>
    private static readonly HashSet<string> BundledUe4ss = new(StringComparer.OrdinalIgnoreCase)
    {
        "ActorDumperMod", "BPML_GenericFunctions", "BPModLoaderMod", "CheatManagerEnablerMod", "ConsoleCommandsMod",
        "ConsoleEnablerMod", "EventViewerMod", "jsbLuaProfilerMod", "Keybinds", "KismetDebuggerMod", "LineTraceMod", "SplitScreenMod",
    };

    /// <summary>DLLs do Windows que o jogo carrega da pasta dele, se houver uma com o mesmo nome ali.</summary>
    public static IReadOnlyList<string> ProxyNames { get; } =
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
            if (File.Exists(file)) mods.Add(await SingleFileAsync(file, ModKind.DllProxy, "dll/", LoaderOf(name, f => File.Exists(Path.Combine(game.Binaries, f))), cancellation));
        }
        return (mods, warnings);
    }

    /// <summary>O que a DLL carrega, se for a de um dos carregadores conhecidos.</summary>
    /// <param name="exists">Diz se há um arquivo, pelo caminho a partir da pasta da DLL.</param>
    public static Message? LoaderOf(string dll, Func<string, bool> exists) => dll.ToLowerInvariant() switch
    {
        "dwmapi.dll" when exists("ue4ss/UE4SS.dll") => Message.Of("the UE4SS loader"),
        "winmm.dll" when exists("CPS/CPS.dll") => Message.Of("the CPS loader"),
        _ => null,
    };

    /// <summary>De onde vem um mod do UE4SS, ou do que ele é feito; nulo se é um script comum.</summary>
    public static Message? DescribeUe4ss(string name, bool hasDlls) => BundledUe4ss.Contains(name) ? Message.Of("comes with UE4SS") : hasDlls ? Message.Of("C++ mod") : null;

    private async Task<ModPackage> SingleFileAsync(string file, ModKind kind, string prefix, Message? detail, CancellationToken cancellation) => new()
    {
        Id = prefix + Path.GetFileNameWithoutExtension(file),
        Name = Path.GetFileName(file),
        Folder = Path.GetDirectoryName(file)!,
        Kind = kind,
        Files = [file],
        Fingerprint = await hasher.Sha256Async(file, cancellation),
        Detail = detail,
        Archive = (await archives).MatchContent(new FileInfo(file)),
    };

    private Task<ModPackage[]> ScanUe4ssAsync(string root, List<ScanWarning> warnings, CancellationToken cancellation)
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
                lock (warnings) warnings.Add(new ScanWarning("ue4ss/" + name, inText.Value ? Message.Of("mods.txt says on, and mods.json says the opposite.") : Message.Of("mods.txt says off, and mods.json says the opposite.")));
            }
            var files = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase).ToList();
            var relative = files.Select(f => (Path.GetRelativePath(folder, f), f)).ToList();
            return new ModPackage
            {
                Id = "ue4ss/" + name,
                Name = name,
                Folder = folder,
                Kind = ModKind.Ue4ssLua,
                Files = files,
                Fingerprint = await FingerprintAsync(relative, cancellation),
                Config = await ScriptConfigReader.ReadAsync(relative, cancellation),
                Enabled = forced || (inText ?? inJson ?? false),
                EnabledSource = forced ? Message.Raw("enabled.txt") : inText is not null ? Message.Raw("mods.txt") : inJson is not null ? Message.Raw("mods.json") : Message.Of("not in mods.txt"),
                Detail = DescribeUe4ss(name, Directory.Exists(Path.Combine(folder, "dlls"))),
                IsPartOfLoader = BundledUe4ss.Contains(name),
                Archive = await ArchiveOfAsync(name, files),
            };
        }

        // Os que vêm com o UE4SS são partes dele, e o nome de cada um diz mais que o da página. Dos outros, vale o maior
        // arquivo: os pequenos, como o enabled.txt, são iguais em muitos mods.
        async Task<SourceArchive?> ArchiveOfAsync(string name, IReadOnlyList<string> files) =>
            BundledUe4ss.Contains(name) || files.Select(f => new FileInfo(f)).MaxBy(f => f.Length) is not { } largest ? null : (await archives).MatchContent(largest);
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
            warnings.Add(new ScanWarning("ue4ss/mods.json", Message.Of($"Couldn't read it: {e.Message}")));
        }
        return result;
    }

    /// <summary>A mesma para o mod instalado e para o que está num download: depende só dos caminhos e do conteúdo.</summary>
    /// <param name="files">Cada arquivo do mod: o caminho a partir da pasta dele e onde ler o conteúdo.</param>
    public static async Task<string> FingerprintAsync(IEnumerable<(string Path, string File)> files, CancellationToken cancellation)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var (path, file) in files.Select(f => (Path: f.Path.Replace('\\', '/'), f.File)).OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase))
        {
            hash.AppendData(Encoding.UTF8.GetBytes(path + "\n"));
            hash.AppendData(await File.ReadAllBytesAsync(file, cancellation));
        }
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }
}

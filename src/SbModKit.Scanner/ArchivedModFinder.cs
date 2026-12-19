using System.Text.RegularExpressions;
using SbModKit.Core;
using SbModKit.Core.Domain;

namespace SbModKit.Scanner;

/// <summary>Um mod achado num download só pelos nomes e pelas pastas, antes de alguém ler o conteúdo.</summary>
/// <param name="Id">O caminho dele dentro do arquivo, sem extensão.</param>
/// <param name="Folder">A pasta dele, com a barra no fim; vazia se ele está na raiz.</param>
internal sealed record FoundMod(string Id, string Name, ModKind Kind, string Folder, IReadOnlyList<ArchivedFile> Files, string? Detail = null);

/// <summary>
/// Separa os arquivos de um download em mods, pelos mesmos sinais que valem na instalação: o trio em pak, o script do
/// UE4SS, o plugin do CPS e a DLL que se passa por uma do Windows.
/// </summary>
internal static partial class ArchivedModFinder
{
    /// <summary>Configurações da Unreal, que ficam na pasta do usuário, e não na do jogo.</summary>
    private static readonly string[] EngineSettings = ["Engine.ini", "Game.ini", "GameUserSettings.ini", "Input.ini", "Scalability.ini", "DeviceProfiles.ini"];

    private static readonly string[] Documents = [".txt", ".md", ".pdf", ".rtf", ".doc", ".docx", ".html", ".url", ".png", ".jpg", ".jpeg", ".webp", ".gif", ".bmp"];

    /// <param name="title">O nome do download, para um script que está na raiz, sem uma pasta com o nome dele.</param>
    public static IReadOnlyList<FoundMod> Find(IReadOnlyList<ArchivedFile> files, string title)
    {
        var mods = new List<FoundMod>();
        foreach (var trio in files.Where(f => PakModScanner.IsPakFile(f.Name)).GroupBy(f => StemOf(f.Path), StringComparer.OrdinalIgnoreCase))
        {
            // Se há o arquivo e uma cópia desativada dele, vale o ligado.
            var parts = trio.OrderBy(f => GameLayout.IsDisabledName(f.Name)).DistinctBy(f => Path.GetExtension(GameLayout.ActiveName(f.Name)).ToLowerInvariant()).ToList();
            var kind = ("/" + trio.Key).Contains("/LogicMods/", StringComparison.OrdinalIgnoreCase) ? ModKind.LogicMod
                : parts.All(f => IsExtension(GameLayout.ActiveName(f.Name), ".pak")) ? ModKind.LegacyPak : ModKind.Zen;
            mods.Add(new FoundMod(trio.Key, NameOf(trio.Key), kind, FolderOf(trio.Key), parts));
        }

        var rest = files.Where(f => !PakModScanner.IsPakFile(f.Name)).ToList();
        var programs = files.Where(f => IsExtension(f.Name, ".exe")).Select(f => FolderOf(f.Path)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var scripts = rest.Select(f => Ue4ssMarker().Match(f.Path)).Where(m => m.Success).Select(m => m.Groups["folder"].Value).Distinct(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in scripts.OrderBy(f => f.Length))
        {
            // As pastas mais curtas vêm antes: uma que está dentro de outra faz parte do mesmo mod.
            if (mods.Any(m => m.Kind == ModKind.Ue4ssLua && folder.StartsWith(m.Folder, StringComparison.OrdinalIgnoreCase))) continue;
            if (programs.Any(p => IsPartOfProgram(folder, p))) continue;
            var own = Take(f => f.Path.StartsWith(folder, StringComparison.OrdinalIgnoreCase));
            var id = folder.Length == 0 ? title : folder.TrimEnd('/');
            var hasDlls = own.Any(f => f.Path.StartsWith(folder + "dlls/", StringComparison.OrdinalIgnoreCase));
            mods.Add(new FoundMod(id, NameOf(id), ModKind.Ue4ssLua, folder, own, RuntimeModScanner.DescribeUe4ss(NameOf(id), hasDlls)));
        }
        foreach (var plugin in Take(f => IsExtension(f.Name, ".cps"))) mods.Add(Single(plugin, ModKind.CpsPlugin));
        // Um programa também pode trazer a cópia dele de uma dessas DLLs.
        foreach (var dll in Take(f => RuntimeModScanner.ProxyNames.Contains(f.Name, StringComparer.OrdinalIgnoreCase) && !programs.Contains(FolderOf(f.Path))))
        {
            mods.Add(Single(dll, ModKind.DllProxy) with
            {
                Detail = RuntimeModScanner.LoaderOf(dll.Name, path => files.Any(f => f.Path.Equals(FolderOf(dll.Path) + path, StringComparison.OrdinalIgnoreCase))),
            });
        }
        return [.. mods.OrderBy(m => m.Kind).ThenBy(m => m.Id, StringComparer.OrdinalIgnoreCase)];

        List<ArchivedFile> Take(Predicate<ArchivedFile> where)
        {
            var taken = rest.FindAll(where);
            rest.RemoveAll(where);
            return taken;
        }
    }

    /// <summary>O que é um download em que não há nenhum mod, para completar "Não traz nenhum mod: …".</summary>
    public static string DescribeOther(IReadOnlyList<ArchivedFile> files)
    {
        if (files.Count == 0) return "não há nenhum arquivo dentro.";
        // O programa principal costuma estar na raiz; os que ele usa, nas subpastas.
        if (files.Where(f => IsExtension(f.Name, ".exe")).MinBy(f => f.Path.Count(c => c == '/')) is { } program) return $"é um programa ({program.Name}).";
        if (files.FirstOrDefault(f => f.IsArchive) is { } inner) return $"só há outro arquivo compactado dentro ({inner.Name}). Extraia-o para a pasta de downloads para ver o que há nele.";
        if (files.FirstOrDefault(f => EngineSettings.Contains(f.Name, StringComparer.OrdinalIgnoreCase)) is { } settings) return $"são configurações do jogo ({settings.Name}), que o programa não gerencia.";
        if (files.Any(f => GamePath.IsAssetFile(f.Name))) return "são assets soltos, que o jogo só lê dentro de um pak.";
        if (files.All(f => Documents.Contains(Path.GetExtension(f.Name), StringComparer.OrdinalIgnoreCase)))
        {
            return files.Count == 1 ? $"só há um arquivo de texto ou imagem ({files[0].Name})." : "só há textos e imagens.";
        }
        var types = files.GroupBy(f => Path.GetExtension(f.Name).ToLowerInvariant()).Where(g => g.Key.Length > 1).OrderByDescending(g => g.Count()).Take(3).Select(g => g.Key);
        return $"não reconheci nenhum nos {files.Count} arquivos dele ({string.Join(", ", types)}).";
    }

    /// <summary>
    /// Um script escondido nas subpastas de um programa é parte dele, como os que o StellarTool põe nos pacotes que gera. Um
    /// ao lado do programa, ou numa pasta Mods, é para instalar.
    /// </summary>
    private static bool IsPartOfProgram(string folder, string program)
    {
        if (!folder.StartsWith(program, StringComparison.OrdinalIgnoreCase)) return false;
        var levels = folder[program.Length..].Split('/', StringSplitOptions.RemoveEmptyEntries);
        return levels.Length > 1 && !levels[^2].Equals("Mods", StringComparison.OrdinalIgnoreCase);
    }

    private static FoundMod Single(ArchivedFile file, ModKind kind) => new(file.Path[..^Path.GetExtension(file.Name).Length], file.Name, kind, FolderOf(file.Path), [file]);

    private static bool IsExtension(string name, string extension) => name.EndsWith(extension, StringComparison.OrdinalIgnoreCase);

    private static string StemOf(string path)
    {
        var active = GameLayout.ActiveName(path);
        return active[..^Path.GetExtension(active).Length];
    }

    private static string NameOf(string id) => id[(id.LastIndexOf('/') + 1)..];

    private static string FolderOf(string path) => path[..(path.LastIndexOf('/') + 1)];

    /// <summary>O que só um mod do UE4SS tem: o script ou a DLL de entrada, ou o arquivo que o liga.</summary>
    [GeneratedRegex(@"^(?<folder>(?:.+/)?)(?:scripts/main\.lua|dlls/main\.dll|enabled\.txt)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Ue4ssMarker();
}

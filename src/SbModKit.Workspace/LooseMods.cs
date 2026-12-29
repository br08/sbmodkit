using System.Security.Cryptography;
using System.Text;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Scanner;
using SbModKit.Toolchain;

namespace SbModKit.Workspace;

/// <summary>Mods que não estão instalados: um arquivo baixado (zip, 7z ou rar) ou um trio em qualquer outra pasta. Só lê o original.</summary>
internal sealed class LooseMods(GameScanner scanner, DownloadScanner downloads, IFileHasher hasher, string storeDirectory)
{
    /// <param name="path">
    /// Um arquivo baixado, um arquivo do trio ou a pasta em que ele está. Se o arquivo baixado traz mais de um mod, o nome
    /// do que se quer vem no fim: <c>Cabelos.zip/Azul_P</c>.
    /// </param>
    public async Task<ModPackage> OpenAsync(string path, CancellationToken cancellation)
    {
        if (Directory.Exists(path)) return Single(path, await ScanAsync(path, cancellation));
        if (SplitPath(path) is var (archive, wanted)) return await OpenArchivedAsync(archive, wanted, cancellation);
        if (Path.GetExtension(path).ToLowerInvariant() is not (".utoc" or ".ucas" or ".pak"))
        {
            throw new WorkspaceException(Tr($"\"{path}\" can't be opened. Give a zip, 7z or rar file, one of the mod's files (.utoc, .ucas, .pak), or its folder."));
        }
        var name = Path.GetFileNameWithoutExtension(path);
        return Single(path, [.. (await ScanAsync(Path.GetDirectoryName(path)!, cancellation)).Where(m => m.Id.Equals(name, StringComparison.OrdinalIgnoreCase))]);
    }

    /// <summary>Separa o arquivo baixado do mod pedido; nulo se o caminho não passa por um zip, 7z ou rar que exista.</summary>
    public static (string Archive, string? Mod)? SplitPath(string path)
    {
        for (var at = path; !string.IsNullOrEmpty(at); at = Path.GetDirectoryName(at))
        {
            if (GameLayout.IsArchive(at) && File.Exists(at)) return (at, at.Length == path.Length ? null : path[(at.Length + 1)..].Replace('\\', '/'));
        }
        return null;
    }

    /// <summary>Extrai para o cache um mod de um arquivo baixado, e só ele.</summary>
    /// <param name="wanted">O ID ou o nome do mod; nulo se o arquivo só traz um.</param>
    public async Task<ModPackage> OpenArchivedAsync(string archive, string? wanted, CancellationToken cancellation)
    {
        var download = await downloads.InspectAsync(new FileInfo(archive), cancellation);
        var mod = Choose(download, wanted);
        var key = (await hasher.Sha256Async(archive, cancellation))[..16];
        if (download.Mods.Count(IsPak) > 1) key += "-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(mod.Id)))[..8];
        var opened = Single(archive, await ScanAsync(await ExtractAsync(archive, mod, Path.Combine(storeDirectory, key), cancellation), cancellation));
        // Quem compactou um mod desativado guardou os arquivos com o final que os desativa.
        if (opened.Files.Any(GameLayout.IsDisabledName)) opened = await OpenDisabledAsync(opened, cancellation);
        return opened with { Id = mod.Id, Kind = mod.Kind, Archive = mod.Archive, IsOnlyOfName = mod.IsOnlyOfName };
    }

    /// <summary>
    /// Um mod desativado tem o nome dos arquivos alterado, e as ferramentas não os abrem assim. Aqui ele ganha
    /// uma cópia no cache com os nomes de sempre.
    /// </summary>
    public async Task<ModPackage> OpenDisabledAsync(ModPackage mod, CancellationToken cancellation)
    {
        var target = Path.Combine(storeDirectory, mod.Fingerprint[..16]);
        Directory.CreateDirectory(target);
        foreach (var file in mod.Files)
        {
            var copy = Path.Combine(target, GameLayout.ActiveName(Path.GetFileName(file)));
            if (!File.Exists(copy) || new FileInfo(copy).Length != new FileInfo(file).Length) File.Copy(file, copy, overwrite: true);
        }
        var opened = Single(target, await ScanAsync(target, cancellation));
        return mod with { Folder = opened.Folder, Files = opened.Files, Assets = opened.Assets };
    }

    private async Task<IReadOnlyList<ModPackage>> ScanAsync(string folder, CancellationToken cancellation) =>
        [.. (await scanner.ScanFolderAsync(folder, cancellation)).Select(m => m with { Enabled = false, EnabledSource = ModPackage.NotInstalled })];

    private static ModPackage Single(string path, IReadOnlyList<ModPackage> found) => found.Count switch
    {
        1 => found[0],
        0 => throw new WorkspaceException(Tr($"Couldn't find any mod in \"{path}\".")),
        _ => throw new WorkspaceException(Tr($"There's more than one mod in \"{path}\". Give the .utoc of the one you want:\n") + Names(found)),
    };

    private static ModPackage Choose(Download download, string? wanted)
    {
        if (download.Problem is { } problem) throw new WorkspaceException(Tr($"Couldn't read \"{download.File}\": {problem}"));
        var mods = download.Mods.Where(IsPak).ToList();
        if (mods.Count == 0)
        {
            throw new WorkspaceException(Tr($"Couldn't find any pak mod in \"{download.File}\": ") + (download.Note ?? Tr($"there's only {string.Join(", ", download.Mods.Select(m => m.Name))}, and what those mods do can't be compared.")));
        }
        var found = wanted is null ? mods : Inventory.Find(mods, wanted);
        return found.Count switch
        {
            1 => found[0],
            0 => throw new WorkspaceException(Tr($"There's no mod \"{wanted}\" in \"{download.File}\". These are the ones in it:\n") + Names(mods)),
            _ => throw new WorkspaceException(Tr($"There's more than one mod in \"{download.File}\". In the window, choose one on the Downloads screen. On the command line, put its name at the end of the path, as in \"{Path.GetFileName(download.File)}/{found[0].Name}\":\n") + Names(found)),
        };
    }

    private static bool IsPak(ModPackage mod) => mod.IsMergeable || mod.Kind == ModKind.LogicMod;

    private static string Names(IEnumerable<ModPackage> mods) => string.Join('\n', mods.Select(m => "  " + m.Id));

    private async Task<string> ExtractAsync(string archive, ModPackage mod, string target, CancellationToken cancellation)
    {
        if (Directory.Exists(target)) return target;
        using var staging = new TempDirectory(storeDirectory, "extraindo");
        await Task.Run(() => ModArchive.Extract(archive, staging.Path, f => mod.Files.Contains(f.Path, StringComparer.Ordinal), cancellation), cancellation);
        try
        {
            Directory.Move(staging.Path, target);
        }
        catch (IOException) when (Directory.Exists(target))
        {
            // Outra execução extraiu o mesmo mod enquanto isso.
        }
        return target;
    }
}

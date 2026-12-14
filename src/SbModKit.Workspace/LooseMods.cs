using System.IO.Compression;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Scanner;
using SbModKit.Toolchain;

namespace SbModKit.Workspace;

/// <summary>Mods que não estão instalados: um zip baixado ou um trio em qualquer outra pasta. Só lê o original.</summary>
internal sealed class LooseMods(GameScanner scanner, IFileHasher hasher, string storeDirectory)
{
    private static readonly string[] ContainerExtensions = [".utoc", ".ucas", ".pak"];

    /// <param name="path">Um zip, um arquivo do trio ou a pasta em que ele está.</param>
    public async Task<ModPackage> OpenAsync(string path, CancellationToken cancellation)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        if (Directory.Exists(path)) return Single(path, await ScanAsync(path, cancellation));
        if (extension == ".zip")
        {
            var mod = Single(path, await ScanAsync(await ExtractAsync(path, cancellation), cancellation));
            return mod with { Archive = ArchiveCatalog.Describe(Path.GetFileName(path)) };
        }
        if (!ContainerExtensions.Contains(extension))
        {
            throw new WorkspaceException($"Não sei abrir \"{path}\". Informe um .zip, um dos arquivos do mod (.utoc, .ucas, .pak) ou a pasta dele.");
        }
        var name = Path.GetFileNameWithoutExtension(path);
        return Single(path, [.. (await ScanAsync(Path.GetDirectoryName(path)!, cancellation)).Where(m => m.Id.Equals(name, StringComparison.OrdinalIgnoreCase))]);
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
        [.. (await scanner.ScanFolderAsync(folder, cancellation)).Select(m => m with { Enabled = false, EnabledSource = "fora da instalação" })];

    private static ModPackage Single(string path, IReadOnlyList<ModPackage> found) => found.Count switch
    {
        1 => found[0],
        0 => throw new WorkspaceException($"Não achei nenhum mod em \"{path}\"."),
        _ => throw new WorkspaceException($"Há mais de um mod em \"{path}\". Extraia o que você quer e informe o .utoc dele:\n" + string.Join('\n', found.Select(m => "  " + m.Id))),
    };

    private async Task<string> ExtractAsync(string zip, CancellationToken cancellation)
    {
        var target = Path.Combine(storeDirectory, (await hasher.Sha256Async(zip, cancellation))[..16]);
        if (Directory.Exists(target)) return target;

        using var staging = new TempDirectory(storeDirectory, "extraindo");
        await using var archive = await ZipFile.OpenReadAsync(zip, cancellation);
        foreach (var entry in archive.Entries.Where(e => ContainerExtensions.Contains(Path.GetExtension(e.Name), StringComparer.OrdinalIgnoreCase)))
        {
            var file = Path.GetFullPath(staging.Combine(entry.FullName));
            // Um zip pode trazer caminhos com "..", que sairiam da pasta.
            if (!file.StartsWith(staging.Path + Path.DirectorySeparatorChar, StringComparison.Ordinal)) throw new WorkspaceException($"\"{zip}\" tem um caminho suspeito: {entry.FullName}.");
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await entry.ExtractToFileAsync(file, cancellation);
        }
        try
        {
            Directory.Move(staging.Path, target);
        }
        catch (IOException) when (Directory.Exists(target))
        {
            // Outra execução extraiu o mesmo zip enquanto isso.
        }
        return target;
    }
}

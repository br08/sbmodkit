using SbModKit.Core;

namespace SbModKit.Toolchain;

/// <summary>
/// Assets vanilla do jogo instalado, extraídos sob demanda para uma pasta local. A pasta é
/// específica de um build; nada aqui é distribuído (§4.2, regra 6).
/// </summary>
public sealed class VanillaPaks(Retoc retoc, string paksDirectory, string storeDirectory, Func<CancellationToken, Task<IPackageIndex>>? indexSource = null)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IPackageIndex? _index;

    public string PaksDirectory { get; } = paksDirectory;

    /// <summary>Raiz da árvore legacy: <c>…/SB/Content/…</c> fica logo abaixo.</summary>
    public string LegacyRoot { get; } = Path.Combine(storeDirectory, "legacy");

    public string StoreDirectory { get; } = storeDirectory;

    public string GlobalUtoc => Path.Combine(PaksDirectory, "global.utoc");

    /// <summary>
    /// Índice de todos os pacotes do vanilla. O retoc não desce em subpastas, então <c>~mods</c> e
    /// <c>LogicMods</c> ficam de fora mesmo estando dentro de <c>Paks</c>.
    /// </summary>
    public async Task<IPackageIndex> GetIndexAsync(CancellationToken cancellation = default)
    {
        if (_index is not null) return _index;
        await _gate.WaitAsync(cancellation);
        try
        {
            return _index ??= indexSource is not null
                ? await indexSource(cancellation)
                : new PackageIndex(await retoc.ListAsync(PaksDirectory, includeImports: true, cancellation));
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Caminho local do asset vanilla; nulo se o vanilla não tem esse asset.</summary>
    public async Task<string?> GetAsync(string gamePath, CancellationToken cancellation = default)
    {
        var missing = await EnsureAsync([gamePath], cancellation);
        if (missing.Count > 0) return null;
        var index = await GetIndexAsync(cancellation);
        return LocalPath(index.FilePathOf(gamePath)!);
    }

    /// <summary>Como <see cref="GetAsync"/>, para um asset que precisa existir.</summary>
    internal async Task<string> RequireAsync(string gamePath, CancellationToken cancellation) =>
        await GetAsync(gamePath, cancellation) ?? throw new ToolchainException(Tr($"The vanilla game doesn't have {gamePath}."));

    /// <summary>Extrai os assets que ainda não estão na pasta local e devolve os que o vanilla não tem.</summary>
    public async Task<IReadOnlyList<string>> EnsureAsync(IEnumerable<string> gamePaths, CancellationToken cancellation = default)
    {
        var index = await GetIndexAsync(cancellation);
        var unknown = new List<string>();
        var files = new List<string>();
        foreach (var gamePath in gamePaths.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (index.FilePathOf(gamePath) is { } file) files.Add(file);
            else unknown.Add(gamePath);
        }
        await EnsureFilesAsync(files, cancellation);
        return unknown;
    }

    internal async Task EnsureFilesAsync(IReadOnlyCollection<string> files, CancellationToken cancellation)
    {
        await _gate.WaitAsync(cancellation);
        try
        {
            var pending = files.Where(f => !File.Exists(LocalPath(f))).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (pending.Count == 0) return;

            // Extrai à parte e só depois move: uma extração interrompida não deixa asset pela metade no cache.
            using var staging = new TempDirectory(StoreDirectory, "extraindo");
            var result = await retoc.ToLegacyAsync(PaksDirectory, staging.Path, pending, cancellation);
            foreach (var source in Directory.EnumerateFiles(staging.Path, "*", SearchOption.AllDirectories)
                         // O .uasset vai por último, porque é ele que marca o asset como presente.
                         .OrderBy(f => f.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase)))
            {
                var target = Path.Combine(LegacyRoot, Path.GetRelativePath(staging.Path, source));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Move(source, target, overwrite: true);
            }

            var absent = pending.Where(f => !File.Exists(LocalPath(f))).ToList();
            if (absent.Count > 0)
            {
                throw new ToolchainException(
                    Tr($"retoc didn't extract {absent.Count} asset(s) from the vanilla game, for example {absent[0]}.") +
                    (result.Errors.Count > 0 ? "\n" + string.Join("\n", result.Errors.Take(5)) : ""));
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public string LocalPath(string filePath) => Path.Combine(LegacyRoot, filePath.Replace('/', Path.DirectorySeparatorChar));
}

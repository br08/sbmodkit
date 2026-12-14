using SbModKit.Core;

namespace SbModKit.Toolchain;

/// <summary>Índice ID de pacote ↔ caminho do vanilla. O jogo só guarda IDs nos imports Zen.</summary>
public interface IPackageIndex
{
    /// <summary>Caminho de arquivo (<c>SB/Content/…/X.uasset</c>) do pacote, ou nulo se o vanilla não o tem.</summary>
    string? FilePathOf(ulong packageId);

    /// <summary>Caminho de arquivo com a grafia exata do vanilla, a partir do caminho de jogo.</summary>
    string? FilePathOf(string gamePath);

    int Count { get; }
}

public sealed class PackageIndex : IPackageIndex
{
    private readonly Dictionary<ulong, string> _byId;
    private readonly Dictionary<string, string> _byGamePath;

    public PackageIndex(IEnumerable<ContainerChunk> chunks)
    {
        _byId = [];
        _byGamePath = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var chunk in chunks)
        {
            if (!chunk.IsPackage || chunk.FilePath is null) continue;
            _byId.TryAdd(chunk.PackageId!.Value, chunk.FilePath);
            _byGamePath.TryAdd(GamePath.FromFilePath(chunk.FilePath), chunk.FilePath);
        }
    }

    public int Count => _byId.Count;

    public string? FilePathOf(ulong packageId) => _byId.GetValueOrDefault(packageId);

    public string? FilePathOf(string gamePath) => _byGamePath.GetValueOrDefault(gamePath);
}

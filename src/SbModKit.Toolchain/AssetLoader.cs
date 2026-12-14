using System.Collections.Concurrent;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.UnrealTypes;
using UAssetAPI.Unversioned;

namespace SbModKit.Toolchain;

/// <summary>Um asset legacy carregado pelo UAssetAPI.</summary>
/// <param name="UnreadableExports">
/// Exports que o UAssetAPI não soube interpretar. Ele os devolve calado como bytes crus; numa
/// tabela, isso pareceria "todas as linhas foram removidas".
/// </param>
/// <param name="UnresolvedImports">Índices (base 0) de imports cujo nome real o retoc não descobriu.</param>
public sealed record LoadedAsset(
    string Path,
    UAsset Asset,
    IReadOnlyList<string> UnreadableExports,
    IReadOnlySet<int> UnresolvedImports);

/// <summary>Lê e grava assets legacy da UE 4.26 com os mappings do jogo.</summary>
public sealed class AssetLoader
{
    // Nomes que o retoc inventa quando não acha o pacote importado.
    private const string UnknownPackage = "/Engine/UnknownPackage";
    private const string UnknownExport = "UnknownExport";

    private readonly Usmap _mappings;

    public AssetLoader(string usmapPath)
    {
        if (!File.Exists(usmapPath)) throw new ToolchainException($"Não encontrei o usmap {usmapPath}.");
        _mappings = new Usmap(usmapPath);
        if (_mappings.Schemas.Count == 0) throw new ToolchainException($"O usmap {usmapPath} não tem nenhum schema.");
    }

    public AssetLoader(Usmap mappings) => _mappings = mappings;

    public int SchemaCount => _mappings.Schemas.Count;

    public LoadedAsset Load(string uassetPath)
    {
        if (!File.Exists(uassetPath)) throw new FileNotFoundException($"Asset não encontrado: {uassetPath}", uassetPath);

        // Ao ler um Blueprint, o UAssetAPI registra o schema dele no usmap recebido. Cada asset ganha
        // a própria cópia, senão a versão do mod mudaria o jeito de gravar a do vanilla.
        // Dependências em disco também ficam de fora: o resultado dependeria de que outros arquivos
        // por acaso já foram extraídos para a mesma pasta.
        var isolated = Isolate(_mappings);
        var asset = new UAsset(uassetPath, EngineVersion.VER_UE4_26, isolated, CustomSerializationFlags.SkipPreloadDependencyLoading);
        if (!asset.Exports.Any(e => e is StructExport or EnumExport)) asset.Mappings = _mappings;

        var unreadable = asset.Exports.OfType<RawExport>().Select(e => e.ObjectName.ToString()).ToList();
        var unresolved = new HashSet<int>();
        for (var i = 0; i < asset.Imports.Count; i++)
        {
            if (IsUnresolved(asset, asset.Imports[i])) unresolved.Add(i);
        }
        return new LoadedAsset(uassetPath, asset, unreadable, unresolved);
    }

    /// <summary>
    /// Grava o asset e confere que os arquivos existem. FNames fora do NameMap fazem o UAssetAPI
    /// lançar exceção (o UAssetGUI terminava sem erro e sem gravar nada).
    /// </summary>
    public void Save(UAsset asset, string uassetPath)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(uassetPath))!;
        Directory.CreateDirectory(directory);
        var uexpPath = Path.ChangeExtension(uassetPath, ".uexp");
        File.Delete(uassetPath);
        File.Delete(uexpPath);

        asset.Write(uassetPath);

        foreach (var file in (string[])[uassetPath, uexpPath])
        {
            if (!File.Exists(file) || new FileInfo(file).Length == 0) throw new ToolchainException($"O asset foi salvo sem erro, mas {file} não existe ou está vazio.");
        }
    }

    /// <summary>Carrega, grava sem mudar nada e compara os bytes (§4.2, regra 3).</summary>
    public bool RoundTripsExactly(string uassetPath)
    {
        var loaded = Load(uassetPath);
        loaded.Asset.Write(out var uasset, out var uexp);
        using (uasset)
        using (uexp)
        {
            return SameBytes(uasset, uassetPath) && SameBytes(uexp, Path.ChangeExtension(uassetPath, ".uexp"));
        }
    }

    private static bool SameBytes(MemoryStream? written, string path)
    {
        if (written is null) return !File.Exists(path);
        return written.ToArray().AsSpan().SequenceEqual(File.ReadAllBytes(path));
    }

    private static bool IsUnresolved(UAsset asset, Import import)
    {
        for (var current = import; current is not null;)
        {
            var name = current.ObjectName.ToString();
            if (name.StartsWith(UnknownPackage, StringComparison.Ordinal) || name.StartsWith(UnknownExport, StringComparison.Ordinal)) return true;
            current = current.OuterIndex.IsImport() ? current.OuterIndex.ToImport(asset) : null;
        }
        return false;
    }

    private static Usmap Isolate(Usmap source) => new()
    {
        FilePath = source.FilePath,
        Version = source.Version,
        FileVersionUE4 = source.FileVersionUE4,
        FileVersionUE5 = source.FileVersionUE5,
        CustomVersionContainer = source.CustomVersionContainer,
        NetCL = source.NetCL,
        AreFNamesCaseInsensitive = source.AreFNamesCaseInsensitive,
        SkipBlueprintSchemas = source.SkipBlueprintSchemas,
        NameMap = source.NameMap,
        FailedExtensions = source.FailedExtensions,
        EnumMap = new ConcurrentDictionary<string, UsmapEnum>(source.EnumMap, StringComparer.OrdinalIgnoreCase),
        Schemas = new ConcurrentDictionary<string, UsmapSchema>(source.Schemas, StringComparer.OrdinalIgnoreCase),
    };
}

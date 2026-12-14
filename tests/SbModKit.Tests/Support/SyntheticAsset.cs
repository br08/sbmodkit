using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using UAssetAPI;
using UAssetAPI.UnrealTypes;
using UAssetAPI.Unversioned;

namespace SbModKit.Tests.Support;

/// <summary>O que é comum aos assets montados em memória: cabeçalho, imports e o usmap que os descreve.</summary>
internal static class SyntheticAsset
{
    public static Usmap CreateMappings(IReadOnlyDictionary<string, IReadOnlyList<(string Name, UsmapPropertyData Type)>> structs, IReadOnlyDictionary<string, string[]>? enums = null)
    {
        var mappings = new Usmap
        {
            FilePath = "teste.usmap",
            NameMap = [],
            FailedExtensions = [],
            EnumMap = new ConcurrentDictionary<string, UsmapEnum>(StringComparer.OrdinalIgnoreCase),
            Schemas = new ConcurrentDictionary<string, UsmapSchema>(StringComparer.OrdinalIgnoreCase),
        };
        foreach (var (name, values) in enums ?? new Dictionary<string, string[]>())
        {
            mappings.EnumMap[name] = new UsmapEnum(name, new ConcurrentDictionary<long, string>(values.Select((t, i) => KeyValuePair.Create((long)i, t))), mappings);
        }
        foreach (var (name, columns) in structs)
        {
            var properties = new ConcurrentDictionary<int, UsmapProperty>(columns.Select((c, i) => KeyValuePair.Create(i, new UsmapProperty(c.Name, i, 0, 1, c.Type))));
            mappings.Schemas[name] = new UsmapSchema(name, null, columns.Count, properties, isCaseInsensitive: true, null, mappings);
        }
        return mappings;
    }

    /// <summary>Um asset vazio no formato dos do jogo, sem exports.</summary>
    /// <param name="gamePath">Caminho de jogo, que é também o primeiro nome do NameMap.</param>
    public static UAsset Create(string gamePath, Usmap mappings, params (string ClassPackage, string ClassName, string Name, int Outer)[] imports)
    {
        var asset = new UAsset(EngineVersion.VER_UE4_26, mappings, CustomSerializationFlags.SkipPreloadDependencyLoading)
        {
            LegacyFileVersion = -7,
            IsUnversioned = true,
            UseSeparateBulkDataFiles = true,
            PackageFlags = EPackageFlags.PKG_FilterEditorOnly | EPackageFlags.PKG_UnversionedProperties,
            FolderName = new FString(gamePath),
            Imports = [],
            Generations = [new FGenerationInfo(1, 0)],
            RecordedEngineVersion = new FEngineVersion(0, 0, 0, 0, null),
            RecordedCompatibleWithEngineVersion = new FEngineVersion(0, 0, 0, 0, null),
            ChunkIDs = [],
            AssetRegistryRecords = [],
            // Marca de fim de arquivo da Unreal.
            AdditionalFiles = [0xC1, 0x83, 0x2A, 0x9E],
            WillSerializeNameHashes = true,
            UsesEventDrivenLoader = true,
        };
        // O UAssetAPI só preenche estes dois ao ler um arquivo, e aqui o asset nasce do zero.
        PackagesToCook(asset) = [];
        HasWorldTileInfo(asset) = false;
        asset.ClearNameIndexList();
        asset.AddNameReference(new FString(gamePath));
        foreach (var (classPackage, className, name, outer) in imports)
        {
            asset.Imports.Add(new Import(new FName(asset, classPackage), new FName(asset, className), new FPackageIndex(outer), new FName(asset, name), false));
        }
        return asset;
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "AdditionalPackagesToCook")]
    private static extern ref List<FString> PackagesToCook(UAsset asset);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "doWeHaveWorldTileInfo")]
    private static extern ref bool HasWorldTileInfo(UAsset asset);
}

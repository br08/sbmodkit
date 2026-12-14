using SbModKit.Core.Values;
using SbModKit.Diff;
using SbModKit.Edit;
using SbModKit.Toolchain;
using SbModKit.Core.Domain;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.UnrealTypes;
using UAssetAPI.Unversioned;

namespace SbModKit.Tests.Support;

/// <summary>Uma chave na linha do tempo do show de teste. O que for nulo fica ausente: vale o padrão da classe.</summary>
internal sealed record ShowKey(bool? Enable = null, float? TimeScale = null, string? Tag = null, string? Plays = null)
{
    /// <summary>Bytes depois das propriedades, que o UAssetAPI não interpreta.</summary>
    public byte Extra { get; init; }
}

/// <summary>Shows de skill pequenos, gravados e lidos de verdade pelo UAssetAPI com um usmap de teste.</summary>
internal static class SyntheticShow
{
    public const string Asset = "/Game/Art/Show/Teste";

    private const string KeyClass = "SBShowTimeScaleKey";

    private static readonly string[] Sounds = ["Som_A", "Som_B"];

    private static readonly Usmap Mappings = SyntheticAsset.CreateMappings(new Dictionary<string, IReadOnlyList<(string, UsmapPropertyData)>>
    {
        ["SBShowData"] = [("Keys", new UsmapArrayData(UsmapPropertyType.ArrayProperty) { InnerType = new UsmapPropertyData(UsmapPropertyType.ObjectProperty) })],
        [KeyClass] =
        [
            ("bEnable", new UsmapPropertyData(UsmapPropertyType.BoolProperty)),
            ("TimeScale", new UsmapPropertyData(UsmapPropertyType.FloatProperty)),
            ("Tag", new UsmapPropertyData(UsmapPropertyType.NameProperty)),
            ("Plays", new UsmapPropertyData(UsmapPropertyType.ObjectProperty)),
        ],
    });

    public static AssetLoader Loader { get; } = new(Mappings);

    public static AssetTree Read(params ShowKey[] keys) => AssetTreeReader.Read(Create(keys));

    public static AssetDiff Compare(AssetTree vanilla, AssetTree mod) => new AssetDiffer(Trees.Rules).Compare(Asset, vanilla, mod);

    /// <summary>Aplica as mudanças sobre uma cópia nova do show original e devolve o que ficou gravado.</summary>
    public static AssetTree Apply(ShowKey[] vanilla, IReadOnlyCollection<Change> changes)
    {
        var show = Create(vanilla);
        AssetPatcher.Apply(show.Asset, changes);
        return AssetTreeReader.Read(SaveAndLoad(show.Asset));
    }

    public static LoadedAsset Create(params ShowKey[] keys) => SaveAndLoad(Build(keys));

    private static LoadedAsset SaveAndLoad(UAsset asset)
    {
        using var directory = new TempDirectory(Path.GetTempPath(), "sbmodkit-show");
        var path = directory.Combine("Teste.uasset");
        Loader.Save(asset, path);
        return Loader.Load(path);
    }

    private static UAsset Build(ShowKey[] keys)
    {
        // Cada show importa só os sons que usa, como no jogo.
        var used = Sounds.Where(s => keys.Any(k => k.Plays == s)).ToList();
        var asset = SyntheticAsset.Create(
            Asset, Mappings,
            [
                ("/Script/CoreUObject", "Package", "/Script/SB", 0),
                ("/Script/CoreUObject", "Class", "SBShowData", -1),
                ("/Script/CoreUObject", "Class", KeyClass, -1),
                ("/Script/SB", "SBShowData", "Default__SBShowData", -1),
                ("/Script/SB", KeyClass, "Default__" + KeyClass, -1),
                .. used.Select(s => ("/Script/Engine", "SoundWave", s, 0)),
            ]);
        asset.DependsMap = [.. Enumerable.Repeat(Array.Empty<int>(), keys.Length + 1)];
        asset.Exports = [Export("Teste", 0, -2, -4, [new ArrayPropertyData(Name("Keys")) { ArrayType = Name("ObjectProperty"), Value = [.. keys.Select((_, i) => new ObjectPropertyData(Name(i.ToString(System.Globalization.CultureInfo.InvariantCulture))) { Value = new FPackageIndex(i + 2) })] }], 0)];
        for (var i = 0; i < keys.Length; i++) asset.Exports.Add(Export($"{KeyClass}_{i}", 1, -3, -5, [.. Properties(keys[i])], keys[i].Extra));
        return asset;

        FName Name(string text) => FName.DefineDummy(asset, text);

        IEnumerable<PropertyData> Properties(ShowKey key)
        {
            if (key.Enable is { } enable) yield return new BoolPropertyData(Name("bEnable")) { Value = enable };
            if (key.TimeScale is { } scale) yield return new FloatPropertyData(Name("TimeScale")) { Value = scale };
            if (key.Tag is { } tag) yield return new NamePropertyData(Name("Tag")) { Value = FName.FromString(asset, tag) };
            if (key.Plays is { } sound) yield return new ObjectPropertyData(Name("Plays")) { Value = new FPackageIndex(-6 - used.IndexOf(sound)) };
        }

        NormalExport Export(string name, int outer, int type, int template, List<PropertyData> data, byte extra) => new(data, asset, [extra, 0, 0, 0])
        {
            ObjectName = FName.FromString(asset, name),
            OuterIndex = new FPackageIndex(outer),
            ClassIndex = new FPackageIndex(type),
            SuperIndex = new FPackageIndex(0),
            TemplateIndex = new FPackageIndex(template),
            ObjectFlags = outer == 0 ? EObjectFlags.RF_Public | EObjectFlags.RF_Standalone : EObjectFlags.RF_NoFlags,
            bIsAsset = outer == 0,
        };
    }
}

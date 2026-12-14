using System.Globalization;
using SbModKit.Core.Domain;
using SbModKit.Core.Values;
using SbModKit.Diff;
using SbModKit.Edit;
using SbModKit.Toolchain;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;
using UAssetAPI.Unversioned;

namespace SbModKit.Tests.Support;

/// <summary>Conteúdo de uma linha: coluna e valor. O que não for dito fica zerado, como o jogo grava.</summary>
internal sealed class Cells : Dictionary<string, object>
{
    public Cells() : base(StringComparer.Ordinal) { }
}

/// <summary>
/// DataTables pequenas, gravadas e lidas de verdade pelo UAssetAPI com um usmap de teste. Passam pelo
/// mesmo caminho das tabelas do jogo, sem precisar dele.
/// </summary>
internal static class SyntheticTable
{
    /// <summary>Struct das linhas. As regras de array são as de <see cref="Trees.Rules"/>.</summary>
    private static readonly (string Name, UsmapPropertyData Type)[] Columns =
    [
        ("Nome", Simple(UsmapPropertyType.NameProperty)),
        ("Json", Simple(UsmapPropertyType.StrProperty)),
        ("Texto", Simple(UsmapPropertyType.StrProperty)),
        ("Dano", Simple(UsmapPropertyType.FloatProperty)),
        ("Nivel", Simple(UsmapPropertyType.IntProperty)),
        ("Ativo", Simple(UsmapPropertyType.BoolProperty)),
        ("Tipo", new UsmapEnumData("ETipo", []) { InnerType = Simple(UsmapPropertyType.ByteProperty) }),
        ("Efeitos", ArrayOf(Simple(UsmapPropertyType.NameProperty))),
        ("Paralela", ArrayOf(Simple(UsmapPropertyType.NameProperty))),
        ("Textos", ArrayOf(Simple(UsmapPropertyType.StrProperty))),
        ("Direcao", new UsmapStructData("Vector")),
        ("Mapa", new UsmapMapData { InnerType = Simple(UsmapPropertyType.NameProperty), ValueType = Simple(UsmapPropertyType.FloatProperty) }),
        ("Partes", ArrayOf(new UsmapStructData("Parte"))),
    ];

    private static readonly (string Name, UsmapPropertyData Type)[] PartColumns =
    [
        ("Alias", Simple(UsmapPropertyType.NameProperty)),
        ("Valor", Simple(UsmapPropertyType.FloatProperty)),
        ("Json", Simple(UsmapPropertyType.StrProperty)),
    ];

    private static readonly string[] Types = ["Tipo_None", "Tipo_Corte", "Tipo_Impacto"];

    public static AssetLoader Loader { get; } = new(CreateMappings());

    /// <summary>Uma tabela lida do disco.</summary>
    public static LoadedAsset Create(params (string Row, Cells Cells)[] rows)
    {
        using var directory = new TempDirectory(Path.GetTempPath(), "sbmodkit-tabela");
        var path = directory.Combine("EffectTable.uasset");
        Save(path, rows);
        return Loader.Load(path);
    }

    public static void Save(string path, params (string Row, Cells Cells)[] rows) => Loader.Save(Build(rows), path);

    /// <summary>Grava, lê de novo e devolve a tabela, como faz quem gera um pacote.</summary>
    public static AssetTree SaveAndRead(LoadedAsset table)
    {
        using var directory = new TempDirectory(Path.GetTempPath(), "sbmodkit-tabela");
        var path = directory.Combine("EffectTable.uasset");
        Loader.Save(table.Asset, path);
        return AssetTreeReader.Read(Loader.Load(path));
    }

    public static AssetTree Read(params (string Row, Cells Cells)[] rows) => AssetTreeReader.Read(Create(rows));

    public static IReadOnlyList<Change> Compare(AssetTree vanilla, AssetTree mod) => Trees.DiffTables(vanilla, mod).Changes;

    /// <summary>Aplica as mudanças sobre uma cópia nova da tabela original e devolve o que ficou gravado.</summary>
    public static AssetTree Apply((string Row, Cells Cells)[] vanilla, IEnumerable<Change> changes)
    {
        var table = Create(vanilla);
        TablePatcher.Apply(table.Asset, changes);
        return SaveAndRead(table);
    }

    private static UsmapPropertyData Simple(UsmapPropertyType type) => new(type);

    private static UsmapArrayData ArrayOf(UsmapPropertyData item) => new(UsmapPropertyType.ArrayProperty) { InnerType = item };

    private static Usmap CreateMappings() => SyntheticAsset.CreateMappings(
        new Dictionary<string, IReadOnlyList<(string, UsmapPropertyData)>>
        {
            ["DataTable"] = [("RowStruct", Simple(UsmapPropertyType.ObjectProperty))],
            ["Linha"] = Columns,
            ["Parte"] = PartColumns,
        },
        new Dictionary<string, string[]> { ["ETipo"] = Types });

    private static UAsset Build((string Row, Cells Cells)[] rows)
    {
        var asset = SyntheticAsset.Create(
            Trees.Asset, CreateMappings(),
            ("/Script/CoreUObject", "Class", "DataTable", -3),
            ("/Script/Engine", "DataTable", "Default__DataTable", -3),
            ("/Script/CoreUObject", "Package", "/Script/Engine", 0),
            ("/Script/CoreUObject", "Package", "/Script/SB", 0),
            ("/Script/CoreUObject", "Object", "Linha", -4));
        asset.DependsMap = [[]];
        asset.Exports =
        [
            new DataTableExport(new UDataTable([.. rows.Select(r => Row(asset, r.Row, r.Cells))]), asset, [])
            {
                Data = [new ObjectPropertyData(FName.DefineDummy(asset, "RowStruct")) { Value = new FPackageIndex(-5) }],
                ObjectName = new FName(asset, "EffectTable"),
                OuterIndex = new FPackageIndex(0),
                ClassIndex = new FPackageIndex(-1),
                SuperIndex = new FPackageIndex(0),
                TemplateIndex = new FPackageIndex(-2),
                ObjectFlags = EObjectFlags.RF_Public | EObjectFlags.RF_Standalone,
                bIsAsset = true,
            },
        ];
        return asset;
    }

    private static StructPropertyData Row(UAsset asset, string name, Cells cells) =>
        new(FName.FromString(asset, name), new FName(asset, "Linha")) { Value = Members(asset, Columns, cells) };

    private static List<PropertyData> Members(UAsset asset, (string Name, UsmapPropertyData Type)[] columns, Cells cells)
    {
        Assert.Empty(cells.Keys.Except(columns.Select(c => c.Name)));
        return [.. columns.Select(c => Cell(asset, FName.DefineDummy(asset, c.Name), cells.GetValueOrDefault(c.Name)))];

        PropertyData Cell(UAsset owner, FName property, object? value)
        {
            var cell = Create(owner, property, columns.First(c => c.Name == property.ToString()).Type, value, isElement: false);
            cell.IsZero = value is null;
            return cell;
        }
    }

    private static PropertyData Create(UAsset asset, FName name, UsmapPropertyData type, object? value, bool isElement)
    {
        switch (type)
        {
            case UsmapEnumData:
                return new EnumPropertyData(name) { Value = FName.DefineDummy(asset, (string)(value ?? Types[0])), EnumType = FName.DefineDummy(asset, "ETipo"), InnerType = FName.DefineDummy(asset, "ByteProperty") };
            case UsmapMapData map:
                var entries = new MapPropertyData(name) { KeyType = FName.DefineDummy(asset, "NameProperty"), ValueType = FName.DefineDummy(asset, "FloatProperty"), KeysToRemove = [] };
                foreach (var (key, item) in ((string, double)[]?)value ?? []) entries.Value.Add(Create(asset, name, map.InnerType, key, isElement: true), Create(asset, name, map.ValueType, item, isElement: true));
                return entries;
            case UsmapArrayData array:
                return new ArrayPropertyData(name)
                {
                    ArrayType = FName.DefineDummy(asset, array.InnerType.Type.ToString()),
                    Value = [.. ((IEnumerable<object>?)value ?? []).Select((item, i) => Create(asset, FName.DefineDummy(asset, i.ToString(CultureInfo.InvariantCulture), int.MinValue), array.InnerType, item, isElement: true))],
                };
            case UsmapStructData { StructType: "Vector" }:
                var (x, y, z) = value is ValueTuple<double, double, double> v ? v : default;
                return new StructPropertyData(name, FName.DefineDummy(asset, "Vector")) { Value = value is null ? [] : [new VectorPropertyData(name) { Value = new FVector(x, y, z) }] };
            case UsmapStructData part:
                return new StructPropertyData(name, FName.DefineDummy(asset, part.StructType)) { Value = Members(asset, PartColumns, (Cells)value!) };
        }
        return type.Type switch
        {
            UsmapPropertyType.NameProperty => new NamePropertyData(name) { Value = value is null ? isElement ? new FName(asset, "None") : null : FName.FromString(asset, (string)value) },
            UsmapPropertyType.StrProperty => new StrPropertyData(name) { Value = value is null or "" ? null : new FString((string)value) },
            UsmapPropertyType.FloatProperty => new FloatPropertyData(name) { Value = (float)(double)(value ?? 0.0) },
            UsmapPropertyType.IntProperty => new IntPropertyData(name) { Value = (int)(value ?? 0) },
            UsmapPropertyType.BoolProperty => new BoolPropertyData(name) { Value = (bool)(value ?? false) },
            _ => throw new ArgumentException($"Não sei criar {type.Type}."),
        };
    }

    /// <summary>Linhas sorteadas, com poucos nomes e valores para que haja bastante coincidência.</summary>
    public static (string Row, Cells Cells)[] Random(Random random) =>
        [.. new[] { "A", "B", "C", "D" }.Where(_ => random.Next(4) > 0).Select(row => (row, RandomCells(random)))];

    private static Cells RandomCells(Random random)
    {
        string[] names = ["A", "B", "C", "D", "E"];
        var cells = new Cells();
        Maybe("Nome", () => Name());
        Maybe("Json", () => "[" + string.Join(", ", Enumerable.Range(0, random.Next(5)).Select(_ => $$"""{"Alias":"{{Name()}}"{{(random.Next(2) == 0 ? $", \"T\":{random.Next(3)}" : "")}}}""")) + "]");
        Maybe("Texto", () => $$"""{"a":{{random.Next(3)}}, "b":[{"Alias":"{{Name()}}"}]}""");
        Maybe("Dano", () => random.Next(3) * 0.5);
        Maybe("Nivel", () => random.Next(3));
        Maybe("Efeitos", () => Shuffled(random.Next(5)));
        Maybe("Paralela", () => Enumerable.Range(0, random.Next(3)).Select(_ => Name()).ToArray());
        Maybe("Mapa", () => Shuffled(random.Next(4)).Select(k => (k, (double)random.Next(3))).ToArray());
        Maybe("Partes", () => Enumerable.Range(0, random.Next(4)).Select(_ => new Cells { ["Alias"] = Name(), ["Valor"] = (double)random.Next(3), ["Json"] = $$"""[{"Alias":"{{Name()}}"}]""" }).ToArray());
        return cells;

        string Name() => names[random.Next(names.Length)];

        string[] Shuffled(int count)
        {
            var copy = names.ToArray();
            random.Shuffle(copy);
            return copy[..count];
        }

        void Maybe(string column, Func<object> value)
        {
            if (random.Next(3) > 0) cells[column] = value();
        }
    }
}

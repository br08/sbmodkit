using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using SbModKit.Core.Json;
using SbModKit.Core.Values;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;

namespace SbModKit.Toolchain;

/// <summary>
/// Traduz um asset carregado pelo UAssetAPI para a árvore de valores do domínio. Nada pode sumir
/// nesta tradução: uma diferença que não aparecesse na árvore escaparia do diff e da invariante
/// anti-corrupção. Por isso tipos sem tratamento próprio viram texto com todos os seus campos.
/// </summary>
public static class AssetTreeReader
{
    public const string DataTableClass = "DataTable";

    public static AssetTree Read(LoadedAsset loaded)
    {
        var exports = loaded.Asset.Exports;
        var main = exports.FirstOrDefault(e => e.OuterIndex.IsNull() && e.bIsAsset) ?? exports.FirstOrDefault(e => e.OuterIndex.IsNull()) ?? exports[0];
        var className = main.GetExportClassType().ToString();
        if (loaded.UnreadableExports.Count > 0)
        {
            return AssetTree.Opaque(className, Message.Of($"UAssetAPI didn't understand {string.Join(", ", loaded.UnreadableExports.Take(3))}"));
        }
        if (exports is [DataTableExport table])
        {
            var warnings = new List<Message>();
            return new AssetTree(DataTableClass, ReadTable(loaded.Asset, table, warnings), null) { Warnings = warnings };
        }
        // Subclasses de NormalExport têm conteúdo próprio além das propriedades (malha, código de Blueprint).
        return IsGameData(className) && exports.All(e => e.GetType() == typeof(NormalExport))
            ? new AssetTree(className, null, null) { Objects = ReadObjects(loaded.Asset) }
            : AssetTree.Opaque(className, Message.Of("it's neither a table nor one of the game's data files"));
    }

    /// <summary>
    /// Classes de dados criadas para este jogo, como <c>SBShowData</c>: são feitas só de propriedades. As da
    /// própria Unreal guardam malhas, texturas e materiais, que não faz sentido comparar por dentro (§5).
    /// </summary>
    public static bool IsGameData(string className) => className.StartsWith("SB", StringComparison.Ordinal);

    private static ObjectTree ReadObjects(UAsset asset)
    {
        var reader = new ValueReader(asset);
        var nodes = new List<ObjectNode>(asset.Exports.Count);
        for (var i = 0; i < asset.Exports.Count; i++)
        {
            var export = (NormalExport)asset.Exports[i];
            var className = export.GetExportClassType().ToString();
            nodes.Add(new ObjectNode(
                reader.ObjectPath(FPackageIndex.FromExport(i)),
                className,
                new StructNode(className, reader.ReadMembers(export.Data)) { Source = export },
                $"{export.ObjectFlags} {reader.ObjectPath(export.SuperIndex)} {reader.ObjectPath(export.TemplateIndex)} {export.ObjectGuid} {Convert.ToHexString(export.Extras)}"));
        }
        var known = nodes.Select(n => n.Path).Concat(Enumerable.Range(0, asset.Imports.Count).Select(i => reader.ObjectPath(FPackageIndex.FromImport(i))));
        return new ObjectTree(nodes, known.ToHashSet(StringComparer.OrdinalIgnoreCase));
    }

    private static TableTree ReadTable(UAsset asset, DataTableExport export, List<Message> warnings)
    {
        var reader = new ValueReader(asset);
        var rowStruct = export.Data.OfType<ObjectPropertyData>().FirstOrDefault(p => p.Name.ToString() == "RowStruct");
        // "X_Effect" e "X_effect" são o mesmo nome para o motor, que fica com a última linha lida.
        var rows = new Dictionary<string, StructPropertyData>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in export.Table.Data)
        {
            var name = row.Name.ToString();
            if (!rows.TryAdd(name, row))
            {
                rows[name] = row;
                warnings.Add(Message.Of($"The row {name} appears more than once in the file. The game uses the last one, and so does the diff."));
            }
        }
        return new TableTree(
            rowStruct is null ? "" : reader.ObjectPath(rowStruct.Value),
            rows.Select(r => KeyValuePair.Create(r.Key, () => reader.ReadStruct(r.Value))),
            new StructNode(DataTableClass, reader.ReadMembers([.. export.Data.Where(p => p != rowStruct)])));
    }

    /// <summary>Lê uma propriedade solta, do mesmo jeito que ela apareceria dentro da árvore do asset.</summary>
    public static ValueNode ReadProperty(PropertyData property) => new ValueReader((UAsset)property.Name.Asset).Read(property);

    /// <summary>Caminho completo de um objeto importado ou próprio, igual em dois assets mesmo que os números sejam outros.</summary>
    public static string ObjectPath(UAsset asset, FPackageIndex index) => new ValueReader(asset).ObjectPath(index);

    /// <summary>Nome da propriedade na árvore; arrays estáticos (<c>Foo[3]</c> em C++) têm um número a partir do segundo elemento.</summary>
    public static string MemberName(PropertyData property) =>
        property.ArrayIndex == 0 ? property.Name.ToString() : $"{property.Name}({property.ArrayIndex.ToString(CultureInfo.InvariantCulture)})";
}

/// <summary>Lê propriedades de um asset. Os textos não dependem da numeração interna de nomes e imports.</summary>
internal sealed class ValueReader(UAsset asset)
{
    public StructNode ReadStruct(StructPropertyData value) =>
        new(value.StructType?.ToString() ?? "", ReadMembers(value.Value)) { Source = value };

    public IReadOnlyList<Member> ReadMembers(IReadOnlyCollection<PropertyData> properties) =>
        [.. properties.Select(p => new Member(AssetTreeReader.MemberName(p), Read(p)))];

    public ValueNode Read(PropertyData property) => property switch
    {
        StructPropertyData { Value: [{ HasCustomStructSerialization: true } native] } p => ReadNative(p, native),
        StructPropertyData { Value: null or [] } p when ZeroOf(p.StructType?.ToString()) is { } zero => Scalar(p, ScalarType.Native, zero),
        StructPropertyData p => ReadStruct(p),
        ArrayPropertyData p => new ListNode(p.ArrayType?.ToString() ?? "", [.. p.Value.Select(Read)]) { Source = p },
        MapPropertyData p => new MapNode([.. p.Value.Select(e => new MapEntry(Read(e.Key), Read(e.Value)))]) { Source = p },
        StrPropertyData p => JsonText.ToCell(p.Value?.Value, p),
        NamePropertyData p => Scalar(p, ScalarType.Name, NameText(p.Value)),
        EnumPropertyData p => Scalar(p, ScalarType.Enum, NameText(p.Value)),
        BytePropertyData { ByteType: BytePropertyType.FName } p => Scalar(p, ScalarType.Enum, NameText(p.EnumValue)),
        BytePropertyData p => Scalar(p, ScalarType.Int, p.Value.ToString(CultureInfo.InvariantCulture)),
        BoolPropertyData p => Scalar(p, ScalarType.Bool, p.Value ? "True" : "False"),
        IntPropertyData or Int8PropertyData or Int16PropertyData or Int64PropertyData
            or UInt16PropertyData or UInt32PropertyData or UInt64PropertyData =>
            Scalar(property, ScalarType.Int, Convert.ToString(property.RawValue, CultureInfo.InvariantCulture)),
        FloatPropertyData p => Scalar(p, ScalarType.Float, Number(p.Value)),
        DoublePropertyData p => Scalar(p, ScalarType.Float, Number(p.Value)),
        TextPropertyData p => Scalar(p, ScalarType.Text, Text(p)),
        ObjectPropertyData p => Scalar(p, ScalarType.Object, ObjectPath(p.Value)),
        SoftObjectPropertyData p => Scalar(p, ScalarType.SoftPath, SoftPath(p.Value)),
        _ => Scalar(property, ScalarType.Other, Describe(property)),
    };

    /// <param name="wrapper">Propriedade que contém a struct; é ela, e não o conteúdo, que pode ser copiada para outro lugar.</param>
    private ScalarNode ReadNative(StructPropertyData wrapper, PropertyData native) => native switch
    {
        SoftObjectPathPropertyData p => Scalar(wrapper, ScalarType.SoftPath, SoftPath(p.Value)),
        // Na UE 4.26 estes componentes são todos float.
        VectorPropertyData p => Scalar(wrapper, ScalarType.Native, Vector((float)p.Value.X, (float)p.Value.Y, (float)p.Value.Z)),
        Vector2DPropertyData p => Scalar(wrapper, ScalarType.Native, Vector2D((float)p.Value.X, (float)p.Value.Y)),
        RotatorPropertyData p => Scalar(wrapper, ScalarType.Native, Rotator((float)p.Value.Pitch, (float)p.Value.Yaw, (float)p.Value.Roll)),
        LinearColorPropertyData p => Scalar(wrapper, ScalarType.Native, Color(p.Value.R, p.Value.G, p.Value.B, p.Value.A)),
        _ => Scalar(wrapper, ScalarType.Native, Describe(native)),
    };

    /// <summary>
    /// Uma struct nativa toda zerada é gravada sem conteúdo. Ela vale o mesmo que os zeros escritos por
    /// extenso, e é assim que aparece.
    /// </summary>
    private static string? ZeroOf(string? structType) => structType switch
    {
        "Vector" => Vector(0, 0, 0),
        "Vector2D" => Vector2D(0, 0),
        "Rotator" => Rotator(0, 0, 0),
        "LinearColor" => Color(0, 0, 0, 0),
        _ => null,
    };

    private static string Vector(float x, float y, float z) => $"(X={Number(x)}, Y={Number(y)}, Z={Number(z)})";

    private static string Vector2D(float x, float y) => $"(X={Number(x)}, Y={Number(y)})";

    private static string Rotator(float pitch, float yaw, float roll) => $"(Pitch={Number(pitch)}, Yaw={Number(yaw)}, Roll={Number(roll)})";

    private static string Color(float r, float g, float b, float a) => $"(R={Number(r)}, G={Number(g)}, B={Number(b)}, A={Number(a)})";

    private static ScalarNode Scalar(PropertyData source, ScalarType type, string? text) => new(type, text) { Source = source };

    private static string NameText(FName? name) => name?.ToString() is { } text and not "None" ? text : "";

    // "R" devolve o número exato; -0 e 0 são o mesmo valor para o jogo.
    private static string Number(float value) => value == 0 ? "0" : value.ToString("R", CultureInfo.InvariantCulture);

    private static string Number(double value) => value == 0 ? "0" : value.ToString("R", CultureInfo.InvariantCulture);

    private string Text(TextPropertyData text) => text.HistoryType switch
    {
        TextHistoryType.None => text.CultureInvariantString?.Value ?? "",
        TextHistoryType.Base => $"{text.CultureInvariantString?.Value} (NSLOCTEXT \"{text.Namespace?.Value}\", \"{text.Value?.Value}\")",
        TextHistoryType.StringTableEntry => $"LOCTABLE(\"{text.TableId}\", \"{text.Value?.Value}\")",
        _ => Describe(text),
    };

    private static string SoftPath(FSoftObjectPath path)
    {
        var name = NameText(path.AssetPath.AssetName);
        if (NameText(path.AssetPath.PackageName) is { Length: > 0 } package) name = $"{package}.{name}";
        return path.SubPathString?.Value is { Length: > 0 } sub ? $"{name}:{sub}" : name;
    }

    /// <summary>Caminho completo do objeto apontado, igual em dois arquivos mesmo que os índices sejam outros.</summary>
    public string ObjectPath(FPackageIndex? index)
    {
        if (index is null || index.IsNull()) return "";
        if (index.IsImport())
        {
            var import = index.ToImport(asset);
            var outer = ObjectPath(import.OuterIndex);
            return outer.Length == 0 ? import.ObjectName.ToString() : $"{outer}.{import.ObjectName}";
        }
        var export = index.ToExport(asset);
        var parent = ObjectPath(export.OuterIndex);
        return parent.Length == 0 ? export.ObjectName.ToString() : $"{parent}.{export.ObjectName}";
    }

    /// <summary>
    /// Forma genérica: todos os campos do objeto, por reflexão. Nomes e referências saem por extenso,
    /// porque o número deles muda de um arquivo para outro.
    /// </summary>
    private string Describe(object? value)
    {
        var sb = new StringBuilder();
        Append(sb, value, 0);
        return sb.ToString();
    }

    private void Append(StringBuilder sb, object? value, int depth)
    {
        if (depth > 12) throw new ToolchainException(Tr($"A value of the type {value?.GetType().Name} is nested too deeply to be compared."));
        switch (value)
        {
            case null:
                break;
            case string s:
                sb.Append(s);
                break;
            case FString s:
                sb.Append(s.Value);
                break;
            case FName n:
                sb.Append(n);
                break;
            case FPackageIndex i:
                sb.Append(ObjectPath(i));
                break;
            case float f:
                sb.Append(Number(f));
                break;
            case double d:
                sb.Append(Number(d));
                break;
            case byte[] bytes:
                sb.Append(bytes.Length).Append(" bytes ").Append(Convert.ToHexStringLower(SHA256.HashData(bytes).AsSpan(0, 8)));
                break;
            case Enum or bool or char or Guid or DateTime or DateTimeOffset or TimeSpan:
                sb.Append(value);
                break;
            case IFormattable number when value.GetType().IsPrimitive || value is decimal:
                sb.Append(number.ToString(null, CultureInfo.InvariantCulture));
                break;
            case IDictionary map:
                sb.Append('{');
                foreach (DictionaryEntry entry in map)
                {
                    Append(sb, entry.Key, depth + 1);
                    sb.Append('→');
                    Append(sb, entry.Value, depth + 1);
                    sb.Append("; ");
                }
                sb.Append('}');
                break;
            case IEnumerable list:
                sb.Append('[');
                foreach (var item in list)
                {
                    Append(sb, item, depth + 1);
                    sb.Append("; ");
                }
                sb.Append(']');
                break;
            case PropertyData property:
                AppendProperty(sb, property, depth);
                break;
            default:
                AppendFields(sb, value, value.GetType(), depth);
                break;
        }
    }

    private void AppendProperty(StringBuilder sb, PropertyData property, int depth)
    {
        Append(sb, property.RawValue, depth + 1);
        // O que é comum a toda propriedade (nome, deslocamento, IsZero…) não faz parte do valor.
        for (var type = property.GetType(); type is not null && type != typeof(PropertyData) && !(type.IsGenericType && type.GetGenericTypeDefinition() == typeof(PropertyData<>)); type = type.BaseType)
        {
            foreach (var field in InstanceFields(type))
            {
                if (field.GetValue(property) is not { } content) continue;
                sb.Append(' ').Append(FieldName(field)).Append('=');
                Append(sb, content, depth + 1);
            }
        }
    }

    private void AppendFields(StringBuilder sb, object value, Type type, int depth)
    {
        var first = true;
        foreach (var field in InstanceFields(type))
        {
            if (field.FieldType.IsAssignableTo(typeof(UAsset)) || field.FieldType.IsAssignableTo(typeof(INameMap))) continue;
            if (field.GetValue(value) is not { } content) continue;
            if (!first) sb.Append(' ');
            first = false;
            sb.Append(FieldName(field)).Append('=');
            Append(sb, content, depth + 1);
        }
    }

    private static FieldInfo[] InstanceFields(Type type) =>
        type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);

    // Propriedades automáticas guardam o valor em "<Nome>k__BackingField".
    private static string FieldName(FieldInfo field) => field.Name is ['<', .. var rest] ? rest[..rest.IndexOf('>')] : field.Name;
}

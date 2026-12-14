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
            return AssetTree.Opaque(className, $"o UAssetAPI não entendeu {string.Join(", ", loaded.UnreadableExports.Take(3))}");
        }
        if (exports is not [DataTableExport table]) return AssetTree.Opaque(className, "não é uma DataTable");
        var warnings = new List<string>();
        return new AssetTree(DataTableClass, ReadTable(loaded.Asset, table, warnings), null) { Warnings = warnings };
    }

    private static TableTree ReadTable(UAsset asset, DataTableExport export, List<string> warnings)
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
                warnings.Add($"A linha {name} aparece mais de uma vez no arquivo. O jogo usa a última, e o diff também.");
            }
        }
        return new TableTree(
            rowStruct is null ? "" : reader.ObjectPath(rowStruct.Value),
            rows.Select(r => KeyValuePair.Create(r.Key, () => reader.ReadStruct(r.Value))));
    }
}

/// <summary>Lê propriedades de um asset. Os textos não dependem da numeração interna de nomes e imports.</summary>
internal sealed class ValueReader(UAsset asset)
{
    public StructNode ReadStruct(StructPropertyData value) =>
        new(value.StructType?.ToString() ?? "", ReadMembers(value.Value)) { Source = value };

    public IReadOnlyList<Member> ReadMembers(IReadOnlyCollection<PropertyData> properties) =>
        [.. properties.Select(p => new Member(MemberName(p), Read(p)))];

    /// <summary>Nome da propriedade; arrays estáticos (<c>Foo[3]</c> em C++) têm um número a partir do segundo elemento.</summary>
    public static string MemberName(PropertyData property) =>
        property.ArrayIndex == 0 ? property.Name.ToString() : $"{property.Name}({property.ArrayIndex.ToString(CultureInfo.InvariantCulture)})";

    public ValueNode Read(PropertyData property) => property switch
    {
        StructPropertyData { Value: [{ HasCustomStructSerialization: true } native] } => ReadNative(native),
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

    private ScalarNode ReadNative(PropertyData native) => native switch
    {
        SoftObjectPathPropertyData p => Scalar(p, ScalarType.SoftPath, SoftPath(p.Value)),
        // Na UE 4.26 estes componentes são todos float.
        VectorPropertyData p => Scalar(p, ScalarType.Native, $"(X={Number((float)p.Value.X)}, Y={Number((float)p.Value.Y)}, Z={Number((float)p.Value.Z)})"),
        Vector2DPropertyData p => Scalar(p, ScalarType.Native, $"(X={Number((float)p.Value.X)}, Y={Number((float)p.Value.Y)})"),
        RotatorPropertyData p => Scalar(p, ScalarType.Native, $"(Pitch={Number((float)p.Value.Pitch)}, Yaw={Number((float)p.Value.Yaw)}, Roll={Number((float)p.Value.Roll)})"),
        LinearColorPropertyData p => Scalar(p, ScalarType.Native, $"(R={Number(p.Value.R)}, G={Number(p.Value.G)}, B={Number(p.Value.B)}, A={Number(p.Value.A)})"),
        _ => Scalar(native, ScalarType.Native, Describe(native)),
    };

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
        if (depth > 12) throw new ToolchainException($"Um valor do tipo {value?.GetType().Name} é aninhado demais para ser comparado.");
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

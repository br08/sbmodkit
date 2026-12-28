using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using SbModKit.Toolchain;
using UAssetAPI;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.UnrealTypes;

namespace SbModKit.Edit;

/// <summary>
/// Copia propriedades de um asset para outro. Dentro de um arquivo, nomes e objetos são números que só
/// valem ali; a cópia passa a usar os do destino, e os nomes que faltam entram no NameMap dele (§5.1).
/// <para>
/// Todos os campos são copiados por reflexão, e não tipo por tipo: um campo esquecido viraria um valor
/// errado no jogo. Um tipo inesperado é erro, nunca é pulado.
/// </para>
/// </summary>
internal sealed class PropertyCopier(UAsset target)
{
    private static readonly ConcurrentDictionary<Type, FieldInfo[]> Fields = new();

    private Dictionary<string, int>? _objects;

    public T Copy<T>(T property) where T : PropertyData => (T)CopyValue(property, (UAsset)property.Name.Asset)!;

    private object? CopyValue(object? value, UAsset source) => value switch
    {
        null or string or decimal or Guid or DateTime or DateTimeOffset or TimeSpan => value,
        _ when value.GetType() is { IsPrimitive: true } or { IsEnum: true } => value,
        INameMap => target,
        FName name => Rebase(name),
        FString text => text.Clone(),
        FPackageIndex index => Rebase(index, source),
        // De que struct cada propriedade faz parte é recalculado ao gravar.
        AncestryInfo => new AncestryInfo(),
        Array items => CopyArray(items, source),
        IDictionary items => CopyMap(items, source),
        IList items => CopyList(items, source),
        _ when value.GetType().Assembly == typeof(UAsset).Assembly => CopyFields(value, source),
        _ => throw new InvalidOperationException(Tr($"Couldn't copy a {value.GetType()} from one asset to another.")),
    };

    /// <summary>Nomes fictícios (nome de propriedade, valor de enum) não existem no arquivo e continuam fictícios.</summary>
    private FName Rebase(FName name) =>
        name.IsDummy ? FName.DefineDummy(target, (FString)name.Value.Clone(), name.Number) : new FName(target, (FString?)name.Value?.Clone(), name.Number);

    private FPackageIndex Rebase(FPackageIndex index, UAsset source)
    {
        if (index.IsNull()) return new FPackageIndex(0);
        var path = AssetTreeReader.ObjectPath(source, index);
        return Objects.TryGetValue(path, out var mine)
            ? new FPackageIndex(mine)
            : throw new EditException(Tr($"The value points to {path}, which the game's asset doesn't use. Adding that kind of link isn't supported yet."));
    }

    /// <summary>Número de cada objeto do destino, importado ou próprio, pelo caminho completo.</summary>
    private Dictionary<string, int> Objects
    {
        get
        {
            if (_objects is not null) return _objects;
            _objects = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < target.Imports.Count; i++) Add(FPackageIndex.FromImport(i));
            for (var i = 0; i < target.Exports.Count; i++) Add(FPackageIndex.FromExport(i));
            return _objects;

            void Add(FPackageIndex index) => _objects.TryAdd(AssetTreeReader.ObjectPath(target, index), index.Index);
        }
    }

    private Array CopyArray(Array items, UAsset source)
    {
        var copy = Array.CreateInstance(items.GetType().GetElementType()!, items.Length);
        for (var i = 0; i < items.Length; i++) copy.SetValue(CopyValue(items.GetValue(i), source), i);
        return copy;
    }

    private IDictionary CopyMap(IDictionary items, UAsset source)
    {
        var copy = (IDictionary)Activator.CreateInstance(items.GetType())!;
        foreach (DictionaryEntry entry in items) copy.Add(CopyValue(entry.Key, source)!, CopyValue(entry.Value, source));
        return copy;
    }

    private IList CopyList(IList items, UAsset source)
    {
        var copy = (IList)Activator.CreateInstance(items.GetType())!;
        foreach (var item in items) copy.Add(CopyValue(item, source));
        return copy;
    }

    private object CopyFields(object value, UAsset source)
    {
        var copy = RuntimeHelpers.GetUninitializedObject(value.GetType());
        foreach (var field in Fields.GetOrAdd(value.GetType(), FieldsOf)) field.SetValue(copy, CopyValue(field.GetValue(value), source));
        return copy;
    }

    private static FieldInfo[] FieldsOf(Type type)
    {
        var fields = new List<FieldInfo>();
        for (var current = type; current is not null; current = current.BaseType)
        {
            fields.AddRange(current.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly));
        }
        return [.. fields];
    }
}

using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;

namespace SbModKit.Toolchain;

/// <summary>
/// Encolhe um asset carregado. O UAssetAPI cria um objeto para o nome de cada propriedade, mesmo das
/// zeradas, e uma EffectTable com menos de 1 MB em disco passa de 500 MB na memória. Como os nomes são
/// umas poucas centenas, repetidos 800 mil vezes, compartilhá-los reduz isso a cerca de um quinto.
/// <para>
/// Por causa disto, um <see cref="FName"/> lido de um asset nunca deve ser alterado no lugar; troque a
/// referência por outro.
/// </para>
/// </summary>
internal static class AssetCompactor
{
    public static void Compact(UAsset asset)
    {
        var pool = new Dictionary<(string Text, int Number), FName>();
        // De que struct cada propriedade faz parte só importa ao ler e ao gravar, e a gravação refaz a conta.
        var ancestry = new AncestryInfo();
        foreach (var export in asset.Exports.OfType<NormalExport>())
        {
            foreach (var property in export.Data ?? []) Visit(property);
            if (export is not DataTableExport table) continue;
            foreach (var row in table.Table.Data) Visit(row);
        }

        void Visit(PropertyData property)
        {
            property.Name = Share(property.Name);
            property.Ancestry = ancestry;
            switch (property)
            {
                case EnumPropertyData p:
                    p.EnumType = Share(p.EnumType);
                    p.InnerType = Share(p.InnerType);
                    p.Value = Share(p.Value);
                    break;
                case StructPropertyData p:
                    p.StructType = Share(p.StructType);
                    foreach (var member in p.Value ?? []) Visit(member);
                    break;
                case ArrayPropertyData p:
                    p.ArrayType = Share(p.ArrayType);
                    foreach (var item in p.Value ?? []) Visit(item);
                    break;
                case MapPropertyData p:
                    foreach (var (key, value) in p.Value)
                    {
                        Visit(key);
                        Visit(value);
                    }
                    break;
            }
        }

        // Só os nomes fictícios: os de verdade apontam para o NameMap e são bem menos.
        FName Share(FName name)
        {
            if (name is not { IsDummy: true }) return name;
            var key = (name.Value.Value, name.Number);
            if (pool.TryGetValue(key, out var shared)) return shared;
            pool.Add(key, name);
            return name;
        }
    }
}

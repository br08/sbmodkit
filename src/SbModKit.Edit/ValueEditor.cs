using SbModKit.Core.Domain;
using SbModKit.Core.Json;
using SbModKit.Core.Values;
using SbModKit.Toolchain;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;

namespace SbModKit.Edit;

/// <summary>Aplica mudanças a um valor solto, sem mexer no original.</summary>
public static class ValueEditor
{
    /// <param name="value">Linha ou valor lido de um asset.</param>
    /// <param name="changes">Mudanças dentro dele.</param>
    /// <param name="start">Quantos passos do caminho das mudanças levam até <paramref name="value"/>.</param>
    public static ValueNode Apply(ValueNode value, IReadOnlyCollection<Change> changes, int start = 0)
    {
        if (changes.Count == 0) return value;
        var tree = PathTree<Change>.Build(changes, c => ValuePath.Of([.. c.Path.Field.Segments.Skip(start)]));
        switch (value.Source)
        {
            case JsonValue json:
                var text = json.Clone();
                JsonPatcher.Patch(text, tree);
                return text.ToValueNode();
            case NormalExport export:
                // Um objeto não é uma propriedade: copia-se a lista das que ele tem.
                var members = export.Data.Select(new PropertyCopier(export.Asset).Copy).ToList();
                new PropertyPatcher(export.Asset).PatchMembers(members, tree);
                return new StructNode(((StructNode)value).TypeName, members.Select(m => new Member(AssetTreeReader.MemberName(m), AssetTreeReader.ReadProperty(m))))
                {
                    Source = new NormalExport(members, export.Asset, export.Extras),
                };
            case PropertyData property:
                // A cópia fica no asset de origem, que só está em memória e nunca é gravado.
                var asset = (UAsset)property.Name.Asset;
                var copy = new PropertyCopier(asset).Copy(property);
                new PropertyPatcher(asset).PatchInside(copy, tree, isElement: false);
                return AssetTreeReader.ReadProperty(copy);
            default:
                throw new InvalidOperationException(Tr("The value didn't come from an asset, so it can't be edited."));
        }
    }
}

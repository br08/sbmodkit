using System.Globalization;
using SbModKit.Core.Domain;
using SbModKit.Core.Json;
using SbModKit.Core.Values;
using SbModKit.Diff;
using SbModKit.Toolchain;
using UAssetAPI;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;

namespace SbModKit.Edit;

/// <summary>
/// Aplica mudanças às propriedades de um asset e não toca em mais nada. O valor novo é copiado de onde
/// o diff o leu (<see cref="ValueNode.Source"/>); nada é reconstruído a partir do texto mostrado.
/// </summary>
internal sealed class PropertyPatcher(UAsset asset)
{
    private readonly PropertyCopier _copier = new(asset);

    /// <param name="members">Colunas de uma linha ou campos de uma struct.</param>
    /// <param name="changes">Mudanças com caminho relativo a <paramref name="members"/>.</param>
    public void PatchMembers(List<PropertyData> members, PathTree<Change> changes)
    {
        foreach (var child in changes.Children)
        {
            var index = members.FindIndex(p => AssetTreeReader.MemberName(p).Equals(child.Segment!.Name, StringComparison.OrdinalIgnoreCase));
            if (child.Own() is not { } change)
            {
                if (index < 0) throw KeyedSequence.Missing(child);
                PatchInside(members[index], child, isElement: false);
            }
            else if (change.Value is null or DefaultNode)
            {
                if (index >= 0) members.RemoveAt(index);
            }
            else if (index >= 0)
            {
                members[index] = Create(change);
            }
            else
            {
                // A posição não importa: ao gravar, o UAssetAPI põe as propriedades na ordem da struct.
                members.Add(Create(change));
            }
        }
    }

    public PropertyData Create(Change change) => _copier.Copy((PropertyData)change.Value!.Source!);

    /// <param name="isElement">
    /// A propriedade é elemento de um array ou mapa. Ali o conteúdo é sempre gravado por extenso, e a
    /// marca de "zerado" não se aplica.
    /// </param>
    public void PatchInside(PropertyData property, PathTree<Change> changes, bool isElement)
    {
        switch (property)
        {
            case StructPropertyData p:
                PatchMembers(p.Value, changes);
                break;
            case ArrayPropertyData p:
                p.Value = [.. KeyedSequence.Apply(p.Value, Identities.Of((ListNode)AssetTreeReader.ReadProperty(p), changes), changes, PatchElement, Create)];
                // O UAssetAPI dá a cada elemento a posição como nome.
                for (var i = 0; i < p.Value.Length; i++) p.Value[i].Name = FName.DefineDummy(asset, i.ToString(CultureInfo.InvariantCulture), int.MinValue);
                p.IsZero = p.Value.Length == 0 && !isElement;
                break;
            case MapPropertyData p:
                PatchMap(p, changes);
                p.IsZero = p.Value.Count == 0 && !isElement;
                break;
            case StrPropertyData p:
                PatchCell(p, changes);
                p.IsZero = p.Value is null && !isElement;
                break;
            default:
                throw new InvalidOperationException($"{changes.All().First().Path} fica dentro de um {property.PropertyType}, que não tem partes.");
        }
    }

    private PropertyData PatchElement(PropertyData element, PathTree<Change> changes)
    {
        if (changes.Own() is { } change) return Create(change);
        PatchInside(element, changes, isElement: true);
        return element;
    }

    private void PatchMap(MapPropertyData map, PathTree<Change> changes)
    {
        var ids = ListAligner.Identify((MapNode)AssetTreeReader.ReadProperty(map)) ?? throw new InvalidOperationException($"As chaves de {changes.All().First().Path} não são valores simples.");
        var entries = KeyedSequence.Apply(
            [.. map.Value], ids, changes,
            (entry, inner) => KeyValuePair.Create(entry.Key, PatchElement(entry.Value, inner)),
            change => KeyValuePair.Create(_copier.Copy((PropertyData)change.Placement!.Key!.Source!), Create(change)));
        map.Value = [];
        foreach (var (key, value) in entries) map.Value.Add(key, value);
    }

    private static void PatchCell(StrPropertyData cell, PathTree<Change> changes)
    {
        // Célula vazia e lista vazia são a mesma coisa; o jogo grava sempre a célula vazia.
        var json = string.IsNullOrEmpty(cell.Value?.Value) ? JsonText.EmptyArray() : JsonText.TryParse(cell.Value.Value) ?? throw KeyedSequence.Missing(changes);
        JsonPatcher.Patch(json.Root, changes);
        cell.Value = json.Root is JsonArray { Items.Count: 0 } ? null : new FString(json.Render());
    }
}

using SbModKit.Core.Domain;
using SbModKit.Core.Values;
using SbModKit.Toolchain;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.UnrealTypes;

namespace SbModKit.Edit;

/// <summary>Aplica a um asset do jogo, já carregado, as mudanças aceitas para ele.</summary>
public static class AssetPatcher
{
    /// <param name="asset">Asset do jogo; é modificado.</param>
    /// <param name="changes">Mudanças só deste asset, vindas de um diff recém-calculado.</param>
    public static void Apply(UAsset asset, IReadOnlyCollection<Change> changes)
    {
        if (changes.Any(c => c.Path.Row is not null)) TablePatcher.Apply(asset, changes);
        else ApplyToObjects(asset, changes);
    }

    private static void ApplyToObjects(UAsset asset, IReadOnlyCollection<Change> changes)
    {
        var patcher = new PropertyPatcher(asset);
        var objects = asset.Exports.Select((e, i) => (Export: e, Path: AssetTreeReader.ObjectPath(asset, FPackageIndex.FromExport(i)))).ToDictionary(o => o.Path, o => o.Export, StringComparer.OrdinalIgnoreCase);
        foreach (var group in changes.GroupBy(c => c.Path.Export!, StringComparer.OrdinalIgnoreCase))
        {
            if (!objects.TryGetValue(group.Key, out var target) || target is not NormalExport export) throw new InvalidOperationException(Tr($"{group.First().Path} doesn't exist in the asset being edited."));
            patcher.PatchMembers(export.Data, PathTree<Change>.Build(group, c => c.Path.Field));
        }
    }
}

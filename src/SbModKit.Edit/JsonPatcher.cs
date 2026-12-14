using SbModKit.Core.Domain;
using SbModKit.Core.Json;
using SbModKit.Core.Values;

namespace SbModKit.Edit;

/// <summary>Aplica mudanças ao JSON embutido numa célula, mantendo o estilo do que já estava lá (§5.1).</summary>
internal static class JsonPatcher
{
    public static void Patch(JsonValue value, PathTree<Change> changes)
    {
        switch (value)
        {
            case JsonObject node:
                PatchObject(node, changes);
                break;
            case JsonArray node:
                node.SetItems(KeyedSequence.Apply(
                    [.. node.Items.Select(i => i.Value)], Identities.Of((ListNode)node.ToValueNode(), changes), changes, PatchItem, Create));
                break;
            default:
                throw KeyedSequence.Missing(changes);
        }
    }

    private static void PatchObject(JsonObject target, PathTree<Change> changes)
    {
        foreach (var child in changes.Children)
        {
            var name = child.Segment!.Name;
            if (child.Own() is { Value: null }) target.Remove(name);
            else if (child.Own() is { } change) target.Set(name, Create(change));
            else Patch(target.Find(name)?.Value ?? throw KeyedSequence.Missing(child), child);
        }
    }

    private static JsonValue PatchItem(JsonValue item, PathTree<Change> changes)
    {
        if (changes.Own() is { } change) return Create(change);
        Patch(item, changes);
        return item;
    }

    private static JsonValue Create(Change change) => ((JsonValue)change.Value!.Source!).Clone();
}

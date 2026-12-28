using SbModKit.Core.Domain;
using SbModKit.Diff;
using SbModKit.Edit;
using SbModKit.Toolchain;

namespace SbModKit.Workspace;

/// <summary>Põe valores digitados por cima das mudanças aceitas, abrindo os arquivos do jogo em que eles ficam.</summary>
internal sealed class CustomValueApplier(VanillaPaks vanilla, AssetLoader loader, AssetDiffer differ)
{
    public async Task<IReadOnlyList<Change>> ApplyAsync(IReadOnlyList<Change> accepted, IReadOnlyList<CustomValue> values, CancellationToken cancellation)
    {
        foreach (var asset in values.GroupBy(v => v.Path.Asset, StringComparer.OrdinalIgnoreCase)) accepted = await ApplyAsync(asset.Key, [.. asset], accepted, cancellation);
        return accepted;
    }

    private async Task<IReadOnlyList<Change>> ApplyAsync(string gamePath, IReadOnlyList<CustomValue> values, IReadOnlyList<Change> accepted, CancellationToken cancellation)
    {
        if (values.FirstOrDefault(v => v.Path.Container is null) is { } other) throw new EditException(Tr($"{other.Path}: say which value of the file to change."));
        var file = await vanilla.GetAsync(gamePath, cancellation) ?? throw new EditException(Tr($"The game doesn't have {gamePath}."));
        var asset = loader.Load(file);
        var tree = AssetTreeReader.Read(asset);
        if (tree.OpaqueReason is { } reason) throw new EditException(Tr($"{gamePath}: {reason}; values can't be changed in it."));
        bool IsHere(Change change) => change.Path.Asset.Equals(gamePath, StringComparison.OrdinalIgnoreCase);
        List<Change> result = [.. accepted.Where(c => !IsHere(c)), .. CustomValues.Apply(differ, gamePath, tree, [.. accepted.Where(IsHere)], values)];
        asset.ReleaseRows();
        return result;
    }
}

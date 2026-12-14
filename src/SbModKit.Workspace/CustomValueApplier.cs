using SbModKit.Core.Domain;
using SbModKit.Diff;
using SbModKit.Edit;
using SbModKit.Toolchain;

namespace SbModKit.Workspace;

/// <summary>Põe valores digitados por cima das mudanças aceitas, abrindo as tabelas do jogo em que eles ficam.</summary>
internal sealed class CustomValueApplier(VanillaPaks vanilla, AssetLoader loader, AssetDiffer differ)
{
    public async Task<IReadOnlyList<Change>> ApplyAsync(IReadOnlyList<Change> accepted, IReadOnlyList<CustomValue> values, CancellationToken cancellation)
    {
        foreach (var table in values.GroupBy(v => v.Path.Asset, StringComparer.OrdinalIgnoreCase)) accepted = await ApplyAsync(table.Key, [.. table], accepted, cancellation);
        return accepted;
    }

    private async Task<IReadOnlyList<Change>> ApplyAsync(string gamePath, IReadOnlyList<CustomValue> values, IReadOnlyList<Change> accepted, CancellationToken cancellation)
    {
        if (values.FirstOrDefault(v => v.Path.Row is null) is { } other) throw new EditException($"{other.Path}: só dá para digitar valores de tabelas.");
        var file = await vanilla.GetAsync(gamePath, cancellation) ?? throw new EditException($"O jogo não tem {gamePath}.");
        var asset = loader.Load(file);
        if (AssetTreeReader.Read(asset).Table is not { } table) throw new EditException($"{gamePath} não é uma tabela.");
        bool IsHere(Change change) => change.Path.Asset.Equals(gamePath, StringComparison.OrdinalIgnoreCase);
        List<Change> result = [.. accepted.Where(c => !IsHere(c)), .. CustomValues.Apply(differ, gamePath, table, [.. accepted.Where(IsHere)], values)];
        asset.ReleaseRows();
        return result;
    }
}

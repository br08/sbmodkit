using SbModKit.Core;

namespace SbModKit.App.ViewModels;

/// <summary>O desenho de uma junção antes de comparar: os mods em cima, os arquivos em que mexem no meio e o pacote novo embaixo.</summary>
internal static class MergeDiagram
{
    /// <summary>Os arquivos que mais de um mod traz vêm primeiro, porque são eles que se juntam.</summary>
    /// <param name="mods">Os escolhidos.</param>
    /// <returns>Nulo sem nenhum mod.</returns>
    public static Diagram? Of(IReadOnlyList<ModItem> mods)
    {
        if (mods.Count == 0) return null;
        var shown = mods.Take(Diagram.Limit).Select(m => (Mod: m, Node: new DiagramNode(0, DiagramLook.Chosen, m.Icon, m.Name, Tip: m.Tip))).ToList();
        var files = mods.SelectMany(m => m.Mod.Assets.DistinctBy(a => a.GamePath, StringComparer.OrdinalIgnoreCase), (m, a) => (Mod: m, Asset: a))
            .GroupBy(f => f.Asset.GamePath, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(f => f.Count()).ThenBy(f => ModItem.HasValuesIn(f.First().Asset) ? 0 : 1).ThenBy(f => GamePath.ShortName(f.Key), StringComparer.OrdinalIgnoreCase).ToList();
        var middle = files.Take(Diagram.Limit).Select(f => (Mods: f.Select(x => x.Mod).ToHashSet(), Node: new DiagramNode(
            1, DiagramLook.File, ModItem.IconOf(f.First().Asset), GamePath.ShortName(f.Key), f.Count() == 1 ? null : Plural(f.Count(), "{0} mod changes it", "{0} mods change it"), f.Key) { IsDisputed = f.Count() > 1 })).ToList();

        List<DiagramNode> nodes = [.. shown.Select(m => m.Node)];
        if (mods.Count > shown.Count) nodes.Add(new DiagramNode(0, DiagramLook.File, null, Plural(mods.Count - shown.Count, "and {0} more mod", "and {0} more mods")));
        nodes.AddRange(middle.Select(f => f.Node));
        if (files.Count > middle.Count) nodes.Add(new DiagramNode(1, DiagramLook.File, null, Plural(files.Count - middle.Count, "and {0} more file", "and {0} more files")));
        List<DiagramLink> links = [.. middle.SelectMany(f => shown.Where(m => f.Mods.Contains(m.Mod)).Select(m => new DiagramLink(m.Node, f.Node, IsStrong: true)))];
        if (mods.Count > 1)
        {
            var package = new DiagramNode(2, DiagramLook.Package, "JoinIcon", Tr("New package"), Plural(mods.Count, "the {0} mod stays as it is", "the {0} mods stay as they are"));
            nodes.Add(package);
            links.AddRange(middle.Select(f => new DiagramLink(f.Node, package, IsStrong: false)));
        }
        return new Diagram(nodes, links);
    }
}

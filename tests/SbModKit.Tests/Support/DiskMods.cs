using SbModKit.Core;
using SbModKit.Core.Domain;

namespace SbModKit.Tests.Support;

/// <summary>Mods de mentira numa instalação falsa: o conteúdo é um texto, que serve também de impressão digital.</summary>
internal static class DiskMods
{
    public static readonly string[] Extensions = [".pak", ".ucas", ".utoc"];

    public static void Add(GameLayout game, string id, string content, string root = "~mods", bool disabled = false) =>
        Put(game, $"{root}/{id}", [.. Extensions.Select(e => ("Mod_P" + e, System.Text.Encoding.UTF8.GetBytes(content + e)))], disabled || root == "~mods_disabled");

    public static void Put(GameLayout game, string stem, (string Name, byte[] Content)[] trio, bool disabled = false)
    {
        foreach (var (name, content) in trio)
        {
            var file = Path.Combine(game.Paks, stem + Path.GetExtension(name) + (disabled ? GameLayout.DisabledSuffix : ""));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, content);
            // A data vem do conteúdo: duas cópias iguais do mesmo mod podem voltar uma no lugar da outra.
            File.SetLastWriteTimeUtc(file, new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMinutes(content.Sum(b => b)));
        }
    }

    public static List<ModPackage> Scan(GameLayout game)
    {
        var mods = new List<ModPackage>();
        foreach (var root in new[] { game.Mods, game.DisabledMods }.Where(Directory.Exists))
        {
            var files = Directory.GetFiles(root, "*", SearchOption.AllDirectories).Where(f => Extensions.Contains(Path.GetExtension(GameLayout.ActiveName(f))));
            foreach (var group in files.GroupBy(f => (Stem: Path.ChangeExtension(GameLayout.ActiveName(f), null), Renamed: GameLayout.IsDisabledName(f))))
            {
                mods.Add(new ModPackage
                {
                    Id = Path.GetRelativePath(root, group.Key.Stem).Replace('\\', '/'), Name = Path.GetFileName(group.Key.Stem), Folder = Path.GetDirectoryName(group.Key.Stem)!, Kind = ModKind.Zen,
                    Files = [.. group.Order(StringComparer.Ordinal)], Fingerprint = string.Join('+', group.Select(f => Path.ChangeExtension(File.ReadAllText(f), null)).Distinct()),
                    Enabled = root == game.Mods && !group.Key.Renamed && group.Count() == 3,
                    EnabledSource = root == game.DisabledMods ? ModPackage.InDisabledFolder : group.Key.Renamed ? "com .disabled no nome" : group.Count() == 3 ? null : "trio incompleto",
                });
            }
        }
        return [.. mods.OrderBy(m => m.Id, StringComparer.Ordinal)];
    }

    public static SortedDictionary<string, string> Snapshot(string folder)
    {
        var found = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", SearchOption.AllDirectories))
        {
            var name = Path.GetRelativePath(folder, entry.FullName).Replace('\\', '/');
            found[name] = entry is FileInfo file ? $"{Convert.ToHexString(File.ReadAllBytes(file.FullName))} {file.LastWriteTimeUtc:O}" : "pasta";
        }
        return found;
    }
}

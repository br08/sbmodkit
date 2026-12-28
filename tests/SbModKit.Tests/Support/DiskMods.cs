using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Tests.Interface;

namespace SbModKit.Tests.Support;

/// <summary>Mods de mentira numa instalação falsa: o conteúdo é um texto, que serve também de impressão digital.</summary>
internal static class DiskMods
{
    public static readonly string[] Extensions = [".pak", ".ucas", ".utoc"];

    public static void Add(GameLayout game, string id, string content, string root = "~mods", bool disabled = false) =>
        Put(game, $"{root}/{id}", [.. Extensions.Select(e => ("Mod_P" + e, System.Text.Encoding.UTF8.GetBytes(content + e)))], disabled || root == "~mods_disabled");

    /// <summary>Um pacote feito pelo programa juntando outros mods, com o manifesto que diz quais.</summary>
    /// <param name="inputs">O ID e o conteúdo de cada um quando foram juntados, e o arquivo baixado de onde veio.</param>
    public static void AddMerge(GameLayout game, string id, string content, (string Id, string Content, string? Archive)[] inputs, string root = "~mods")
    {
        Add(game, id, content, root);
        var folder = Path.GetDirectoryName(Path.Combine(game.Paks, root, id))!;
        (Samples.Manifest(Path.GetFileName(id), PackageKind.Merge, Samples.Build) with { Inputs = [.. inputs.Select(i => new ManifestInput(i.Id, i.Content, i.Archive, []))] })
            .Save(Path.Combine(folder, BuildManifest.FileName + (root == "~mods_disabled" ? GameLayout.DisabledSuffix : "")));
    }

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
                var manifest = ManifestOf(group.Key.Stem);
                mods.Add(new ModPackage
                {
                    GeneratedAs = manifest?.Kind, MadeFrom = [.. (manifest?.Inputs ?? []).Select(i => new PackageInput(i.Mod, i.Fingerprint, i.Archive))],
                    Id = Path.GetRelativePath(root, group.Key.Stem).Replace('\\', '/'), Name = Path.GetFileName(group.Key.Stem), Folder = Path.GetDirectoryName(group.Key.Stem)!, Kind = ModKind.Zen,
                    Files = [.. group.Order(StringComparer.Ordinal)], Fingerprint = string.Join('+', group.Select(f => Path.ChangeExtension(File.ReadAllText(f), null)).Distinct()),
                    Enabled = root == game.Mods && !group.Key.Renamed && group.Count() == 3,
                    EnabledSource = root == game.DisabledMods ? ModPackage.InDisabledFolder : group.Key.Renamed ? Message.Raw("com .disabled no nome") : group.Count() == 3 ? null : Message.Raw("trio incompleto"),
                });
            }
        }
        return [.. mods.OrderBy(m => m.Id, StringComparer.Ordinal)];
    }

    /// <summary>O manifesto que anda com um pacote do SBModKit, ligado ou desligado; nulo se o mod não é um.</summary>
    private static BuildManifest? ManifestOf(string stem)
    {
        var file = new[] { "", GameLayout.DisabledSuffix }.Select(s => Path.Combine(Path.GetDirectoryName(stem)!, BuildManifest.FileName + s)).FirstOrDefault(File.Exists);
        try
        {
            return file is not null && BuildManifest.Load(file) is var manifest && manifest.Package == Path.GetFileName(stem) ? manifest : null;
        }
        catch (InvalidDataException)
        {
            return null;
        }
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

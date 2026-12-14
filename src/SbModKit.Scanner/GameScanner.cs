using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Toolchain;

namespace SbModKit.Scanner;

/// <summary>Monta o inventário completo da instalação. Só lê.</summary>
public sealed class GameScanner(Retoc retoc, Repak repak, IFileHasher hasher)
{
    public async Task<Inventory> ScanAsync(
        GameLayout game, GameBuild build, IPackageIndex? vanilla = null, string? downloadsDirectory = null, CancellationToken cancellation = default)
    {
        var archives = await Task.Run(() => ArchiveCatalog.Load(downloadsDirectory), cancellation);
        var paks = new PakModScanner(retoc, repak, vanilla, archives);
        var results = await Task.WhenAll(
            Task.Run(() => paks.ScanAsync(game.Mods, logicMods: false, enabled: true, cancellation), cancellation),
            Task.Run(() => paks.ScanAsync(game.LogicMods, logicMods: true, enabled: true, cancellation), cancellation),
            Task.Run(() => new RuntimeModScanner(hasher).ScanAsync(game, cancellation), cancellation),
            Task.Run(() => paks.ScanAsync(game.DisabledMods, logicMods: false, enabled: false, cancellation), cancellation));

        var mods = results.SelectMany(r => r.Mods).ToList();
        var warnings = results.SelectMany(r => r.Warnings).ToList();
        foreach (var copies in mods.Where(m => m.IsMergeable && m.Enabled).GroupBy(m => m.Fingerprint).Where(g => g.Count() > 1))
        {
            warnings.Add(new ScanWarning(copies.First().Id, "Instalado mais de uma vez: " + string.Join(", ", copies.Skip(1).Select(m => m.Id))));
        }
        return new Inventory(game, build, mods, warnings);
    }
}

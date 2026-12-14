using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Toolchain;

namespace SbModKit.Scanner;

/// <summary>Monta o inventário completo da instalação. Só lê.</summary>
/// <param name="vanilla">Índice do jogo, para saber que asset cada pacote substitui.</param>
/// <param name="known">Mods já lidos antes; sem ele, tudo é lido de novo.</param>
public sealed class GameScanner(Retoc retoc, Repak repak, IFileHasher hasher, IPackageIndex? vanilla = null, IModIndex? known = null)
{
    public async Task<Inventory> ScanAsync(GameLayout game, GameBuild build, string? downloadsDirectory = null, CancellationToken cancellation = default)
    {
        var archives = Task.Run(() => ArchiveCatalog.Load(downloadsDirectory), cancellation);
        var paks = new PakModScanner(retoc, repak, vanilla, known, archives);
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

    /// <summary>Mods em pak de uma pasta qualquer, como a de um zip extraído.</summary>
    public async Task<IReadOnlyList<ModPackage>> ScanFolderAsync(string folder, CancellationToken cancellation = default) =>
        (await new PakModScanner(retoc, repak, vanilla, known, Task.FromResult(ArchiveCatalog.Empty)).ScanAsync(folder, logicMods: false, enabled: true, cancellation)).Mods;
}

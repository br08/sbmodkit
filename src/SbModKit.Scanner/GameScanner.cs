using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Toolchain;

namespace SbModKit.Scanner;

/// <summary>Monta o inventário completo da instalação. Só lê.</summary>
/// <param name="vanilla">Índice do jogo, para saber que asset cada pacote substitui.</param>
/// <param name="known">Mods já lidos antes; sem ele, tudo é lido de novo.</param>
/// <param name="archives">Arquivos baixados já abertos antes; sem ele, todos são abertos de novo.</param>
/// <param name="pages">As páginas do Nexus, que dão nome aos mods; sem elas, vale o nome dos arquivos.</param>
/// <param name="given">Os nomes que o usuário deu, que valem no lugar dos das páginas.</param>
public sealed class GameScanner(
    Retoc retoc, Repak repak, IFileHasher hasher, IPackageIndex? vanilla = null, IModIndex? known = null, IArchiveIndex? archives = null, INexusPages? pages = null, GivenNames? given = null)
{
    public async Task<Inventory> ScanAsync(GameLayout game, GameBuild build, string? downloadsDirectory = null, CancellationToken cancellation = default)
    {
        var catalog = Task.Run(() => ArchiveCatalog.LoadAsync(downloadsDirectory, archives, pages, cancellation), cancellation);
        var paks = new PakModScanner(retoc, repak, vanilla, known, catalog);
        var results = await Task.WhenAll(
            Task.Run(() => PaksAsync(game.Mods, logicMods: false, enabled: true), cancellation),
            Task.Run(() => PaksAsync(game.LogicMods, logicMods: true, enabled: true), cancellation),
            Task.Run(() => new RuntimeModScanner(hasher, catalog).ScanAsync(game, cancellation), cancellation),
            Task.Run(() => PaksAsync(game.DisabledMods, logicMods: false, enabled: false), cancellation));

        var mods = (given ?? GivenNames.None).ApplyTo(results.SelectMany(r => r.Mods));
        var warnings = results.SelectMany(r => r.Warnings).ToList();
        foreach (var copies in mods.Where(m => m.IsMergeable && m.Enabled).GroupBy(m => m.Fingerprint).Where(g => g.Count() > 1))
        {
            warnings.Add(new ScanWarning(copies.First().Id, Message.Of($"Installed more than once: {string.Join(", ", copies.Skip(1).Select(m => m.Id))}")));
        }
        return new Inventory(game, build, mods, warnings);

        async Task<(IReadOnlyList<ModPackage> Mods, IReadOnlyList<ScanWarning> Warnings)> PaksAsync(string root, bool logicMods, bool enabled)
        {
            var scan = await paks.ScanAsync(root, logicMods, enabled, cancellation);
            return (scan.Mods, scan.Warnings);
        }
    }

    /// <summary>Mods em pak de uma pasta qualquer, como a de um zip extraído. Ali, só o conteúdo diz quais são de LogicMods.</summary>
    public async Task<IReadOnlyList<ModPackage>> ScanFolderAsync(string folder, CancellationToken cancellation = default)
    {
        var scan = await new PakModScanner(retoc, repak, vanilla, known, Task.FromResult(ArchiveCatalog.Empty)).ScanAsync(folder, logicMods: false, enabled: true, cancellation);
        return (given ?? GivenNames.None).ApplyTo(scan.Mods.Select(m => PakModScanner.IsLogicMod(m.Name, m.Assets) ? m with { Kind = ModKind.LogicMod } : m));
    }
}

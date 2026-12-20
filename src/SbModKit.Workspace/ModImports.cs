using SbModKit.Cache;
using SbModKit.Core.Domain;
using SbModKit.Toolchain;

namespace SbModKit.Workspace;

/// <summary>
/// Os pacotes que um mod usa e não traz: de um traje, por exemplo, a pele que está em outro mod. Vêm da lista que o retoc
/// dá do container, que guarda só o ID de cada um. Um pak sem container não tem essa lista.
/// </summary>
/// <param name="open">Deixa legível um mod com <c>.disabled</c> no nome.</param>
internal sealed class ModImports(Retoc retoc, ImportStore store, Func<ModPackage, CancellationToken, Task<ModPackage>> open)
{
    /// <exception cref="ToolchainException">O retoc não conseguiu ler o container.</exception>
    public async Task<IReadOnlySet<ulong>> OfAsync(ModPackage mod, CancellationToken cancellation)
    {
        if (mod.Kind == ModKind.LegacyPak) return new HashSet<ulong>();
        if (store.Find(mod.Fingerprint) is { } known) return known;
        if ((mod.Utoc ?? (await open(mod, cancellation)).Utoc) is not { } utoc) return new HashSet<ulong>();
        var packages = (await retoc.ListAsync(utoc, includeImports: true, cancellation)).Where(c => c.IsPackage).ToList();
        var used = packages.SelectMany(c => c.ImportedPackages).ToHashSet();
        used.ExceptWith(packages.Select(c => c.PackageId!.Value));
        store.Save(mod.Fingerprint, used);
        return used;
    }
}

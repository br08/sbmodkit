using SbModKit.Core.Domain;
using SbModKit.Toolchain;

namespace SbModKit.Workspace;

/// <summary>
/// Os vizinhos de um mod: os mods que têm pacotes que ele importa e o jogo não tem, como o que traz a pele que um traje usa.
/// Ao extrair o mod, eles ficam ao lado dele para que esses imports tenham nome (docs/tasks/F9_TRAJES.md). Primeiro contam os
/// mods instalados, ligados antes dos desligados; e, se ainda faltar algum pacote, os outros mods do arquivo baixado de onde
/// o mod veio.
/// </summary>
/// <param name="importsOf">Os pacotes que o mod importa e não traz.</param>
/// <param name="installed">Os mods da instalação.</param>
/// <param name="siblings">Os outros mods do arquivo baixado de onde o mod veio; nenhum se não se sabe qual é.</param>
internal sealed class ModNeighbors(
    Func<CancellationToken, Task<IPackageIndex>> gameIndex,
    Func<ModPackage, CancellationToken, Task<IReadOnlySet<ulong>>> importsOf,
    Func<CancellationToken, Task<IReadOnlyList<ModPackage>>> installed,
    Func<ModPackage, CancellationToken, Task<IReadOnlyList<ModPackage>>> siblings)
{
    /// <summary>
    /// Todos os mods que têm algum dos pacotes que faltam, e não só o primeiro de cada um: o extrator deixa de fora o que
    /// traz um arquivo do próprio mod com outro conteúdo, e aí outro serve.
    /// </summary>
    /// <returns>Os mods como estão no inventário, sem abrir; ainda é preciso abri-los para ter o <c>.utoc</c>.</returns>
    public async Task<IReadOnlyList<ModPackage>> FindAsync(ModPackage mod, CancellationToken cancellation)
    {
        if (mod.Kind != ModKind.Zen) return [];
        var index = await gameIndex(cancellation);
        var missing = (await importsOf(mod, cancellation)).Where(p => index.FilePathOf(p) is null).ToHashSet();
        if (missing.Count == 0) return [];

        var found = new List<ModPackage>();
        Take(await installed(cancellation));
        if (missing.Count > 0) Take(await siblings(mod, cancellation));
        return found;

        void Take(IEnumerable<ModPackage> candidates)
        {
            var provided = new HashSet<ulong>();
            foreach (var candidate in candidates.Where(c => c.Kind == ModKind.Zen && c.Fingerprint != mod.Fingerprint).OrderByDescending(c => c.Enabled))
            {
                var packages = candidate.Assets.Select(a => a.PackageId).OfType<ulong>().Where(missing.Contains).ToList();
                if (packages.Count == 0 || found.Any(f => f.Fingerprint == candidate.Fingerprint)) continue;
                found.Add(candidate);
                provided.UnionWith(packages);
            }
            missing.ExceptWith(provided);
        }
    }
}

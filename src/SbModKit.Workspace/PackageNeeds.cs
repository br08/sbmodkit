using SbModKit.Core.Domain;
using SbModKit.Toolchain;

namespace SbModKit.Workspace;

/// <summary>
/// O que dizer dos mods de que um pacote precisa ligados, como o original precisava (docs/tasks/F9_TRAJES.md, item 4). Uma troca
/// de perfil que desliga um deles já é avisada pelo <see cref="ToggleAdvisor"/>, que olha os pacotes que cada mod usa.
/// </summary>
public static class PackageNeeds
{
    /// <summary>
    /// Os mods que têm pacotes que o pacote pronto usa e não traz, o menor número deles: primeiro o ligado que traz mais do
    /// que falta, e assim por diante. Duas versões do mesmo mod trazem os mesmos pacotes, e basta uma; um addon que repete
    /// alguns arquivos do mod principal não precisa ficar ligado por causa deles.
    /// </summary>
    /// <param name="chunks">O que o retoc lista do container do pacote, com os imports.</param>
    /// <param name="around">Os vizinhos dos mods copiados.</param>
    internal static IReadOnlyList<ManifestNeed> Find(IReadOnlyList<ContainerChunk> chunks, IReadOnlyList<ModPackage> around)
    {
        var packages = chunks.Where(c => c.IsPackage).ToList();
        var missing = packages.SelectMany(c => c.ImportedPackages).ToHashSet();
        missing.ExceptWith(packages.Select(c => c.PackageId!.Value));
        var needs = new List<ManifestNeed>();
        var left = around.ToList();
        while (missing.Count > 0)
        {
            var best = left.Select(m => (Mod: m, Provided: m.Assets.Select(a => a.PackageId).OfType<ulong>().Where(missing.Contains).Distinct().Order().ToList()))
                .Where(c => c.Provided.Count > 0)
                .OrderByDescending(c => c.Mod.Enabled)
                .ThenByDescending(c => c.Provided.Count)
                .FirstOrDefault();
            if (best.Mod is null) break;
            needs.Add(new ManifestNeed(best.Mod.Id, best.Mod.Name, best.Provided));
            missing.ExceptWith(best.Provided);
            left.Remove(best.Mod);
        }
        return needs;
    }

    /// <summary>Ao gerar: quais mods têm de continuar ligados.</summary>
    /// <param name="known">Como chamar os mods; sem ela, pelo nome dos arquivos, que é o que o manifesto guarda.</param>
    public static IReadOnlyList<string> Describe(BuildManifest manifest, ModNames? known = null)
    {
        var names = manifest.Needs.Select(n => known?.Of(n.Mod) ?? n.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return names.Count switch
        {
            0 => [],
            1 => [$"O {manifest.Package} usa arquivos do {names[0]}, como o mod original. Deixe o {names[0]} ligado, ou o pacote pode aparecer com defeito."],
            _ => [$"O {manifest.Package} usa arquivos de outros mods, como os originais: {ToggleText.List(names, "e")}. Deixe-os ligados, ou o pacote pode aparecer com defeito."],
        };
    }

    /// <summary>Ao instalar: os mods de que o pacote precisa e que não vão estar ligados. Outro mod com os mesmos pacotes serve.</summary>
    /// <param name="after">Os mods que vão estar ligados depois da instalação, fora o pacote.</param>
    /// <param name="leaving">Os que a instalação desliga.</param>
    /// <param name="known">Como chamar os mods; sem ela, pelo nome dos arquivos.</param>
    internal static IReadOnlyList<string> FindMissing(BuildManifest manifest, IReadOnlyList<ModPackage> after, IReadOnlyList<ModPackage> leaving, ModNames? known = null)
    {
        var provided = after.SelectMany(m => m.Assets).Select(a => a.PackageId).OfType<ulong>().ToHashSet();
        return
        [
            .. manifest.Needs.Where(n => !n.Packages.All(provided.Contains)).Select(n => (n.Mod, Name: known?.Of(n.Mod) ?? n.Name)).Select(n => leaving.Any(m => m.Id.Equals(n.Mod, StringComparison.OrdinalIgnoreCase))
                ? $"O {manifest.Package} usa arquivos do {n.Name}, que esta instalação desliga. Ligue o {n.Name} de novo depois, ou o pacote pode aparecer com defeito."
                : $"O {manifest.Package} usa arquivos do {n.Name}, que não está ligado. Ligue também o {n.Name}, ou o pacote pode aparecer com defeito."),
        ];
    }
}

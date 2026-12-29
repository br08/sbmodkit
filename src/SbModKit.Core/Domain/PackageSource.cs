namespace SbModKit.Core.Domain;

/// <summary>Um mod de que um pacote do SBModKit foi feito, como o manifesto do pacote o guardou.</summary>
/// <param name="Mod">O ID dele quando o pacote foi gerado. A pasta pode ter mudado depois.</param>
/// <param name="Archive">Arquivo baixado de onde ele veio, se conhecido.</param>
public sealed record PackageInput(string Mod, string Fingerprint, string? Archive);

/// <summary>Um mod de que um pacote foi feito e onde ele está agora.</summary>
/// <param name="Mod">Ele, ligado ou desligado; nulo se não está mais em <c>~mods</c> nem em <c>~mods_disabled</c>.</param>
/// <param name="IsSame">Falso se só há um com o mesmo nome e outro conteúdo: ele foi atualizado ou trocado depois.</param>
public sealed record PackageSource(PackageInput Input, ModPackage? Mod, bool IsSame)
{
    /// <summary>
    /// Procura cada mod de que o pacote foi feito, na ordem do manifesto. Vale o conteúdo, onde quer que ele esteja; só
    /// para um que não existe mais com aquele conteúdo vale o nome. Cada cópia serve uma vez só.
    /// </summary>
    /// <param name="mods">Todos os mods da instalação.</param>
    public static IReadOnlyList<PackageSource> Find(ModPackage package, IReadOnlyList<ModPackage> mods) => Find(package.MadeFrom, package.Files, mods);

    /// <param name="inputs">De que mods o pacote foi feito.</param>
    /// <param name="files">Os arquivos do próprio pacote na instalação: nenhum mod que os tenha é um dos dele.</param>
    /// <param name="mods">Todos os mods da instalação.</param>
    public static IReadOnlyList<PackageSource> Find(IReadOnlyList<PackageInput> inputs, IEnumerable<string> files, IReadOnlyList<ModPackage> mods)
    {
        var own = files.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var free = mods.Where(m => m.CanToggle && !m.Files.Any(own.Contains)).ToList();
        var found = new PackageSource[inputs.Count];
        for (var i = 0; i < found.Length; i++)
        {
            var input = inputs[i];
            // Se há uma cópia ligada, é ela: ligar outra igual só repetiria os arquivos.
            Take(i, free.Where(m => m.Fingerprint == input.Fingerprint).OrderByDescending(m => m.Enabled).ThenByDescending(m => IsAt(m, input)).FirstOrDefault(), isSame: true);
        }
        for (var i = 0; i < found.Length; i++)
        {
            if (found[i].Mod is not null) continue;
            var input = inputs[i];
            var name = input.Mod[(input.Mod.LastIndexOf('/') + 1)..];
            var named = free.FindAll(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            // Com dois de mesmo nome em outras pastas, não se sabe qual deles é.
            Take(i, named.Where(m => IsAt(m, input)).OrderByDescending(m => m.Enabled).FirstOrDefault() ?? (named.Count == 1 ? named[0] : null), isSame: false);
        }
        return found;

        void Take(int i, ModPackage? mod, bool isSame)
        {
            found[i] = new PackageSource(inputs[i], mod, isSame && mod is not null);
            if (mod is not null) free.Remove(mod);
        }

        static bool IsAt(ModPackage mod, PackageInput input) => mod.Id.Equals(input.Mod, StringComparison.OrdinalIgnoreCase);
    }
}

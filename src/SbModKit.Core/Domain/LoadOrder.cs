using System.Text.RegularExpressions;

namespace SbModKit.Core.Domain;

/// <summary>Quem vale entre mods que trazem os mesmos arquivos.</summary>
/// <param name="Winner">O mod que vale; nulo quando não dá para saber.</param>
/// <param name="Doubt">Por que não dá para saber, para completar "não dá para saber qual vale: …"; nulo quando dá.</param>
public sealed record Precedence(ModPackage? Winner, string? Doubt)
{
    public static Precedence Unknown(string doubt) => new(null, doubt);
}

/// <summary>Os arquivos de um mod que outros mods ligados também trazem, vistos por quem vale em cada um.</summary>
/// <param name="Lost">Em quantos deles vale, com certeza, outro mod.</param>
/// <param name="Winners">Os mods que valem nesses arquivos.</param>
/// <param name="Unsure">Em quantos não dá para saber qual vale.</param>
/// <param name="Files">Quantos arquivos o mod traz, ao todo.</param>
public sealed record ModLosses(int Lost, IReadOnlyList<ModPackage> Winners, int Unsure, int Files)
{
    /// <summary>Em todos os arquivos dele vale outro mod: hoje ele não muda nada no jogo.</summary>
    public bool HasNoEffect => Lost > 0 && Lost == Files;
}

/// <summary>
/// Qual mod vale quando vários trazem o mesmo arquivo. O teste 1 do roteiro mostrou que vale o pak cujo caminho, a
/// partir de <c>Paks</c>, vem primeiro em ordem alfabética: primeiro decide a pasta e, na mesma pasta, o nome do
/// arquivo (docs/F0-FERRAMENTAS.md).
/// <para>
/// Só afirma o que o teste cobriu: mods de <c>~mods</c> com container, nome terminado em <c>_P</c> sem número antes,
/// arquivos de dentro do container e caminhos que ficam na mesma ordem em todas as formas plausíveis de o jogo
/// comparar nomes. Fora disso, a resposta é "não dá para saber", um problema conhecido (README).
/// </para>
/// </summary>
public static partial class LoadOrder
{
    // Formas plausíveis de o jogo ordenar os caminhos. Com letras e algarismos, todas dão a mesma ordem.
    private static readonly Comparison<string>[] Orderings =
    [
        // A UE 4.26 ordena o caminho inteiro sem diferenciar maiúsculas. A comparação pode converter as letras para
        // minúsculas…
        (a, b) => string.CompareOrdinal(a.ToLowerInvariant(), b.ToLowerInvariant()),
        // …ou para maiúsculas, como o NTFS.
        (a, b) => string.CompareOrdinal(a.ToUpperInvariant(), b.ToUpperInvariant()),
        // Sem uma ordenação própria, valeria a ordem em que o Windows lista as pastas, entrando em cada subpasta.
        ByFolder,
    ];

    /// <summary>Quem vale num arquivo que mais de um mod traz.</summary>
    public static Precedence Of(AssetEntry entry) => Of(entry.ProvidedBy, [entry.GamePath]);

    /// <summary>Quem vale nos arquivos dados, que todos os mods dados trazem.</summary>
    public static Precedence Of(IReadOnlyList<ModPackage> mods, IReadOnlyCollection<string> files)
    {
        if (mods.Count <= 1) return new Precedence(mods.FirstOrDefault(), null);
        foreach (var mod in mods)
        {
            if (DoubtAbout(mod, files) is { } doubt) return Precedence.Unknown(doubt);
        }
        var winner = mods.FirstOrDefault(m => mods.All(o => ReferenceEquals(o, m) || Compare(PathOf(m), PathOf(o)) < 0));
        return winner is null
            ? Precedence.Unknown("os nomes diferem num caractere cuja posição na ordem alfabética o teste no jogo não mediu, como o _ ou uma letra acentuada")
            : new Precedence(winner, null);
    }

    /// <summary>
    /// O pacote como ele ficaria depois de instalado, para comparar com os mods que continuam ligados: numa pasta com o
    /// nome dele, dentro de <c>~mods</c>.
    /// </summary>
    public static ModPackage Installed(BuildManifest manifest) => new()
    {
        Id = $"{manifest.Package}/{manifest.Package}",
        Name = manifest.Package,
        Folder = manifest.Package,
        Kind = ModKind.Zen,
        Files = [],
        Fingerprint = "",
        // Só os arquivos soltos vão no .pak; tabelas e assets copiados ficam no container.
        Assets = [.. manifest.Assets.Select(a => new ProvidedAsset(a.GamePath, a.GamePath, a.Origin == AssetOrigin.LooseFile ? null : 0UL, "", true, 0, false))],
    };

    /// <summary>Para cada mod que traz arquivos em comum com outros, em quantos deles vale outro mod.</summary>
    public static IReadOnlyDictionary<string, ModLosses> LossesOf(IEnumerable<AssetEntry> overlaps)
    {
        var lost = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var unsure = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var winners = new Dictionary<string, List<ModPackage>>(StringComparer.OrdinalIgnoreCase);
        var files = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in overlaps)
        {
            var winner = Of(entry).Winner;
            foreach (var mod in entry.ProvidedBy)
            {
                files.TryAdd(mod.Id, mod.Assets.Select(a => a.GamePath).Distinct(StringComparer.OrdinalIgnoreCase).Count());
                if (winner is null)
                {
                    unsure[mod.Id] = unsure.GetValueOrDefault(mod.Id) + 1;
                }
                else if (!winner.Id.Equals(mod.Id, StringComparison.OrdinalIgnoreCase))
                {
                    lost[mod.Id] = lost.GetValueOrDefault(mod.Id) + 1;
                    if (!winners.TryGetValue(mod.Id, out var list)) winners[mod.Id] = list = [];
                    if (!list.Exists(w => w.Id == winner.Id)) list.Add(winner);
                }
            }
        }
        return lost.Keys.Union(unsure.Keys, StringComparer.OrdinalIgnoreCase).ToDictionary(
            id => id,
            id => new ModLosses(lost.GetValueOrDefault(id), (IReadOnlyList<ModPackage>?)winners.GetValueOrDefault(id) ?? [], unsure.GetValueOrDefault(id), files[id]),
            StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>"A", "A e B", "A, B e C".</summary>
    public static string NamesOf(IEnumerable<ModPackage> mods)
    {
        var names = mods.Select(m => m.Name).ToList();
        return names.Count <= 1 ? string.Concat(names) : string.Join(", ", names.Take(names.Count - 1)) + " e " + names[^1];
    }

    /// <summary>Por que a regra medida não vale para este mod nestes arquivos; nulo se vale.</summary>
    private static string? DoubtAbout(ModPackage mod, IReadOnlyCollection<string> files)
    {
        if (mod.Kind == ModKind.LogicMod) return $"o {mod.Name} fica em LogicMods, e o teste no jogo só mediu mods de ~mods";
        if (mod.Kind != ModKind.Zen) return $"o {mod.Name} não tem container (.utoc), e o teste no jogo só mediu mods com container";
        if (!mod.Name.EndsWith("_P", StringComparison.OrdinalIgnoreCase)) return $"o nome do {mod.Name} não termina em _P, e o teste no jogo só mediu paks com esse final";
        if (Numbered().IsMatch(mod.Name)) return $"o {mod.Name} tem um número antes do _P, o que muda a prioridade dele de um jeito que o teste no jogo não mediu";
        var loose = mod.Assets.FirstOrDefault(a => a.PackageId is null && files.Contains(a.GamePath, StringComparer.OrdinalIgnoreCase));
        return loose is null ? null : $"o {mod.Name} traz {GamePath.ShortName(loose.GamePath)} no .pak, fora do container, e o teste no jogo só mediu arquivos de container";
    }

    /// <summary>Caminho do pak a partir de <c>Paks</c>, como o jogo o ordena: <c>~mods/ESE-Shield/ESE-Shield_P.pak</c>.</summary>
    private static string PathOf(ModPackage mod) => $"~mods/{mod.Id}.pak";

    /// <returns>Negativo se o caminho <paramref name="a"/> vem antes, positivo se vem depois, zero se não dá para saber.</returns>
    private static int Compare(string a, string b)
    {
        var signs = Orderings.Select(o => Math.Sign(o(a, b))).Distinct().ToList();
        if (signs.Count != 1 || signs[0] == 0) return 0;
        // O teste usou letras sem acento. Fora do ASCII, nem a conversão de maiúsculas é igual em toda parte.
        var (x, y) = (a.ToLowerInvariant(), b.ToLowerInvariant());
        var at = 0;
        while (at < x.Length && at < y.Length && x[at] == y[at]) at++;
        return at < x.Length && at < y.Length && (!char.IsAscii(x[at]) || !char.IsAscii(y[at])) ? 0 : signs[0];
    }

    /// <summary>Pasta por pasta, como o Windows as lista: cada nome comparado sem diferenciar maiúsculas, como no NTFS.</summary>
    private static int ByFolder(string a, string b)
    {
        string[] x = a.Split('/'), y = b.Split('/');
        for (var i = 0; i < Math.Min(x.Length, y.Length); i++)
        {
            var order = string.CompareOrdinal(x[i].ToUpperInvariant(), y[i].ToUpperInvariant());
            if (order != 0) return order;
        }
        return x.Length.CompareTo(y.Length);
    }

    // A UE 4.26 dá a "Nome_2_P" uma prioridade maior que a dos paks sem número, seja qual for o nome.
    [GeneratedRegex(@"_\d+_P$", RegexOptions.IgnoreCase)]
    private static partial Regex Numbered();
}

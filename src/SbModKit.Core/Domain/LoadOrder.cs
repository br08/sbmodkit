using System.Globalization;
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
/// Qual mod vale quando vários trazem o mesmo arquivo, como os testes 1 e 11 do roteiro mostraram no jogo
/// (docs/tasks/F0_FERRAMENTAS.md):
/// <list type="number">
/// <item>um pak com número antes do <c>_P</c> passa na frente dos outros, e o maior número vale;</item>
/// <item>depois vêm os que terminam em <c>_P</c>, e por último os sem esse final;</item>
/// <item>entre iguais, vale o pak cujo caminho inteiro, a partir de <c>Paks</c>, vem primeiro, caractere por caractere.</item>
/// </list>
/// Um asset só vale se está num container. Os arquivos soltos no <c>.pak</c>, como textos e <c>.ini</c>, seguem a ordem
/// contrária: entre iguais, vale o último. O que nenhum teste mediu continua como "não dá para saber".
/// </summary>
public static partial class LoadOrder
{
    /// <summary>A regra em poucas palavras, para completar "o jogo usa só a versão de um dos mods: ".</summary>
    public const string Rule = "a do que vem primeiro em ordem alfabética, pela pasta e pelo nome do arquivo; um número antes do _P, como em Nome_2_P, passa na frente";

    /// <summary>Quem vale num arquivo que mais de um mod traz.</summary>
    public static Precedence Of(AssetEntry entry) => Of(entry.ProvidedBy, [entry.GamePath]);

    /// <summary>Quem vale nos arquivos dados, que todos os mods dados trazem.</summary>
    public static Precedence Of(IReadOnlyList<ModPackage> mods, IReadOnlyCollection<string> files)
    {
        if (mods.Count <= 1) return new Precedence(mods.FirstOrDefault(), null);
        if (files.Count == 0) return First(mods, reversed: false);
        var (inContainer, loose) = (new List<string>(), new List<string>());
        foreach (var file in files) (IsPackage(mods, file) ? inContainer : loose).Add(file);
        var packages = inContainer.Select(f => OfPackage(mods, f)).Distinct().ToList();
        if (packages.Count > 1) return packages.Find(p => p.Winner is null) ?? Precedence.Unknown("em alguns desses arquivos vale um, e em outros, outro");
        if (loose.Count == 0) return packages[0];
        var last = First(mods, reversed: true);
        if (packages.Count == 0 || packages[0].Winner is null) return packages.Count == 0 ? last : packages[0];
        if (last.Winner is null || ReferenceEquals(last.Winner, packages[0].Winner)) return last;
        return Precedence.Unknown($"nos assets vale o {packages[0].Winner!.Label}, e nos arquivos soltos no .pak, como {GamePath.ShortName(loose[0])}, o {last.Winner.Label}");
    }

    /// <summary>Um asset da Unreal, e não um arquivo solto, como um <c>.ini</c>.</summary>
    private static bool IsPackage(IReadOnlyList<ModPackage> mods, string file) =>
        mods.SelectMany(m => m.Assets).Where(a => a.GamePath.Equals(file, StringComparison.OrdinalIgnoreCase)).All(a => a.PackageId is not null || GamePath.IsAssetFile(a.FilePath))
        || mods.Any(m => Contains(m, file));

    /// <summary>O mod traz este asset no container, onde o jogo o lê.</summary>
    private static bool Contains(ModPackage mod, string file) => mod.Assets.Any(a => a.PackageId is not null && a.GamePath.Equals(file, StringComparison.OrdinalIgnoreCase));

    private static Precedence OfPackage(IReadOnlyList<ModPackage> mods, string file)
    {
        // No teste 11, um asset num pak sem container perdeu para o de container e, sozinho, nem foi lido.
        var readable = mods.Where(m => Contains(m, file)).ToList();
        return readable.Count == 0
            ? Precedence.Unknown($"nenhum deles traz {GamePath.ShortName(file)} num container (.utoc), e no teste o jogo não leu um asset fora de um")
            : First(readable, reversed: false);
    }

    /// <param name="reversed">Vale o último, e não o primeiro, como nos arquivos soltos no <c>.pak</c>.</param>
    private static Precedence First(IReadOnlyList<ModPackage> mods, bool reversed)
    {
        if (mods.Count == 1) return new Precedence(mods[0], null);
        var ranks = new Dictionary<ModPackage, (int Level, bool IsDecimal)>(ReferenceEqualityComparer.Instance);
        foreach (var mod in mods)
        {
            if (RankOf(mod.Name) is not { } rank) return Precedence.Unknown($"o {mod.Name} tem antes do _P um número num formato que o teste no jogo não mediu");
            ranks[mod] = rank;
        }
        if (reversed && ranks.Values.Select(r => r.Level).Distinct().Count() > 1)
        {
            return Precedence.Unknown("nos arquivos soltos no .pak, o teste no jogo só comparou nomes com o mesmo final, e os destes diferem no _P ou num número antes dele");
        }
        var top = ranks.Values.Max(r => r.Level);
        // "1.3" passou na frente de um nome sem número, mas não foi comparado com outro número.
        if (top > 1 && ranks.Values.Count(r => r.Level > 1) > 1 && ranks.FirstOrDefault(r => r.Value.IsDecimal).Key is { } point)
        {
            return Precedence.Unknown($"o número antes do _P no {point.Name} tem um ponto, e o teste no jogo não o comparou com outro número");
        }
        var best = mods.Where(m => ranks[m].Level == top).ToList();
        var winner = best.Find(m => best.TrueForAll(o => ReferenceEquals(o, m) || (Compare(PathOf(m), PathOf(o)) is { } order && (reversed ? order > 0 : order < 0))));
        return winner is null
            ? Precedence.Unknown("os nomes diferem num caractere que o teste no jogo não mediu, como um ideograma")
            : new Precedence(winner, null);
    }

    /// <summary>
    /// O pacote como ele ficaria depois de instalado, para comparar com os mods que continuam ligados.
    /// </summary>
    /// <param name="folder">A pasta em que ele fica, a partir de <c>~mods</c>; nula para uma com o nome dele.</param>
    public static ModPackage Installed(BuildManifest manifest, string? folder = null) => new()
    {
        Id = $"{folder ?? manifest.Package}/{manifest.Package}",
        Name = manifest.Package,
        Folder = folder ?? manifest.Package,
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
        var names = mods.Select(m => m.Label).ToList();
        return names.Count <= 1 ? string.Concat(names) : string.Join(", ", names.Take(names.Count - 1)) + " e " + names[^1];
    }

    /// <summary>
    /// O que o final do nome vale: 0 sem <c>_P</c>, 1 com ele, e mais que isso com um número antes dele. Nulo se o número
    /// está num formato que nenhum teste mediu.
    /// </summary>
    private static (int Level, bool IsDecimal)? RankOf(string name)
    {
        if (!name.EndsWith("_P", StringComparison.OrdinalIgnoreCase)) return (0, false);
        var number = name[..^2];
        number = number[(number.LastIndexOf('_') + 1)..];
        if (number.Length == name.Length - 2 || !Numeric().IsMatch(number)) return (1, false);
        if (Measured().Match(number) is not { Success: true } match) return null;
        var whole = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        var isDecimal = match.Groups[2].Success;
        // O 0 não conta como número. Com ponto, só se mediu um maior que 1.
        return whole > 0 ? (whole + 1, isDecimal) : isDecimal ? null : (1, false);
    }

    /// <summary>Caminho do pak a partir de <c>Paks</c>, como o jogo o ordena: <c>~mods/ESE-Shield/ESE-Shield_P.pak</c>.</summary>
    private static string PathOf(ModPackage mod) => (mod.Kind == ModKind.LogicMod ? mod.Id : $"~mods/{mod.Id}") + ".pak";

    /// <summary>
    /// O caminho inteiro, caractere por caractere, sem diferenciar maiúsculas nas letras sem acento. As acentuadas vêm
    /// depois de todas as outras e diferenciam maiúsculas: <c>É</c> vem antes de <c>á</c>.
    /// </summary>
    /// <returns>Negativo se <paramref name="a"/> vem antes, positivo se vem depois, nulo se não dá para saber.</returns>
    private static int? Compare(string a, string b)
    {
        var at = 0;
        while (at < a.Length && at < b.Length && Lower(a[at]) == Lower(b[at])) at++;
        if (at == a.Length || at == b.Length) return a.Length == b.Length ? null : a.Length.CompareTo(b.Length);
        return a[at] > LastMeasured || b[at] > LastMeasured ? null : Lower(a[at]).CompareTo(Lower(b[at]));

        static char Lower(char c) => char.IsAsciiLetterUpper(c) ? char.ToLowerInvariant(c) : c;
    }

    /// <summary>O fim do Latin-1, que tem as letras do português.</summary>
    private const char LastMeasured = '\u00FF';

    // O que a UE 4.26 aceita como número: um sinal e um ponto, os dois opcionais.
    [GeneratedRegex(@"^[+-]?(?=.*\d)\d*\.?\d*$")]
    private static partial Regex Numeric();

    [GeneratedRegex(@"^(\d{1,6})(\.\d+)?$")]
    private static partial Regex Measured();
}

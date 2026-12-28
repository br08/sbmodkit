using System.Text.Json.Serialization;

namespace SbModKit.Core.Domain;

public enum ModKind
{
    /// <summary>Trio IoStore <c>.utoc/.ucas/.pak</c> em <c>~mods</c>.</summary>
    Zen,
    /// <summary>Só um <c>.pak</c>, sem IoStore.</summary>
    LegacyPak,
    /// <summary>Blueprint carregado pelo BPModLoader do UE4SS.</summary>
    LogicMod,
    Ue4ssLua,
    CpsPlugin,
    DllProxy,
}

/// <summary>Identidade de uma versão do jogo.</summary>
/// <param name="Id">SHA-256 dos <c>pakchunk*.utoc</c> e do executável.</param>
/// <param name="CompiledAt">
/// Data de compilação gravada no executável. A data do arquivo em disco não serve: ela muda
/// conforme o jogo foi copiado ou baixado.
/// </param>
public sealed record GameBuild(string Id, DateTimeOffset CompiledAt)
{
    [JsonIgnore]
    public string ShortId => Id[..12];
}

/// <summary>Arquivo baixado que deu origem a um mod instalado.</summary>
/// <param name="PublishedAt">Data de publicação, tirada do nome do arquivo ou do que há nele.</param>
public sealed record SourceArchive(string FileName, DateTimeOffset? PublishedAt, int? NexusId)
{
    /// <summary>O nome do mod na página do Nexus; nulo se não se sabe qual é a página.</summary>
    public string? PageName { get; init; }
}

/// <summary>Asset (ou arquivo solto, como um ini) que um mod traz.</summary>
/// <param name="PackageId">ID do pacote no container Zen; nulo em paks legacy.</param>
/// <param name="ClassIsGuess">A classe foi estimada pelo nome, sem abrir o asset.</param>
/// <param name="ContentHash">Igual em dois mods que trazem exatamente o mesmo arquivo; nulo se não se sabe.</param>
public sealed record ProvidedAsset(
    string GamePath,
    string FilePath,
    ulong? PackageId,
    string AssetClass,
    bool ClassIsGuess,
    long Size,
    bool HasBulkData,
    string? ContentHash = null);

public sealed record ModPackage
{
    /// <summary>O <see cref="EnabledSource"/> de um mod que não está na pasta do jogo.</summary>
    public static Message NotInstalled { get; } = Message.Of("not part of the installation");

    /// <summary>O <see cref="EnabledSource"/> de um mod que está em <c>~mods_disabled</c>.</summary>
    public static Message InDisabledFolder { get; } = Message.Raw("~mods_disabled");

    /// <summary>Caminho relativo à pasta do tipo, sem extensão: <c>ESE-Shield/ESE-Shield_P</c>.</summary>
    public required string Id { get; init; }

    /// <summary>O nome dos arquivos, sem extensão. É por ele que o jogo decide qual mod vale.</summary>
    public required string Name { get; init; }

    /// <summary>O nome na página do Nexus; nulo se não se sabe de que página ele veio.</summary>
    [JsonIgnore]
    public string? PageName => Archive?.PageName;

    /// <summary>O nome que o usuário deu; nulo se ele não deu nenhum.</summary>
    public string? CustomName { get; init; }

    /// <summary>O nome que o usuário deu ou, sem ele, o da página; nulo se só há o do arquivo.</summary>
    [JsonIgnore]
    public string? KnownName => CustomName ?? PageName;

    /// <summary>Nenhum outro mod da instalação tem o mesmo <see cref="KnownName"/>, então ele basta para saber qual é.</summary>
    [JsonIgnore]
    public bool IsOnlyOfName { get; init; }

    /// <summary>O nome para o alto de uma lista, em que o do arquivo aparece embaixo.</summary>
    [JsonIgnore]
    public string Title => KnownName ?? Name;

    /// <summary>O nome para uma frase: o de <see cref="Title"/>, com o do arquivo junto se só ele não diz qual é.</summary>
    [JsonIgnore]
    public string Label => KnownName is null || IsOnlyOfName ? Title : $"{KnownName} ({Name})";

    /// <summary>Pasta em disco.</summary>
    public required string Folder { get; init; }

    public required ModKind Kind { get; init; }

    public required IReadOnlyList<string> Files { get; init; }

    /// <summary>
    /// Impressão digital do conteúdo. No trio Zen vem do <c>.utoc</c>, que já guarda o hash de cada
    /// chunk, então não é preciso ler centenas de MB a cada varredura.
    /// </summary>
    public required string Fingerprint { get; init; }

    public bool Enabled { get; init; } = true;

    /// <summary>De onde saiu a informação de ligado/desligado, por exemplo <c>mods.txt</c>.</summary>
    public Message? EnabledSource { get; init; }

    public Message? Detail { get; init; }

    public SourceArchive? Archive { get; init; }

    /// <summary>O que o SBModKit fez para gerá-lo, segundo o manifesto que anda com ele; nulo se não é um pacote daqui.</summary>
    public PackageKind? GeneratedAs { get; init; }

    /// <summary>Os mods de que o SBModKit o fez, segundo o mesmo manifesto; vazio se não é um pacote daqui.</summary>
    public IReadOnlyList<PackageInput> MadeFrom { get; init; } = [];

    public IReadOnlyList<ProvidedAsset> Assets { get; init; } = [];

    /// <summary>A configuração e as teclas de um mod do UE4SS; nula nos outros tipos.</summary>
    public ScriptConfig? Config { get; init; }

    /// <summary>Só trios Zen e paks legacy de <c>~mods</c> podem ser editados e mesclados.</summary>
    public bool IsMergeable => Kind is ModKind.Zen or ModKind.LegacyPak;

    /// <summary>
    /// Está em <c>~mods_disabled</c>, mas sem <c>.disabled</c> no nome. O jogo procura <c>.pak</c> em todas as subpastas de
    /// <c>Paks</c> e provavelmente ainda o carrega.
    /// </summary>
    public bool IsStillLoaded => IsMergeable && !Enabled && EnabledSource == InDisabledFolder && Pak is not null;

    /// <summary>
    /// Pode ser ligado e desligado pelo programa: um pak inteiro de <c>~mods</c> ou <c>~mods_disabled</c>. De um trio a que
    /// falta um arquivo, o jogo não carrega nada.
    /// </summary>
    public bool CanToggle
    {
        get
        {
            bool Has(string extension) => Files.Any(f => GameLayout.ActiveName(f).EndsWith(extension, StringComparison.OrdinalIgnoreCase));
            return IsMergeable && EnabledSource != NotInstalled && Has(".pak") && Has(".utoc") == Has(".ucas");
        }
    }

    /// <summary>Vem com o UE4SS e faz parte dele, como o BPModLoaderMod, que carrega os mods de LogicMods.</summary>
    [JsonIgnore]
    public bool IsPartOfLoader { get; init; }

    /// <summary>
    /// Pode ser apagado pelo programa: está na instalação, ligado, desligado ou incompleto. As DLLs ficam de fora, porque são
    /// elas que carregam o UE4SS e o CPS, assim como os scripts que vêm com o UE4SS.
    /// </summary>
    [JsonIgnore]
    public bool CanDelete => EnabledSource != NotInstalled && Files.Count > 0 && Kind != ModKind.DllProxy && !IsPartOfLoader;

    public string? Utoc => Files.FirstOrDefault(f => f.EndsWith(".utoc", StringComparison.OrdinalIgnoreCase));

    public string? Pak => Files.FirstOrDefault(f => f.EndsWith(".pak", StringComparison.OrdinalIgnoreCase));
}

/// <summary>Um asset e todos os mods que o fornecem.</summary>
public sealed record AssetEntry(string GamePath, string AssetClass, bool ClassIsGuess, IReadOnlyList<ModPackage> ProvidedBy);

/// <param name="Subject">Arquivo ou mod a que o aviso se refere.</param>
public sealed record ScanWarning(string Subject, Message Message);

public sealed record Inventory(
    GameLayout Game,
    GameBuild Build,
    IReadOnlyList<ModPackage> Mods,
    IReadOnlyList<ScanWarning> Warnings)
{
    /// <summary>
    /// Matriz de sobreposição: assets fornecidos por mais de um mod ligado. Dois mods na mesma
    /// linha não são um conflito por si só; quer dizer que, sem merge, só um deles tem efeito.
    /// </summary>
    public IReadOnlyList<AssetEntry> Overlaps() => OverlapsOf(Mods.Where(m => m.Enabled));

    /// <summary>
    /// Assets que mais de um dos mods dados traz, de qualquer tipo: os de LogicMods também contam. É a mesma
    /// regra da contagem na lista de mods e da tela de arquivos em comum.
    /// </summary>
    public static IReadOnlyList<AssetEntry> OverlapsOf(IEnumerable<ModPackage> mods) =>
    [
        .. mods
            .SelectMany(m => m.Assets.Select(a => (Mod: m, Asset: a)))
            // Containers Zen identificam o pacote por ID; em paks legacy sobra o caminho.
            .GroupBy(x => x.Asset.GamePath, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Asset: g.First().Asset, Exact: g.FirstOrDefault(x => !x.Asset.ClassIsGuess).Asset, Mods: g.Select(x => x.Mod).DistinctBy(m => m.Id).ToList()))
            .Where(x => x.Mods.Count > 1)
            .Select(x => new AssetEntry(x.Asset.GamePath, (x.Exact ?? x.Asset).AssetClass, x.Exact is null, x.Mods))
            .OrderBy(e => e.GamePath, StringComparer.OrdinalIgnoreCase),
    ];

    /// <summary>As teclas que mais de um mod ligado do UE4SS usa, com os mesmos modificadores.</summary>
    public IReadOnlyList<KeyClash> KeyClashes() => KeyClashesOf(Mods.Where(m => m.Enabled));

    public static IReadOnlyList<KeyClash> KeyClashesOf(IEnumerable<ModPackage> mods) =>
    [
        .. mods
            .Where(m => m.Config is not null)
            .SelectMany(m => m.Config!.KnownKeys.DistinctBy(k => k.Identity).Select(k => (Mod: m, Key: k)))
            .GroupBy(x => x.Key.Identity)
            .Select(g => new KeyClash(g.First().Key, [.. g.Select(x => x.Mod).DistinctBy(m => m.Id)]))
            .Where(c => c.Mods.Count > 1)
            .OrderBy(c => c.Key.Text, StringComparer.OrdinalIgnoreCase),
    ];

    /// <summary>Procura mods por nome ou ID e, se nenhum tem esse, pelo nome que o usuário deu ou pelo da página; aceita um trecho se ele não for ambíguo.</summary>
    public IReadOnlyList<ModPackage> Find(string query) => Find(Mods, query);

    public static IReadOnlyList<ModPackage> Find(IEnumerable<ModPackage> mods, string query)
    {
        static string Normalize(string s) => s.Replace('\\', '/').Trim('/');
        var wanted = Normalize(query);
        foreach (var match in (Func<ModPackage, bool>[])
                 [
                     m => m.Id.Equals(wanted, StringComparison.OrdinalIgnoreCase),
                     m => m.Name.Equals(wanted, StringComparison.OrdinalIgnoreCase) || m.Name.Equals(wanted + "_P", StringComparison.OrdinalIgnoreCase),
                     m => m.Id.Contains(wanted, StringComparison.OrdinalIgnoreCase),
                     m => query.Trim().Equals(m.CustomName, StringComparison.OrdinalIgnoreCase),
                     m => query.Trim().Equals(m.PageName, StringComparison.OrdinalIgnoreCase),
                     m => m.CustomName?.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase) == true || m.PageName?.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase) == true,
                 ])
        {
            var found = mods.Where(match).ToList();
            if (found.Count > 0) return found;
        }
        return [];
    }
}

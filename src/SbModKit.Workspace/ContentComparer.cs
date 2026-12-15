using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Core.Values;
using SbModKit.Merge;
using SbModKit.Toolchain;

namespace SbModKit.Workspace;

/// <summary>
/// Compara pelo conteúdo um arquivo que mais de um mod traz, sem abri-lo. É o que sobra para os mods que não
/// dá para mesclar, como os de LogicMods: neles não há valores para juntar, só a pergunta "é o mesmo arquivo?".
/// </summary>
/// <param name="extract">Extrai assets de um mod e devolve o caminho local de cada um, como o <see cref="ModAssetStore"/>.</param>
internal sealed class ContentComparer(
    Func<ModPackage, IReadOnlyCollection<ProvidedAsset>, CancellationToken, Task<IReadOnlyDictionary<string, string>>> extract,
    IFileHasher hasher)
{
    /// <param name="inGame">Diz se o jogo tem o asset. Um arquivo que só os mods trazem não tem versão do jogo para manter.</param>
    /// <returns>
    /// Por asset, um resultado no formato do merge: uma mudança aceita de todos, se o arquivo é o mesmo em todos, ou
    /// um conflito com um lado por versão do arquivo.
    /// </returns>
    public async Task<IReadOnlyDictionary<string, MergeOutcome>> CompareAsync(IReadOnlyList<AssetEntry> entries, Func<string, bool> inGame, CancellationToken cancellation)
    {
        // O container guarda o hash de cada pedaço; com ele, nem é preciso extrair. Sem ele em algum dos mods, a
        // comparação é pelos bytes extraídos de todos, porque os dois tipos de hash não se comparam entre si.
        var byBytes = entries.Where(e => e.ProvidedBy.Any(m => AssetOf(m, e.GamePath)?.ContentHash is null)).ToList();
        var bytes = await HashExtractedAsync(byBytes, cancellation);
        var outcomes = new Dictionary<string, MergeOutcome>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            var extracted = byBytes.Contains(entry);
            var versions = entry.ProvidedBy
                .Select(m => (m.Id, extracted ? bytes.GetValueOrDefault((m.Id, entry.GamePath)) : AssetOf(m, entry.GamePath)?.ContentHash))
                .ToList();
            outcomes[entry.GamePath] = OutcomeOf(entry.GamePath, inGame(entry.GamePath), versions);
        }
        return outcomes;
    }

    /// <param name="versions">O conteúdo que cada mod traz; nulo se não se sabe.</param>
    internal static MergeOutcome OutcomeOf(string gamePath, bool inGame, IReadOnlyList<(string Mod, string? Content)> versions)
    {
        Change ChangeOf(string? content) => new()
        {
            Path = new EntryPath(gamePath),
            Kind = inGame ? ChangeKind.Modified : ChangeKind.Added,
            Value = content is null ? null : new ScalarNode(ScalarType.Bytes, content),
        };

        if (versions.All(v => v.Content is not null) && versions.Select(v => v.Content).Distinct(StringComparer.Ordinal).Count() == 1)
        {
            return new MergeOutcome([new MergedChange(ChangeOf(versions[0].Content), [.. versions.Select(v => v.Mod)])], []);
        }
        // Quem traz o mesmo conteúdo fica do mesmo lado; um mod de conteúdo desconhecido fica sozinho.
        var sides = new List<ConflictSide>();
        foreach (var same in versions.GroupBy(v => v.Content ?? "?" + v.Mod, StringComparer.Ordinal))
        {
            var change = ChangeOf(same.First().Content);
            sides.Add(new ConflictSide { Mods = [.. same.Select(v => v.Mod)], Value = change.Value, Changes = [change] });
        }
        return new MergeOutcome([], [new Conflict(new EntryPath(gamePath), null, sides) { CanKeepVanilla = inGame }]);
    }

    private async Task<Dictionary<(string Mod, string GamePath), string>> HashExtractedAsync(IReadOnlyList<AssetEntry> entries, CancellationToken cancellation)
    {
        var hashes = new Dictionary<(string, string), string>();
        foreach (var mod in entries.SelectMany(e => e.ProvidedBy).DistinctBy(m => m.Id))
        {
            var assets = entries.Where(e => e.ProvidedBy.Any(m => m.Id == mod.Id)).Select(e => AssetOf(mod, e.GamePath)).OfType<ProvidedAsset>().ToList();
            IReadOnlyDictionary<string, string> files;
            try
            {
                files = await extract(mod, assets, cancellation);
            }
            catch (Exception e) when (e is ToolchainException or IOException)
            {
                // O conteúdo deste mod fica desconhecido, e a tela diz que não deu para comparar.
                continue;
            }
            foreach (var (gamePath, file) in files) hashes[(mod.Id, gamePath)] = await HashAsync(file, cancellation);
        }
        return hashes;
    }

    /// <summary>Um asset extraído são até três arquivos: o .uasset (ou .umap), o .uexp e o .ubulk.</summary>
    private async Task<string> HashAsync(string file, CancellationToken cancellation)
    {
        string[] parts = Path.GetExtension(file).ToLowerInvariant() is ".uasset" or ".umap"
            ? [file, Path.ChangeExtension(file, ".uexp"), Path.ChangeExtension(file, ".ubulk")]
            : [file];
        var hashes = new List<string>();
        foreach (var part in parts.Where(File.Exists)) hashes.Add($"{Path.GetExtension(part).ToLowerInvariant()}:{await hasher.Sha256Async(part, cancellation)}");
        return "bytes:" + string.Join('+', hashes);
    }

    private static ProvidedAsset? AssetOf(ModPackage mod, string gamePath) =>
        mod.Assets.FirstOrDefault(a => a.GamePath.Equals(gamePath, StringComparison.OrdinalIgnoreCase));
}

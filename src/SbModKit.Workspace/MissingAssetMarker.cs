using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Knowledge;
using SbModKit.Toolchain;

namespace SbModKit.Workspace;

/// <summary>
/// Marca as mudanças que citam um asset, como um show de skill, que não existe no jogo nem no próprio mod:
/// o jogo não acha o que a célula aponta, e quase sempre é engano do autor. Se o asset só existe em outro
/// mod instalado, não é engano, e sim dependência: vira um aviso. Roda depois do <see cref="StaleMarker"/>
/// e, como ele, fora do cache dos diffs, porque depende dos outros mods instalados.
/// </summary>
/// <param name="installed">Os mods instalados, se já foram lidos; vazio se não.</param>
public sealed class MissingAssetMarker(AssetReferenceFinder finder, VanillaPaks vanilla, Func<IReadOnlyList<ModPackage>> installed)
{
    private const int MaxNames = 3;

    public async Task<ModDiff> MarkAsync(ModPackage mod, ModDiff diff, CancellationToken cancellation = default)
    {
        if (!diff.Assets.Any(Applies)) return diff;
        var index = await vanilla.GetIndexAsync(cancellation);
        var own = mod.Assets.Select(a => a.GamePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, ModPackage>? others = null;
        bool InGame(string path) => index.FilePathOf(path) is not null;
        ModPackage? ProviderOf(string path)
        {
            others ??= installed()
                .Where(m => m.Enabled && !m.Id.Equals(mod.Id, StringComparison.OrdinalIgnoreCase) && m.Fingerprint != mod.Fingerprint)
                .SelectMany(m => m.Assets.Select(a => (a.GamePath, Mod: m)))
                .GroupBy(a => a.GamePath, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().Mod, StringComparer.OrdinalIgnoreCase);
            return others.GetValueOrDefault(path);
        }

        var assets = new List<AssetDiff>(diff.Assets.Count);
        foreach (var asset in diff.Assets)
        {
            if (!Applies(asset))
            {
                assets.Add(asset);
                continue;
            }
            var table = GamePath.ShortName(asset.GamePath);
            var changes = new List<Change>(asset.Changes.Count);
            var dependencies = new List<(ModPackage Mod, AssetReference Reference)>();
            foreach (var change in asset.Changes)
            {
                // Tabela velha comprovada explica a mudança melhor do que a citação; o palpite pelo tema, não.
                if (change.Suspicion is { Reason: not SuspicionReason.OffTheme })
                {
                    changes.Add(change);
                    continue;
                }
                var missing = new List<AssetReference>();
                foreach (var reference in finder.Added(change).Where(r => !InGame(r.GamePath) && !own.Contains(r.GamePath)))
                {
                    if (ProviderOf(reference.GamePath) is { } provider) dependencies.Add((provider, reference));
                    else missing.Add(reference);
                }
                changes.Add(missing.Count == 0 ? change : change with { Suspicion = Suspect(table, change, missing, InGame) });
            }
            var warnings = dependencies.GroupBy(d => d.Mod.Id, StringComparer.OrdinalIgnoreCase).Select(g => Dependency(g.First().Mod, [.. g.Select(d => d.Reference)])).ToList();
            assets.Add(asset with { Changes = changes, Warnings = warnings.Count == 0 ? asset.Warnings : [.. asset.Warnings, .. warnings] });
        }
        return diff with { Assets = assets };
    }

    private bool Applies(AssetDiff asset) => asset.Kind == AssetDiffKind.Values && asset.Changes.Count > 0 && finder.Knows(GamePath.ShortName(asset.GamePath));

    private Suspicion Suspect(string table, Change change, IReadOnlyList<AssetReference> missing, Func<string, bool> inGame)
    {
        var names = missing.Select(r => AssetReferenceFinder.Display(r.GamePath)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var detail = $"Aponta para {Noun(missing.All(r => r.IsShow), names.Count)} {List(names)}, que não {(names.Count == 1 ? "existe" : "existem")} no jogo nem no mod.";
        // O jogo também pode citar, no mesmo lugar, algo que não existe; aí o mod não piora nada.
        var before = finder.In(table, change.Path.Field, change.Vanilla).Where(r => !inGame(r.GamePath)).ToList();
        if (before.Count > 0)
        {
            var old = before.Select(r => AssetReferenceFinder.Display(r.GamePath)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            detail += $" O jogo também aponta aqui para {(before.All(r => r.IsShow) ? "um show" : "um arquivo")} que não existe: {List(old)}.";
        }
        return new Suspicion(SuspicionReason.MissingAsset, detail, missing[0].GamePath);
    }

    private static string Dependency(ModPackage provider, IReadOnlyList<AssetReference> references)
    {
        var names = references.Select(r => AssetReferenceFinder.Display(r.GamePath)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var noun = references.All(r => r.IsShow) ? (names.Count == 1 ? "um show" : $"{names.Count} shows") : (names.Count == 1 ? "um arquivo" : $"{names.Count} arquivos");
        return $"Cita {noun} que só {(names.Count == 1 ? "existe" : "existem")} em {provider.Label} ({List(names)}). Sem esse mod instalado, o jogo não {(names.Count == 1 ? "o" : "os")} acha.";
    }

    private static string Noun(bool shows, int count) => (shows, count == 1) switch
    {
        (true, true) => "o show",
        (true, false) => "os shows",
        (false, true) => "o arquivo",
        (false, false) => "os arquivos",
    };

    private static string List(IReadOnlyList<string> names) =>
        string.Join(", ", names.Take(MaxNames)) + (names.Count > MaxNames ? $" e mais {names.Count - MaxNames}" : "");
}

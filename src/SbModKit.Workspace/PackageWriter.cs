using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Edit;
using SbModKit.Toolchain;

namespace SbModKit.Workspace;

/// <summary>O que vai num pacote, antes de virar arquivo.</summary>
internal sealed record PackagePlan
{
    /// <summary>O dos arquivos, já com o final <c>_P</c>.</summary>
    public required string Name { get; init; }

    /// <summary>O que o usuário digitou, para o pacote aparecer com ele; nulo se é o dos arquivos.</summary>
    public string? Title { get; init; }

    public required PackageKind Kind { get; init; }

    public required IReadOnlyList<ModPackage> Inputs { get; init; }

    /// <summary>Mudanças aceitas e os mods de que vêm. Um valor digitado não vem de mod nenhum.</summary>
    public required IReadOnlyList<(Change Change, IReadOnlyList<ModPackage> Mods)> Accepted { get; init; }

    public required IReadOnlyList<Decision> Decisions { get; init; }

    public IReadOnlyList<string> IgnoreSuspect { get; init; } = [];

    public bool KeepBrokenJson { get; init; }

    public IReadOnlyList<ManifestFix> FixedCells { get; init; } = [];
}

/// <summary>Gera o pacote de um plano e o grava junto com o manifesto.</summary>
internal sealed class PackageWriter(PackageBuilder builder, ModAssetStore modAssets, AssetLoader loader, Retoc retoc, IFileHasher hasher)
{
    private static readonly string[] ContainerExtensions = [".utoc", ".ucas", ".pak"];

    /// <summary>Tudo o que um pacote pode ter na pasta dele: o trio e o manifesto.</summary>
    /// <param name="name">O nome já com o final <c>_P</c>.</param>
    public static IEnumerable<string> FilesOf(string directory, string name) =>
        ContainerExtensions.Select(e => name + e).Append(BuildManifest.FileName).Select(f => Path.Combine(directory, f));

    /// <param name="recipe">Manifesto com os dados que não dependem do plano.</param>
    public async Task<BuiltPackage> WriteAsync(PackagePlan plan, BuildManifest recipe, string outputDirectory, CancellationToken cancellation)
    {
        var edited = plan.Accepted.Where(a => a.Change.Path.Export is not null).GroupBy(a => a.Change.Path.Asset, StringComparer.OrdinalIgnoreCase).ToList();
        var whole = plan.Accepted.Where(a => a.Change.Path.Export is null).Select(a => (Mod: a.Mods[0], Asset: a.Mods[0].Assets.First(x => x.GamePath.Equals(a.Change.Path.Asset, StringComparison.OrdinalIgnoreCase)))).ToList();
        var copies = whole.Where(w => GamePath.IsAssetFile(w.Asset.FilePath)).ToList();
        var loose = whole.Except(copies).ToList();

        var content = new PackageContent
        {
            Name = plan.Name,
            Edited = edited.ToDictionary(t => t.Key, IReadOnlyList<Change> (t) => [.. t.Select(a => a.Change)], StringComparer.OrdinalIgnoreCase),
            Copies = [.. (await Task.WhenAll(copies.GroupBy(c => c.Mod).Select(g => SourcesAsync(g.Key, [.. g.Select(c => c.Asset)], cancellation)))).SelectMany(s => s)],
            LooseFiles = [.. (await Task.WhenAll(loose.GroupBy(c => c.Mod).Select(g => LooseFilesAsync(g.Key, [.. g.Select(c => c.Asset)], cancellation)))).SelectMany(s => s)],
            Neighbors = [.. (await Task.WhenAll(copies.Select(c => c.Mod).Distinct().Select(m => modAssets.NeighborContainersAsync(m, cancellation)))).SelectMany(n => n).Distinct(StringComparer.OrdinalIgnoreCase)],
        };
        // Antes de gravar qualquer coisa: se um mod sumiu, o pacote que já está lá continua inteiro, com o manifesto dele.
        var inputs = await Task.WhenAll(plan.Inputs.Select(async m => new ManifestInput(m.Id, m.Fingerprint, m.Archive?.FileName, await RecordAsync(m.Files, cancellation))));
        var directory = Path.Combine(outputDirectory, plan.Name);
        var files = await builder.BuildAsync(content, directory, cancellation);
        var needs = await NeedsAsync(files, [.. copies.Select(c => c.Mod).Distinct()], cancellation);
        // Uma versão anterior do mesmo pacote pode ter tido um container, e esta só o .pak.
        foreach (var old in ContainerExtensions.Select(e => Path.Combine(directory, plan.Name + e)).Except(files)) File.Delete(old);

        var manifest = recipe with
        {
            Package = plan.Name,
            Kind = plan.Kind,
            Inputs = inputs,
            Decisions = plan.Decisions,
            Assets =
            [
                .. edited.Select(t => new ManifestAsset(t.Key, AssetOrigin.Patched, [.. t.SelectMany(a => a.Mods).Select(m => m.Id).Distinct()], t.Count())),
                .. copies.Select(c => new ManifestAsset(c.Asset.GamePath, AssetOrigin.Copied, [c.Mod.Id], 1)),
                .. loose.Select(c => new ManifestAsset(c.Asset.GamePath, AssetOrigin.LooseFile, [c.Mod.Id], 1)),
            ],
            Outputs = await RecordAsync(files, cancellation),
            Needs = needs,
        };
        manifest.Save(Path.Combine(directory, BuildManifest.FileName));
        return new BuiltPackage(directory, files, manifest);
    }

    /// <summary>
    /// Os vizinhos dos mods copiados que têm pacotes que o pacote pronto usa e não traz, na ordem de preferência, até não
    /// faltar nenhum. Quem não aparece aqui não faz falta: o que ele teria já está no pacote, como quando a pele também
    /// entrou nele.
    /// </summary>
    private async Task<IReadOnlyList<ManifestNeed>> NeedsAsync(IReadOnlyList<string> files, IReadOnlyList<ModPackage> copied, CancellationToken cancellation)
    {
        if (files.FirstOrDefault(f => f.EndsWith(".utoc", StringComparison.OrdinalIgnoreCase)) is not { } utoc) return [];
        var around = (await Task.WhenAll(copied.Select(m => modAssets.NeighborsOfAsync(m, cancellation)))).SelectMany(n => n).DistinctBy(n => n.Fingerprint).ToList();
        if (around.Count == 0) return [];
        return PackageNeeds.Find(await retoc.ListAsync(utoc, includeImports: true, cancellation), around);
    }

    private async Task<IReadOnlyList<FileRecord>> RecordAsync(IReadOnlyList<string> files, CancellationToken cancellation) =>
        await Task.WhenAll(files.Order(StringComparer.Ordinal).Select(async f => new FileRecord(Path.GetFileName(f), new FileInfo(f).Length, await hasher.Sha256Async(f, cancellation))));

    private async Task<IReadOnlyList<AssetCopySource>> SourcesAsync(ModPackage mod, IReadOnlyList<ProvidedAsset> assets, CancellationToken cancellation)
    {
        var files = await modAssets.GetAsync(mod, assets, cancellation);
        var imports = mod.Utoc is null
            ? null
            : (await retoc.ListAsync(mod.Utoc, includeImports: true, cancellation)).Where(c => c.IsPackage).ToDictionary(c => c.PackageId!.Value, c => c.ImportedPackages);
        return
        [
            .. assets.Select(asset =>
            {
                // Sem o nome de tudo o que o asset importa, a cópia quebraria no jogo.
                if (!files.TryGetValue(asset.GamePath, out var file) || loader.Load(file).UnresolvedImports.Count > 0)
                {
                    throw new WorkspaceException(Tr($"{GamePath.ShortName(asset.GamePath)}, from {mod.Id}, mentions files that aren't in the game or in another installed mod, and can't be copied to a new package. Leave that mod installed as it is."));
                }
                return new AssetCopySource(asset.GamePath, file, asset.PackageId is { } id ? imports?[id] : null);
            }),
        ];
    }

    private async Task<IReadOnlyList<LooseFile>> LooseFilesAsync(ModPackage mod, IReadOnlyList<ProvidedAsset> assets, CancellationToken cancellation)
    {
        var files = await modAssets.GetAsync(mod, assets, cancellation);
        return [.. assets.Select(a => new LooseFile(a.FilePath, files.GetValueOrDefault(a.GamePath) ?? throw new WorkspaceException(Tr($"Couldn't extract {a.FilePath} from {mod.Id}."))))];
    }
}

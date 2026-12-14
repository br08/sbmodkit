using SbModKit.Core;

namespace SbModKit.Toolchain;

public sealed record ExtractedAsset(string GamePath, string UassetPath);

public sealed record ModExtraction(string LegacyRoot, IReadOnlyList<ExtractedAsset> Assets, IReadOnlyList<string> Errors)
{
    public ExtractedAsset? Find(string gamePath) =>
        Assets.FirstOrDefault(a => a.GamePath.Equals(gamePath, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Extrai assets de um container de mod isolado do jogo.
/// <para>
/// O retoc precisa do <c>global.utoc</c> (nomes das classes) e só abre containers da mesma versão
/// juntos; o jogo usa <c>PartitionSize</c> e os mods usam <c>DirectoryIndex</c>. Além disso, imports
/// Zen são só IDs: sem o pacote importado por perto, o retoc grava <c>UnknownPackage</c>. Por isso a
/// extração acontece numa pasta temporária com três peças: o <c>global</c> reempacotado na versão dos
/// mods, o mod, e um "mini-vanilla" só com os pacotes que o mod importa.
/// </para>
/// </summary>
public sealed class ModExtractor(Retoc retoc, VanillaPaks vanilla, string workDirectory)
{
    public const string ModTocVersion = "DirectoryIndex";

    /// <summary>Aumentar quando o que sai da extração mudar, para que o que já foi extraído não seja reaproveitado.</summary>
    public const int Version = 2;

    private readonly SemaphoreSlim _globalGate = new(1, 1);

    /// <param name="utoc">O <c>.utoc</c> do mod; o <c>.ucas</c> tem de estar ao lado.</param>
    /// <param name="outputDirectory">Raiz da árvore legacy de saída.</param>
    /// <param name="select">Quais pacotes extrair; nulo = todos.</param>
    public async Task<ModExtraction> ExtractAsync(
        string utoc, string outputDirectory, Func<ContainerChunk, bool>? select = null, CancellationToken cancellation = default)
    {
        var chunks = await retoc.ListAsync(utoc, includeImports: true, cancellation);
        var own = chunks.Where(c => c.IsPackage && c.FilePath is not null).ToList();
        var selected = select is null ? own : own.Where(select).ToList();
        Directory.CreateDirectory(outputDirectory);
        if (selected.Count == 0) return new ModExtraction(outputDirectory, [], []);

        Directory.CreateDirectory(workDirectory);
        using var stage = new TempDirectory(workDirectory, "estagio");
        await StageModAsync(utoc, stage.Path, cancellation);
        CopyTrio(await EnsureCompatibleGlobalAsync(cancellation), Path.Combine(stage.Path, "global.utoc"));

        var ownIds = own.Select(c => c.PackageId!.Value).ToHashSet();
        await StageReferencesAsync([.. selected.SelectMany(c => c.ImportedPackages).Where(id => !ownIds.Contains(id)).Distinct()], stage.Path, cancellation);

        using var extracted = new TempDirectory(workDirectory, "legacy");
        var files = selected.Select(c => c.FilePath!).ToList();
        var result = await retoc.ToLegacyAsync(stage.Path, extracted.Path, files, cancellation);

        var assets = new List<ExtractedAsset>();
        var errors = new List<string>(result.Errors);
        foreach (var file in files)
        {
            var source = extracted.Combine(file);
            if (!File.Exists(source))
            {
                errors.Add($"O retoc não extraiu {file}.");
                continue;
            }
            var target = Path.Combine(outputDirectory, file);
            foreach (var part in Directory.EnumerateFiles(Path.GetDirectoryName(source)!, Path.GetFileNameWithoutExtension(source) + ".*"))
            {
                var destination = Path.Combine(Path.GetDirectoryName(target)!, Path.GetFileName(part));
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Move(part, destination, overwrite: true);
            }
            assets.Add(new ExtractedAsset(GamePath.FromFilePath(file), target));
        }
        return new ModExtraction(outputDirectory, assets, errors);
    }

    /// <summary>
    /// <c>global.utoc</c> do jogo reempacotado na versão de TOC dos mods. Os chunks são os mesmos;
    /// só muda a versão no índice.
    /// </summary>
    private async Task<string> EnsureCompatibleGlobalAsync(CancellationToken cancellation)
    {
        var target = Path.Combine(vanilla.StoreDirectory, "global", "global.utoc");
        await _globalGate.WaitAsync(cancellation);
        try
        {
            if (!File.Exists(target)) await ConvertTocAsync(vanilla.GlobalUtoc, target, cancellation);
            return target;
        }
        finally
        {
            _globalGate.Release();
        }
    }

    private async Task StageModAsync(string utoc, string stage, CancellationToken cancellation)
    {
        // Nome neutro: o do mod pode colidir com "global" ou ter caracteres que atrapalhem.
        var target = Path.Combine(stage, "mod_P.utoc");
        var info = await retoc.InfoAsync(utoc, cancellation);
        if (info.TocVersion == ModTocVersion) CopyTrio(utoc, target);
        else await ConvertTocAsync(utoc, target, cancellation);
    }

    private async Task ConvertTocAsync(string sourceUtoc, string targetUtoc, CancellationToken cancellation)
    {
        Directory.CreateDirectory(workDirectory);
        using var work = new TempDirectory(workDirectory, "toc");
        // O unpack-raw faz questão de criar a pasta de saída ele mesmo.
        var raw = work.Combine("chunks");
        await retoc.UnpackRawAsync(sourceUtoc, raw, cancellation);
        var manifest = Path.Combine(raw, "manifest.json");
        var node = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(manifest, cancellation))
            ?? throw new ToolchainException($"O retoc unpack-raw gerou um manifesto vazio para {sourceUtoc}.");
        node["version"] = ModTocVersion;
        await File.WriteAllTextAsync(manifest, node.ToJsonString(), cancellation);

        var packed = work.Combine("convertido.utoc");
        await retoc.PackRawAsync(raw, packed, cancellation);
        CopyTrio(packed, targetUtoc);
    }

    /// <summary>
    /// Empacota os pacotes vanilla que o mod importa, para o retoc conseguir dar nome aos imports.
    /// Só os nomes importam, por isso o bulk data (texturas, malhas) fica de fora.
    /// <para>
    /// O retoc só registra o identificador dos exports públicos. No container do jogo os privados também
    /// têm o seu, e há mods que os importam; por isso aqui todos são marcados como públicos.
    /// </para>
    /// </summary>
    private async Task StageReferencesAsync(IReadOnlyCollection<ulong> packageIds, string stage, CancellationToken cancellation)
    {
        if (packageIds.Count == 0) return;
        var index = await vanilla.GetIndexAsync(cancellation);
        var files = packageIds.Select(index.FilePathOf).OfType<string>().ToList();
        if (files.Count == 0) return;
        await vanilla.EnsureFilesAsync(files, cancellation);

        using var references = new TempDirectory(workDirectory, "refs");
        Parallel.ForEach(files, new ParallelOptions { CancellationToken = cancellation }, file =>
        {
            var source = vanilla.LocalPath(file);
            var target = references.Combine(file);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            AssetLoader.CopyWithPublicExports(source, target);
        });
        await retoc.ToZenAsync(references.Path, Path.Combine(stage, "refs.utoc"), cancellation);
    }

    private static void CopyTrio(string sourceUtoc, string targetUtoc)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(targetUtoc)!);
        // O .utoc vai por último: a presença dele é o que marca a cópia como completa.
        foreach (var extension in (string[])[".ucas", ".utoc"])
        {
            var source = Path.ChangeExtension(sourceUtoc, extension);
            if (!File.Exists(source)) throw new ToolchainException($"Falta {source}: o trio .utoc/.ucas/.pak está incompleto.");
            File.Copy(source, Path.ChangeExtension(targetUtoc, extension), overwrite: true);
        }
    }
}

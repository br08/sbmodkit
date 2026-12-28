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
/// <para>
/// Um mod também pode importar pacotes que o jogo não tem: um traje, por exemplo, usa a pele que está em outro mod. Para
/// esses, quem chama oferece os containers dos mods que os têm, os vizinhos, e eles ficam ao lado do mod na pasta.
/// </para>
/// <para>
/// Sobra o que nenhum mod tem, como a física de uma malha que o autor não incluiu. Para isso, a extração experimenta os
/// nomes que a Unreal dá sozinha a uma física e põe na pasta, só para a extração, uma física do jogo com o nome que deu
/// certo.
/// </para>
/// </summary>
public sealed class ModExtractor(Retoc retoc, VanillaPaks vanilla, string workDirectory)
{
    public const string ModTocVersion = "DirectoryIndex";

    /// <summary>Aumentar quando o que sai da extração mudar, para que o que já foi extraído não seja reaproveitado.</summary>
    public const int Version = 3;

    /// <summary>
    /// Molde dos arquivos com nome descoberto: uma física pequena do jogo, que não importa nada. O import da malha sai com a
    /// classe dele, que é a da física citada. Se a malha também cita um objeto de dentro da física, ele só ganha nome quando
    /// o molde tem um com o mesmo nome, como o <c>SkeletalBodySetup_0</c>.
    /// </summary>
    private const string StandInTemplate = "/Game/Art/Character/NPC/CH_NPC_Drone/Drone_PhysicsAsset";

    /// <summary>Os finais que a Unreal e os autores dão à física de uma malha.</summary>
    private static readonly string[] PhysicsSuffixes = ["_PhysicsAsset", "_Physics"];

    private readonly SemaphoreSlim _globalGate = new(1, 1);

    /// <param name="utoc">O <c>.utoc</c> do mod; o <c>.ucas</c> tem de estar ao lado.</param>
    /// <param name="outputDirectory">Raiz da árvore legacy de saída.</param>
    /// <param name="select">Quais pacotes extrair; nulo = todos.</param>
    /// <param name="neighbors">
    /// O <c>.utoc</c> de outros mods que podem ter os pacotes que o mod importa e o jogo não tem, na ordem de preferência.
    /// Só servem para dar nome a esses imports: nada deles é extraído, e só entram os que têm algum pacote que falta.
    /// </param>
    public async Task<ModExtraction> ExtractAsync(
        string utoc, string outputDirectory, Func<ContainerChunk, bool>? select = null, IReadOnlyList<string>? neighbors = null, CancellationToken cancellation = default)
    {
        var chunks = await retoc.ListAsync(utoc, includeImports: true, cancellation);
        var own = chunks.Where(c => c.IsPackage && c.FilePath is not null).ToList();
        var selected = select is null ? own : own.Where(select).ToList();
        Directory.CreateDirectory(outputDirectory);
        if (selected.Count == 0) return new ModExtraction(outputDirectory, [], []);

        Directory.CreateDirectory(workDirectory);
        using var stage = new TempDirectory(workDirectory, "estagio");
        // Nome neutro: o do mod pode colidir com "global" ou ter caracteres que atrapalhem.
        await StageContainerAsync(utoc, Path.Combine(stage.Path, "mod_P.utoc"), cancellation);
        CopyTrio(await EnsureCompatibleGlobalAsync(cancellation), Path.Combine(stage.Path, "global.utoc"));

        var ownIds = own.Select(c => c.PackageId!.Value).ToHashSet();
        var outside = selected.SelectMany(c => c.ImportedPackages).Where(id => !ownIds.Contains(id)).ToHashSet();
        await StageReferencesAsync(outside, stage.Path, cancellation);
        var index = await vanilla.GetIndexAsync(cancellation);
        outside.RemoveWhere(id => index.FilePathOf(id) is not null);
        if (outside.Count > 0 && neighbors is { Count: > 0 }) await StageNeighborsAsync(neighbors, chunks, outside, stage.Path, cancellation);
        if (outside.Count > 0) await StageDiscoveredNamesAsync(selected, outside, stage.Path, cancellation);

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
                errors.Add(Tr($"retoc didn't extract {file}."));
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

    /// <summary>Copia um container para a pasta da extração, na versão de TOC dos mods.</summary>
    private async Task StageContainerAsync(string utoc, string target, CancellationToken cancellation)
    {
        var info = await retoc.InfoAsync(utoc, cancellation);
        if (info.TocVersion == ModTocVersion) CopyTrio(utoc, target);
        else await ConvertTocAsync(utoc, target, cancellation);
    }

    /// <summary>
    /// Põe ao lado do mod os vizinhos que têm algum dos pacotes que faltam, na ordem dada, até não faltar nenhum.
    /// <para>
    /// Fica de fora o vizinho que traz um chunk do próprio mod com outro conteúdo, como dois trajes que mudam a mesma malha:
    /// com os dois na pasta, não se sabe de qual o retoc leria esse chunk, e o que sai tem de ser o do mod. Se o conteúdo é
    /// o mesmo, tanto faz.
    /// </para>
    /// </summary>
    /// <param name="missing">Os pacotes que o mod importa e ninguém na pasta tem; sai só com os que nenhum vizinho tem.</param>
    private async Task StageNeighborsAsync(IReadOnlyList<string> neighbors, IReadOnlyList<ContainerChunk> modChunks, HashSet<ulong> missing, string stage, CancellationToken cancellation)
    {
        // O ID do cabeçalho vem do nome do container, e não de um pacote.
        static bool IsData(ContainerChunk chunk) => chunk.Type != "ContainerHeader";
        var own = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var chunk in modChunks.Where(IsData)) own.TryAdd(chunk.ChunkId, chunk.ContentHash);

        var staged = 0;
        foreach (var neighbor in neighbors)
        {
            if (missing.Count == 0) return;
            var chunks = await retoc.ListAsync(neighbor, cancellation: cancellation);
            var provided = chunks.Where(c => c.IsPackage && missing.Contains(c.PackageId!.Value)).Select(c => c.PackageId!.Value).ToList();
            if (provided.Count == 0) continue;
            if (chunks.Where(IsData).Any(c => own.TryGetValue(c.ChunkId, out var hash) && hash != c.ContentHash)) continue;
            await StageContainerAsync(neighbor, Path.Combine(stage, $"vizinho{++staged}.utoc"), cancellation);
            missing.ExceptWith(provided);
        }
    }

    /// <summary>
    /// Para os pacotes que faltam, experimenta os nomes de física de quem os cita (<see cref="PhysicsNames"/>). Cada nome
    /// vira uma cópia do molde, e o retoc calcula o ID dela; vale o nome cujo ID é um dos que faltam.
    /// <para>
    /// Só os nomes que valem vão para a pasta. Um nome tentado pode ser o de um pacote do mod ou do jogo, com o mesmo ID, e
    /// nada garante qual das duas cópias o retoc leria; nos testes, ele leu a certa.
    /// </para>
    /// </summary>
    /// <param name="missing">Sai só com os pacotes cujo nome não se descobriu.</param>
    private async Task StageDiscoveredNamesAsync(IReadOnlyList<ContainerChunk> selected, HashSet<ulong> missing, string stage, CancellationToken cancellation)
    {
        // Só o que fica em /Game tem lugar numa árvore legacy para o retoc empacotar.
        var names = selected.Where(c => c.ImportedPackages.Any(missing.Contains) && c.GamePath!.StartsWith("/Game/", StringComparison.OrdinalIgnoreCase))
            .SelectMany(c => PhysicsNames(c.GamePath!))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (names.Count == 0) return;
        var template = await vanilla.GetAsync(StandInTemplate, cancellation);
        if (template is null) return;

        using var trial = new TempDirectory(workDirectory, "nomes");
        var tried = trial.Combine("tentados.utoc");
        await PackStandInsAsync(template, names, tried, cancellation);
        var found = (await retoc.ListAsync(tried, cancellation: cancellation))
            .Where(c => c.IsPackage && missing.Contains(c.PackageId!.Value))
            .ToList();
        if (found.Count == 0) return;
        await PackStandInsAsync(template, found.Select(c => c.GamePath!), Path.Combine(stage, "nomes.utoc"), cancellation);
        missing.ExceptWith(found.Select(c => c.PackageId!.Value));
    }

    /// <summary>
    /// Os nomes que a física de um pacote pode ter: o nome dele ou o da pasta, com um dos finais de física. A pasta conta
    /// porque uma variante, como <c>CH_P_EVE_Fusion_NoAcc</c>, usa a física da malha principal, <c>CH_P_EVE_Fusion_PhysicsAsset</c>.
    /// </summary>
    internal static IEnumerable<string> PhysicsNames(string gamePath)
    {
        var folder = gamePath[..gamePath.LastIndexOf('/')];
        string[] stems = [gamePath, $"{folder}/{GamePath.ShortName(folder)}"];
        return stems.Distinct(StringComparer.OrdinalIgnoreCase).SelectMany(stem => PhysicsSuffixes.Select(suffix => stem + suffix));
    }

    /// <summary>Empacota uma cópia do molde para cada nome.</summary>
    private async Task PackStandInsAsync(string template, IEnumerable<string> gamePaths, string utoc, CancellationToken cancellation)
    {
        using var legacy = new TempDirectory(workDirectory, "moldes");
        foreach (var gamePath in gamePaths)
        {
            AssetLoader.CopyRenamed(template, StandInTemplate, legacy.Combine(GamePath.ToFilePath(gamePath)), gamePath);
        }
        await retoc.ToZenAsync(legacy.Path, utoc, cancellation);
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
            ?? throw new ToolchainException(Tr($"retoc unpack-raw produced an empty manifest for {sourceUtoc}."));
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
            if (!File.Exists(source)) throw new ToolchainException(Tr($"{source} is missing: the .utoc/.ucas/.pak trio is incomplete."));
            File.Copy(source, Path.ChangeExtension(targetUtoc, extension), overwrite: true);
        }
    }
}

using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Diff;
using SbModKit.Toolchain;

namespace SbModKit.Edit;

/// <summary>Asset que vai inteiro para o pacote, do jeito que está num mod.</summary>
/// <param name="File">O <c>.uasset</c> extraído do mod.</param>
/// <param name="ImportedPackages">Pacotes que ele importa no container original; nulo se o mod é um pak legacy, que não guarda isso.</param>
public sealed record AssetCopySource(string GamePath, string File, IReadOnlyCollection<ulong>? ImportedPackages);

/// <summary>Arquivo que não é asset, como um ini.</summary>
/// <param name="Path">Caminho dentro do .pak.</param>
public sealed record LooseFile(string Path, string File);

/// <summary>O que entra num pacote.</summary>
public sealed record PackageContent
{
    /// <summary>Termina em <c>_P</c>.</summary>
    public required string Name { get; init; }

    /// <summary>Mudanças aceitas por asset. Cada um é refeito a partir do que está no jogo.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<Change>> Edited { get; init; } = new Dictionary<string, IReadOnlyList<Change>>();

    public IReadOnlyList<AssetCopySource> Copies { get; init; } = [];

    public IReadOnlyList<LooseFile> LooseFiles { get; init; } = [];

    /// <summary>
    /// O <c>.utoc</c> dos mods que têm pacotes que as cópias importam e o jogo não tem. Só servem para reler o pacote com
    /// nome nesses imports; nada deles entra no pacote.
    /// </summary>
    public IReadOnlyList<string> Neighbors { get; init; } = [];
}

/// <summary>O pacote gerado não corresponde ao que foi pedido. Nada é gravado na pasta de saída (§5.1).</summary>
public sealed class PackageCheckException(string package, IReadOnlyList<string> problems)
    : Exception(string.Join("\n  ", [Tr($"The package {package} didn't come out as requested and was discarded:"), .. problems.Take(MaxShown).Select(p => $"- {p}"), .. problems.Skip(MaxShown).Take(1).Select(_ => Tr($"… and {problems.Count - MaxShown} more"))]))
{
    private const int MaxShown = 15;

    public IReadOnlyList<string> Problems { get; } = problems;
}

/// <summary>
/// Monta um pacote numa pasta temporária, relê o que saiu e só então o grava na pasta de saída. O que é
/// conferido é o conteúdo do pacote pronto, e não o da pasta que foi empacotada.
/// </summary>
public sealed class PackageBuilder(AssetLoader loader, VanillaPaks vanilla, ZenPackager packager, Retoc retoc, Repak repak, AssetDiffer differ, string workDirectory)
{
    /// <returns>Os arquivos gravados.</returns>
    /// <exception cref="PackageCheckException">A conferência falhou.</exception>
    public async Task<IReadOnlyList<string>> BuildAsync(PackageContent content, string outputDirectory, CancellationToken cancellation = default)
    {
        Directory.CreateDirectory(workDirectory);
        using var work = new TempDirectory(workDirectory, "montagem");
        var loose = work.Combine("soltos");
        foreach (var file in content.LooseFiles) Copy(file.File, Path.Combine(loose, file.Path));

        // Um mod pode ter só arquivos soltos; aí ele é um .pak comum, sem container.
        if (content.Edited.Count == 0 && content.Copies.Count == 0)
        {
            if (content.LooseFiles.Count == 0) throw new EditException(Tr("There was nothing left to package."));
            var pak = Path.Combine(outputDirectory, content.Name + ".pak");
            await PackLooseAsync(content, loose, pak, cancellation);
            return [pak];
        }

        var assets = work.Combine("assets");
        foreach (var (gamePath, changes) in content.Edited)
        {
            var asset = loader.Load(await VanillaFileAsync(gamePath, cancellation)).Asset;
            AssetPatcher.Apply(asset, changes);
            loader.Save(asset, TargetOf(assets, gamePath));
        }
        foreach (var copy in content.Copies)
        {
            foreach (var part in AssetCopy.FilesOf(copy.File)) Copy(part, Path.ChangeExtension(TargetOf(assets, copy.GamePath), null) + Path.GetFileName(part)[Path.GetFileNameWithoutExtension(copy.File).Length..]);
        }

        await KeepVisibleAsync(assets, content, cancellation);

        using var staged = await packager.StageAsync(assets, content.Name, content.Neighbors, cancellation);
        var problems = await CheckAsync(content, staged, cancellation);
        if (problems.Count > 0) throw new PackageCheckException(content.Name, problems);
        if (content.LooseFiles.Count > 0) await PackLooseAsync(content, loose, staged.Pak, cancellation);
        return staged.Publish(outputDirectory);
    }

    /// <summary>
    /// Alguns arquivos do jogo importam objetos privados de outros. Ao empacotar, o retoc só registra os
    /// públicos, e a ligação se perderia; por isso, nos arquivos que alguém importa, todos viram públicos.
    /// </summary>
    private async Task KeepVisibleAsync(string assets, PackageContent content, CancellationToken cancellation)
    {
        var index = await vanilla.GetIndexAsync(cancellation);
        foreach (var gamePath in content.Edited.Keys.Concat(content.Copies.Select(c => c.GamePath)).Where(index.IsImported))
        {
            var file = TargetOf(assets, gamePath);
            AssetLoader.CopyWithPublicExports(file, file);
        }
    }

    private async Task<List<string>> CheckAsync(PackageContent content, StagedPackage staged, CancellationToken cancellation)
    {
        var expected = content.Edited.Keys.Concat(content.Copies.Select(c => c.GamePath)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var problems = staged.Reread.Assets.Where(a => !expected.Contains(a.GamePath)).Select(a => Tr($"{a.GamePath}: it's in the package without anyone asking")).ToList();
        foreach (var (gamePath, changes) in content.Edited)
        {
            var original = AssetTreeReader.Read(loader.Load(await VanillaFileAsync(gamePath, cancellation)));
            var result = AssetTreeReader.Read(loader.Load(staged.Reread.Find(gamePath)!.UassetPath));
            problems.AddRange(ChangeCheck.FindProblems(changes, original, result, (a, b) => differ.Compare(gamePath, a, b)));
        }
        if (content.Copies.Count > 0)
        {
            var packed = (await retoc.ListAsync(staged.Utoc, includeImports: true, cancellation)).Where(c => c.IsPackage).ToDictionary(c => c.GamePath!, StringComparer.OrdinalIgnoreCase);
            foreach (var copy in content.Copies)
            {
                if (AssetCopy.FindLoss(copy.File, staged.Reread.Find(copy.GamePath)!.UassetPath) is { } loss) problems.Add(Tr($"{copy.GamePath}: the copy isn't whole: {loss}"));
                else if (copy.ImportedPackages is { } imports && !imports.ToHashSet().SetEquals(packed[copy.GamePath].ImportedPackages)) problems.Add(Tr($"{copy.GamePath}: the copy doesn't use the same files as the original"));
            }
        }
        return problems;
    }

    private async Task PackLooseAsync(PackageContent content, string directory, string pak, CancellationToken cancellation)
    {
        await repak.PackAsync(directory, pak, cancellation: cancellation);
        var missing = content.LooseFiles.Select(f => f.Path).Except(await repak.ListAsync(pak, cancellation), StringComparer.OrdinalIgnoreCase).ToList();
        if (missing.Count > 0) throw new PackageCheckException(content.Name, [.. missing.Select(f => Tr($"{f}: it didn't get into the .pak"))]);
    }

    private async Task<string> VanillaFileAsync(string gamePath, CancellationToken cancellation) =>
        await vanilla.GetAsync(gamePath, cancellation) ?? throw new EditException(Tr($"The game doesn't have {gamePath}."));

    private static string TargetOf(string root, string gamePath) => Path.Combine(root, GamePath.ToFilePath(gamePath).Replace('/', Path.DirectorySeparatorChar));

    private static void Copy(string source, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(source, target, overwrite: true);
    }
}

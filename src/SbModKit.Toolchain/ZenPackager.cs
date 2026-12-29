using SbModKit.Core;

namespace SbModKit.Toolchain;

/// <summary>
/// Gera o trio <c>.utoc/.ucas/.pak</c> numa pasta temporária. O pacote só chega à pasta de saída
/// por <see cref="StagedPackage.Publish"/>, depois que quem chamou conferir o conteúdo; se algo
/// falhar antes disso, ele é descartado.
/// </summary>
public sealed class ZenPackager(Retoc retoc, ModExtractor extractor, string workDirectory)
{
    /// <param name="neighbors">
    /// O <c>.utoc</c> de mods que têm pacotes que os assets importam e o jogo não tem. Na releitura, ficam ao lado do pacote
    /// para que esses imports tenham nome, como na extração do mod de onde os assets vieram.
    /// </param>
    public async Task<StagedPackage> StageAsync(string legacyRoot, string packageName, IReadOnlyList<string>? neighbors = null, CancellationToken cancellation = default)
    {
        if (!packageName.EndsWith("_P", StringComparison.Ordinal))
        {
            throw new ArgumentException(Tr($"The name \"{packageName}\" needs to end in _P: without it, the game doesn't give the package priority."), nameof(packageName));
        }
        Directory.CreateDirectory(workDirectory);
        var staging = new TempDirectory(workDirectory, "pacote");
        try
        {
            var utoc = staging.Combine(packageName + ".utoc");
            await retoc.ToZenAsync(legacyRoot, utoc, cancellation);
            if (!await retoc.VerifyAsync(utoc, cancellation))
            {
                throw new ToolchainException(Tr($"retoc verify rejected {packageName}, so the package was discarded."));
            }

            // Reabre o pacote que acabou de sair: é o conteúdo dele que precisa estar certo, não o
            // da pasta que entrou.
            var reread = await extractor.ExtractAsync(utoc, staging.Combine("relido"), neighbors: neighbors, cancellation: cancellation);
            if (reread.Errors.Count > 0)
            {
                throw new ToolchainException(Tr($"The package {packageName} couldn't be read back:") + "\n  - " + string.Join("\n  - ", reread.Errors));
            }
            var expected = Directory.EnumerateFiles(legacyRoot, "*.uasset", SearchOption.AllDirectories)
                .Select(f => GamePath.FromFilePath(Path.GetRelativePath(legacyRoot, f)))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var missing = expected.Except(reread.Assets.Select(a => a.GamePath), StringComparer.OrdinalIgnoreCase).ToList();
            if (missing.Count > 0)
            {
                throw new ToolchainException(Tr($"The package {packageName} came out without {missing.Count} asset(s), for example {missing[0]}."));
            }
            return new StagedPackage(packageName, staging, utoc, reread);
        }
        catch
        {
            staging.Dispose();
            throw;
        }
    }
}

public sealed class StagedPackage : IDisposable
{
    private static readonly string[] Extensions = [".ucas", ".pak", ".utoc"];

    private readonly TempDirectory _staging;

    internal StagedPackage(string name, TempDirectory staging, string utoc, ModExtraction reread)
    {
        Name = name;
        _staging = staging;
        Utoc = utoc;
        Reread = reread;
    }

    public string Name { get; }

    public string Utoc { get; }

    /// <summary>O <c>.pak</c> do trio. Sai vazio; é nele que entram arquivos que não são assets.</summary>
    public string Pak => Path.ChangeExtension(Utoc, ".pak");

    /// <summary>Conteúdo relido do pacote pronto, em formato legacy.</summary>
    public ModExtraction Reread { get; }

    /// <summary>Copia o trio para a pasta de saída e devolve os caminhos finais.</summary>
    public IReadOnlyList<string> Publish(string outputDirectory)
    {
        Directory.CreateDirectory(outputDirectory);
        var published = new List<string>();
        foreach (var extension in Extensions)
        {
            var target = Path.Combine(outputDirectory, Name + extension);
            File.Copy(Path.ChangeExtension(Utoc, extension), target, overwrite: true);
            published.Add(target);
        }
        return published;
    }

    public void Dispose() => _staging.Dispose();
}

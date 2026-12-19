using SbModKit.Core;
using SbModKit.Toolchain;

namespace SbModKit.Tests.Support;

/// <summary>Mods em pak feitos com as ferramentas de verdade, sobre tabelas inventadas: não precisam do jogo.</summary>
internal static class SyntheticMod
{
    /// <summary>O trio de um mod com uma tabela em cada caminho de jogo.</summary>
    /// <param name="seed">Muda o conteúdo das tabelas.</param>
    /// <returns>Os arquivos do trio, com o nome e o conteúdo.</returns>
    public static async Task<(string Name, byte[] Content)[]> CreateAsync(Retoc retoc, string name, int seed, params string[] gamePaths)
    {
        using var work = new TempDirectory(Path.GetTempPath(), "sbmodkit-sintetico");
        WriteAssets(work.Combine("legacy"), seed, gamePaths);
        await retoc.ToZenAsync(work.Combine("legacy"), work.Combine("trio", name + ".utoc"), TestContext.Current.CancellationToken);
        return [.. Directory.EnumerateFiles(work.Combine("trio")).Order(StringComparer.Ordinal).Select(f => (Path.GetFileName(f), File.ReadAllBytes(f)))];
    }

    /// <summary>Um mod antigo, só com o .pak.</summary>
    public static async Task<(string Name, byte[] Content)> CreateLegacyAsync(Repak repak, string name, params string[] gamePaths)
    {
        using var work = new TempDirectory(Path.GetTempPath(), "sbmodkit-sintetico");
        WriteAssets(work.Combine("legacy"), 1, gamePaths);
        await repak.PackAsync(work.Combine("legacy"), work.Combine(name + ".pak"), cancellation: TestContext.Current.CancellationToken);
        return (name + ".pak", File.ReadAllBytes(work.Combine(name + ".pak")));
    }

    /// <summary>Os mesmos arquivos dentro de uma pasta.</summary>
    public static (string Name, byte[] Content)[] In(this (string Name, byte[] Content)[] files, string folder) => [.. files.Select(f => ($"{folder}/{f.Name}", f.Content))];

    private static void WriteAssets(string root, int seed, string[] gamePaths)
    {
        foreach (var (gamePath, i) in gamePaths.Select((p, i) => (p, i)))
        {
            var file = Path.Combine(root, GamePath.ToFilePath(gamePath));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            SyntheticTable.Save(file, SyntheticTable.Random(new Random((seed * 100) + i)));
        }
    }
}

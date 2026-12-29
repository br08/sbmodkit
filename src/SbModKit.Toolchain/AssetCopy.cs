using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.UnrealTypes;

namespace SbModKit.Toolchain;

/// <summary>
/// Confere se um asset copiado para outro container continua inteiro.
/// <para>
/// Comparar os bytes do <c>.uasset</c> não serve: ao reconstruir o cabeçalho, o retoc pode acrescentar
/// no fim nomes e imports que só indicam ordem de carga. O que importa é que tudo do original esteja lá
/// no mesmo índice, porque os dados do <c>.uexp</c> se referem a nomes e imports pelo número.
/// </para>
/// </summary>
public static class AssetCopy
{
    private static readonly string[] HeaderExtensions = [".uasset", ".umap"];

    /// <summary>O que a cópia perdeu ou trocou; nulo se ela está inteira.</summary>
    public static string? FindLoss(string original, string copy)
    {
        foreach (var part in PartsOf(original))
        {
            var other = Path.Combine(Path.GetDirectoryName(copy)!, Path.GetFileName(part));
            if (!File.Exists(other)) return Tr($"{Path.GetFileName(part)} is gone");
            if (!File.ReadAllBytes(part).AsSpan().SequenceEqual(File.ReadAllBytes(other))) return Tr($"the contents of {Path.GetFileName(part)} changed");
        }

        var before = AssetLoader.OpenHeader(original);
        var after = AssetLoader.OpenHeader(copy);
        return FirstDifference(Tr("the name"), Names(before), Names(after))
            // O jogo não diferencia maiúsculas: o número de um pacote vem do nome em minúsculas. Um import que só muda de
            // grafia, como a pasta materials que o mod cita e a Materials do jogo, que é a que a releitura acha, é o mesmo.
            ?? FirstDifference(Tr("the import"), before.Imports.Select(Describe), after.Imports.Select(Describe), StringComparer.OrdinalIgnoreCase)
            ?? (before.Exports.Count == after.Exports.Count ? null : Tr($"it had {before.Exports.Count} objects and now has {after.Exports.Count}"))
            ?? FirstDifference(Tr("the object"), before.Exports.Select(Describe), after.Exports.Select(Describe))
            // Ganhar a marca de público é inofensivo; perdê-la esconde o objeto de quem o importa.
            ?? before.Exports.Zip(after.Exports).Where(p => p.First.ObjectFlags.HasFlag(EObjectFlags.RF_Public) && !p.Second.ObjectFlags.HasFlag(EObjectFlags.RF_Public)).Select(p => Tr($"{p.First.ObjectName} is no longer public")).FirstOrDefault();
    }

    /// <summary>Todos os arquivos de um asset: cabeçalho, dados, texturas e malhas.</summary>
    public static IReadOnlyList<string> FilesOf(string uasset) =>
        [.. Directory.EnumerateFiles(Path.GetDirectoryName(uasset)!, Path.GetFileNameWithoutExtension(uasset) + ".*").Order(StringComparer.Ordinal)];

    private static IEnumerable<string> PartsOf(string uasset) =>
        FilesOf(uasset).Where(f => !HeaderExtensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase));

    private static string? FirstDifference(string what, IEnumerable<string> before, IEnumerable<string> after, StringComparer? comparer = null)
    {
        comparer ??= StringComparer.Ordinal;
        var copy = after.ToList();
        var index = 0;
        foreach (var item in before)
        {
            if (index >= copy.Count) return Tr($"{what} {index} ({item}) is gone");
            if (!comparer.Equals(item, copy[index])) return Tr($"{what} {index} was {item} and became {copy[index]}");
            index++;
        }
        return null;
    }

    private static IEnumerable<string> Names(UAsset asset) => asset.GetNameMapIndexList().Select(n => n.Value);

    private static string Describe(Import import) =>
        Tr($"{import.ClassPackage}.{import.ClassName} {import.ObjectName} in {import.OuterIndex.Index}");

    private static string Describe(Export export) =>
        Tr($"{export.ObjectName} (class {export.ClassIndex.Index}, base {export.SuperIndex.Index}, template {export.TemplateIndex.Index}, owner {export.OuterIndex.Index}, {export.ObjectFlags & ~EObjectFlags.RF_Public}, {export.SerialSize} bytes)");
}

using SbModKit.Core.Domain;
using SbModKit.Merge;

namespace SbModKit.Workspace;

/// <summary>
/// O que já está na pasta de saída com o nome de um pacote novo e não é o mesmo pacote: outro tipo, outros mods, ou
/// arquivos que não são de um pacote do SBModKit. Gerar o pacote novo ali passaria por cima do que está lá.
/// </summary>
/// <param name="Folder">A pasta que já existe.</param>
/// <param name="Existing">O manifesto do que está lá; nulo se não é um pacote do SBModKit.</param>
public sealed record PackageClash(string Folder, BuildManifest? Existing)
{
    /// <summary>O que está lá, para as mensagens: "que junta A, B", "versão editada de A" ou "com arquivos que não são de um pacote".</summary>
    public string Description => Existing switch
    {
        null => "com arquivos que não são de um pacote do SBModKit",
        { Kind: PackageKind.Edit } => $"versão editada de {Names(Existing)}",
        _ => $"que junta {Names(Existing)}",
    };

    private static string Names(BuildManifest manifest) => string.Join(", ", manifest.Inputs.Select(i => ModReference.NameOf(i.Mod)));

    /// <summary>
    /// O que já está em <paramref name="outputDirectory"/> com este nome, se não for o mesmo pacote. O mesmo pacote, do
    /// mesmo tipo e feito dos mesmos mods, pode ser gerado de novo por cima: é assim que se troca uma escolha ou se refaz
    /// um pacote para outra versão do jogo. Os mods são comparados pelo nome, e não pela pasta: um mod que a instalação
    /// mandou para <c>~mods_disabled</c>, ou que foi aberto de um zip, continua sendo o mesmo.
    /// </summary>
    /// <param name="name">O nome já com o final <c>_P</c>.</param>
    /// <param name="inputs">Os IDs dos mods do pacote novo.</param>
    public static PackageClash? Find(string outputDirectory, string name, PackageKind kind, IEnumerable<string> inputs)
    {
        var folder = Path.Combine(outputDirectory, name);
        // O modelo de decisões que o merge deixa na pasta, antes de gerar o pacote, não a ocupa.
        if (!Directory.Exists(folder) || !Directory.EnumerateFileSystemEntries(folder).Any(e => !Path.GetFileName(e).Equals(ResolutionFile.DefaultName, StringComparison.OrdinalIgnoreCase))) return null;
        var file = Path.Combine(folder, BuildManifest.FileName);
        BuildManifest? manifest = null;
        try
        {
            if (File.Exists(file)) manifest = BuildManifest.Load(file);
        }
        catch (InvalidDataException)
        {
            // Outro programa também pode ter um manifest.json; não é um pacote daqui.
        }
        if (manifest is null) return new PackageClash(folder, null);
        var same = manifest.Kind == kind && manifest.Inputs.Select(i => NameOf(i.Mod)).ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(inputs.Select(NameOf));
        return same ? null : new PackageClash(folder, manifest);
    }

    /// <summary>O nome do mod, sem as pastas do ID.</summary>
    private static string NameOf(string id) => id[(id.LastIndexOfAny(['/', '\\']) + 1)..];
}

using SbModKit.Core.Domain;
using SbModKit.Merge;

namespace SbModKit.Workspace;

/// <summary>
/// O que já está na pasta de saída com o nome de um pacote novo e não pode ser trocado por ele sem perguntar: um pacote
/// de outro tipo ou de outros mods, arquivos que não são de um pacote do SBModKit, ou uma cópia que o usuário mandou
/// guardar ali. Gerar o pacote novo passaria por cima do que está lá.
/// </summary>
/// <param name="Folder">A pasta que já existe.</param>
/// <param name="Existing">O manifesto do que está lá; nulo se não é um pacote do SBModKit.</param>
/// <param name="SavedAt">Quando foi guardada a cópia que está lá; nulo se não é uma cópia.</param>
public sealed record PackageClash(string Folder, BuildManifest? Existing, DateTimeOffset? SavedAt = null)
{
    /// <summary>
    /// O que está lá, para as mensagens: "que junta A, B", "versão editada de A", "com arquivos que não são de um pacote"
    /// ou "uma cópia guardada".
    /// </summary>
    public Message Description => Describe();

    /// <inheritdoc cref="Description"/>
    /// <param name="known">Como chamar os mods; sem ela, pelo nome dos arquivos.</param>
    public Message Describe(ModNames? known = null) => Existing switch
    {
        _ when SavedAt is { } saved => Message.Of($"it's a copy, saved on {saved.ToLocalTime():g}, of a version that was installed"),
        null => Message.Of("it has files that don't belong to an SBModKit package"),
        { Kind: PackageKind.Edit } => Message.Of($"it's an edited version of {Names(Existing, known)}"),
        _ => Message.Of($"it merges {Names(Existing, known)}"),
    };

    private static string Names(BuildManifest manifest, ModNames? known) => string.Join(", ", (known ?? ModNames.None).ListOf(manifest.Inputs.Select(i => i.Mod)));

    /// <summary>
    /// O que já está em <paramref name="outputDirectory"/> com este nome, se não for o mesmo pacote. O mesmo pacote, do
    /// mesmo tipo e feito dos mesmos mods, pode ser gerado de novo por cima: é assim que se troca uma escolha ou se refaz
    /// um pacote para outra versão do jogo. Os mods são comparados pelo nome, e não pela pasta: um mod que a instalação
    /// mandou para <c>~mods_disabled</c>, ou que foi aberto de um zip, continua sendo o mesmo. A exceção é a cópia
    /// guardada ao reinstalar ou desfazer: o usuário a guardou para não perdê-la, ainda que seja do mesmo pacote.
    /// </summary>
    /// <param name="name">O nome já com o final <c>_P</c>.</param>
    /// <param name="inputs">Os IDs dos mods do pacote novo.</param>
    /// <param name="savedAt">Diz quando foi guardada a cópia que está numa pasta; nulo se não é uma cópia guardada.</param>
    public static PackageClash? Find(string outputDirectory, string name, PackageKind kind, IEnumerable<string> inputs, Func<string, DateTimeOffset?>? savedAt = null)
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
        if (savedAt?.Invoke(folder) is { } saved) return new PackageClash(folder, manifest, saved);
        var same = manifest.Kind == kind && manifest.Inputs.Select(i => NameOf(i.Mod)).ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(inputs.Select(NameOf));
        return same ? null : new PackageClash(folder, manifest);
    }

    /// <summary>O nome do mod, sem as pastas do ID.</summary>
    private static string NameOf(string id) => id[(id.LastIndexOfAny(['/', '\\']) + 1)..];
}

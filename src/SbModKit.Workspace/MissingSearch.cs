using SbModKit.Core.Domain;
using SbModKit.Install;

namespace SbModKit.Workspace;

/// <summary>Um mod que falta e de que há mais de uma versão nos downloads, nenhuma a que o perfil guardou.</summary>
/// <param name="Mod">O ID dele no perfil.</param>
/// <param name="Archives">Os arquivos baixados que trazem cada uma.</param>
public sealed record UnsureMod(string Mod, IReadOnlyList<string> Archives);

/// <summary>O que se achou na pasta de downloads dos mods que faltam num perfil.</summary>
/// <param name="Folder">A pasta de downloads.</param>
/// <param name="Found">Os achados, já extraídos.</param>
/// <param name="Unsure">Os que não foram escolhidos, porque seria adivinhar.</param>
/// <param name="Unread">Os arquivos baixados que não puderam ser lidos: um deles pode trazer o que falta.</param>
public sealed record MissingSearch(string Folder, IReadOnlyList<DownloadedMod> Found, IReadOnlyList<UnsureMod> Unsure, IReadOnlyList<string> Unread);

/// <summary>As frases sobre os mods que faltam num perfil e os downloads que a linha de comando e a janela dizem igual.</summary>
public static class MissingText
{
    /// <summary>"Falta 1 mod do perfil Luta", "Faltam 3 mods do perfil Luta".</summary>
    public static string Title(int count, string profile) => Plural(count, "{0} mod from the profile {1} is missing", "{0} mods from the profile {1} are missing", profile);

    /// <summary>A pergunta, com a pasta em que o programa procuraria.</summary>
    /// <param name="folder">Nula se o programa não sabe qual é.</param>
    public static string Question(int count, string? folder) => folder is null
        ? Plural(count, "It isn't in ~mods or ~mods_disabled. Look for it in the downloads folder?", "They aren't in ~mods or ~mods_disabled. Look for them in the downloads folder?")
        : Plural(count, "It isn't in ~mods or ~mods_disabled. Look for it in the downloads folder, {1}?", "They aren't in ~mods or ~mods_disabled. Look for them in the downloads folder, {1}?", folder);

    /// <summary>
    /// O que o usuário deve saber do que foi achado, e do que não foi, antes de confirmar a troca. Um aviso para todos os do
    /// mesmo caso: num perfil antigo podem ser dezenas.
    /// </summary>
    public static IEnumerable<string> NotesOf(MissingSearch search, ModNames names)
    {
        var others = search.Found.Where(f => f.IsOtherVersion).Select(f => f.Source).ToList();
        if (others is [var other])
        {
            yield return Tr($"The version of {names.Of(other.Mod)} that the profile saved isn't in the downloads. The one in {Path.GetFileName(other.Archive)} is used, which has the same name and different content.");
        }
        else if (others.Count > 1)
        {
            yield return Tr($"For {others.Count} mods, the version that the profile saved isn't in the downloads, and another one is used, with the same name and different content: {List(others.Select(o => o.Mod))}.");
        }
        foreach (var unsure in search.Unsure.GroupBy(u => ToggleText.Some(u.Archives.Select(a => Path.GetFileName(a)))))
        {
            yield return Plural(
                unsure.Count(), "There's more than one version of {2} in the downloads, and none is the one that the profile saved: {1}. The switch is made without it. The one you want can be installed on the Downloads screen.",
                "There's more than one version of {0} mods in the downloads, in {1}, and none is the one that the profile saved: {2}. The switch is made without them. The ones you want can be installed on the Downloads screen.",
                unsure.Key, List(unsure.Select(u => u.Mod)));
        }
        if (search.Unread.Count > 0)
        {
            yield return Plural(
                search.Unread.Count, "Couldn't read one of the downloaded files, and it may have what's missing: {1}.",
                "Couldn't read {0} of the downloaded files, and one of them may have what's missing: {1}.", ToggleText.Some(search.Unread.Select(a => Path.GetFileName(a))));
        }

        string List(IEnumerable<string> mods) => string.Join(", ", names.ListOf(mods.Order(StringComparer.OrdinalIgnoreCase)));
    }

    /// <summary>O que acontece com os arquivos numa troca de perfil, dito antes de confirmar.</summary>
    /// <param name="undo">Como se desfaz a troca, para completar "To undo the switch, use X.".</param>
    public static string Promise(SwitchPlan plan, string undo) => plan switch
    {
        { IsUndo: true, Downloads.Count: 0 } => ToggleText.UndoPromise,
        { IsUndo: true } => Tr("What the switch copied from the downloads leaves the game and stays in the downloaded file. No other files are deleted: each mod goes back to where it was before the change."),
        { Downloads.Count: 0 } => Tr($"No files are deleted: the mods that are turned off go to ~mods_disabled. To undo the switch, use {undo}."),
        _ => Tr($"No files are deleted: the mods that are turned off go to ~mods_disabled, and the ones from the downloads are copied. To undo the switch, use {undo}."),
    };
}

using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Merge;

namespace SbModKit.Workspace;

/// <summary>As frases sobre desfazer a junção de um pacote que a linha de comando e a janela dizem igual.</summary>
public static class UnmergeText
{
    /// <summary>O que acontece com os arquivos, dito antes de confirmar.</summary>
    public static string Promise => Tr("No files are deleted: the package stays off, in ~mods_disabled, and the mods it was made from return to their place in ~mods.");

    /// <summary>"Desfazer a junção do Combate".</summary>
    /// <param name="package">O ID do pacote.</param>
    public static string ToDo(string package, ModNames names) => Tr($"Undo the merge of {names.Of(package)}");

    /// <summary>"A junção do Combate foi desfeita. 2 mods foram ligados e o Combate foi desligado".</summary>
    public static string Done(SwitchPreview preview, ModNames names) => Tr($"The merge of {names.Of(preview.Unmerged!)} was undone. {ToggleText.Done(preview.Plan.Mods, names)}");

    /// <summary>O que dizer dos mods que não voltam, ou que voltam diferentes do que eram.</summary>
    /// <param name="elsewhere">Onde mais há uma cópia de um que não está na instalação, numa frase inteira; nulo se não se sabe.</param>
    internal static IEnumerable<string> NotesOf(IReadOnlyList<PackageSource> sources, ModNames names, Func<PackageInput, string?> elsewhere)
    {
        var lost = new List<string>();
        foreach (var source in sources.Where(s => s.Mod is null))
        {
            var name = names.Of(source.Input.Mod);
            if (elsewhere(source.Input) is { } where) yield return Tr($"{name} isn't in ~mods or ~mods_disabled and won't come back now: without the package, its changes no longer apply. {where}");
            else lost.Add(name);
        }
        if (lost.Count > 0)
        {
            yield return Plural(
                lost.Count, "{1} is no longer in ~mods or ~mods_disabled and won't come back: without the package, its changes no longer apply.",
                "{0} mods are no longer in ~mods or ~mods_disabled and won't come back: {1}. Without the package, their changes no longer apply.", ListOf(lost));
        }
        foreach (var source in sources.Where(s => s is { Mod: not null, IsSame: false })) yield return Tr($"{source.Mod!.Label} was updated or replaced after the merge. The current one is used.");
    }

    /// <summary>Por que não há o que restaurar.</summary>
    internal static InstallException NothingToRestore(ModPackage package, IEnumerable<string> notes) => new(string.Join(' ',
        [Tr($"None of the mods that {package.Label} was made from is in ~mods or ~mods_disabled, so there's nothing to restore. To just take the package out of the game, turn it off."), .. notes]));
}

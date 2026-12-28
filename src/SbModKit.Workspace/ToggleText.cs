using SbModKit.Core.Domain;
using SbModKit.Install;

namespace SbModKit.Workspace;

/// <summary>As frases sobre ligar e desligar mods que a linha de comando e a janela dizem igual.</summary>
public static class ToggleText
{
    /// <summary>O que acontece com os arquivos, dito antes de confirmar.</summary>
    public static string Promise => Tr("No files are deleted: a mod that's turned off goes to ~mods_disabled, with .disabled in the name of its files, and returns to its place when it's turned on.");

    /// <summary>O mesmo, ao desfazer.</summary>
    public static string UndoPromise => Tr("No files are deleted: each mod goes back to where it was before the change.");

    /// <summary>"Desligar o Azul_P", "Ligar 2 mods e desligar o Azul_P".</summary>
    /// <param name="known">Como chamar os mods; sem ela, pelo nome dos arquivos.</param>
    public static string ToDo(IReadOnlyList<SwitchedMod> mods, ModNames? known = null) => (NamesOf(mods, SwitchChange.Enters, known), NamesOf(mods, SwitchChange.Leaves, known)) switch
    {
        ([], []) => "",
        (var on, []) => Tr($"Turn on {What(on)}"),
        ([], var off) => Tr($"Turn off {What(off)}"),
        var (on, off) => Tr($"Turn on {What(on)} and turn off {What(off)}"),
    };

    /// <summary>"O Azul_P foi desligado", "2 mods foram ligados e o Azul_P foi desligado".</summary>
    /// <param name="known">Como chamar os mods; sem ela, pelo nome dos arquivos.</param>
    public static string Done(IReadOnlyList<SwitchedMod> mods, ModNames? known = null)
    {
        var (on, off) = (NamesOf(mods, SwitchChange.Enters, known), NamesOf(mods, SwitchChange.Leaves, known));
        if (on.Count == 0) return off.Count == 0 ? "" : off is [var one] ? Tr($"{one} was turned off") : Tr($"{off.Count} mods were turned off");
        var turnedOn = on is [var first] ? Tr($"{first} was turned on") : Tr($"{on.Count} mods were turned on");
        if (off.Count == 0) return turnedOn;
        // Depois do "e", a frase não começa mais: em português, "O Azul_P" vira "o Azul_P".
        return Tr($"{turnedOn} and {(off is [var last] ? Tr($"{last} was turned off##after and") : Tr($"{off.Count} mods were turned off"))}");
    }

    /// <summary>"A_P, B_P e mais 3": os primeiros nomes, em ordem alfabética.</summary>
    internal static string Some(IEnumerable<string> names)
    {
        const int shown = 5;
        var all = names.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
        return all.Count > shown ? Tr($"{string.Join(", ", all.Take(shown))} and {all.Count - shown} more") : ListOf(all);
    }

    private static string What(IReadOnlyList<string> names) => names is [var only] ? Tr($"{only}##the mod") : Plural(names.Count, "{0} mod", "{0} mods");

    private static IReadOnlyList<string> NamesOf(IReadOnlyList<SwitchedMod> mods, SwitchChange change, ModNames? known) =>
        [.. mods.Where(m => m.Change == change).Select(m => (known ?? ModNames.None).Of(m.Mod))];
}

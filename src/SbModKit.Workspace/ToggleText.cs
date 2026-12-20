using SbModKit.Install;
using SbModKit.Merge;

namespace SbModKit.Workspace;

/// <summary>As frases sobre ligar e desligar mods que a linha de comando e a janela dizem igual.</summary>
public static class ToggleText
{
    /// <summary>O que acontece com os arquivos, dito antes de confirmar.</summary>
    public const string Promise = "Nenhum arquivo é apagado: o mod desligado vai para ~mods_disabled, com .disabled no nome dos arquivos, e volta para o lugar dele ao ser ligado.";

    /// <summary>O mesmo, ao desfazer.</summary>
    public const string UndoPromise = "Nenhum arquivo é apagado: cada mod volta para onde estava antes da mudança.";

    /// <summary>"Desligar o Azul_P", "Ligar 2 mods e desligar o Azul_P".</summary>
    public static string ToDo(IReadOnlyList<SwitchedMod> mods) => Join(mods, (change, names) => (change == SwitchChange.Enters ? "ligar " : "desligar ") + What(names));

    /// <summary>"O Azul_P foi desligado", "2 mods foram ligados e o Azul_P foi desligado".</summary>
    public static string Done(IReadOnlyList<SwitchedMod> mods) => Join(
        mods, (change, names) => $"{What(names)} {(names.Count == 1 ? "foi" : "foram")} {(change == SwitchChange.Enters ? "ligado" : "desligado")}{(names.Count == 1 ? "" : "s")}");

    /// <summary>"A_P, B_P e mais 3": os primeiros nomes, em ordem alfabética.</summary>
    internal static string Some(IEnumerable<string> names)
    {
        const int shown = 5;
        var all = names.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
        return all.Count > shown ? $"{string.Join(", ", all.Take(shown))} e mais {all.Count - shown}" : List(all, "e");
    }

    /// <summary>"A_P", "A_P e B_P", "A_P, B_P e C_P".</summary>
    internal static string List(IReadOnlyList<string> names, string last) =>
        names.Count <= 1 ? string.Concat(names) : $"{string.Join(", ", names.Take(names.Count - 1))} {last} {names[^1]}";

    private static string What(IReadOnlyList<string> names) => names.Count == 1 ? $"o {names[0]}" : $"{names.Count} mods";

    private static string Join(IReadOnlyList<SwitchedMod> mods, Func<SwitchChange, IReadOnlyList<string>, string> say)
    {
        var text = string.Join(" e ", new[] { SwitchChange.Enters, SwitchChange.Leaves }
            .Select(c => (Change: c, Names: mods.Where(m => m.Change == c).Select(m => ModReference.NameOf(m.Mod)).ToList()))
            .Where(g => g.Names.Count > 0)
            .Select(g => say(g.Change, g.Names)));
        return text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
    }
}

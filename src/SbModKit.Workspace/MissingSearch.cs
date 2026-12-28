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
    public static string Title(int count, string profile) => $"{(count == 1 ? "Falta 1 mod" : $"Faltam {count} mods")} do perfil {profile}";

    /// <summary>A pergunta, com a pasta em que o programa procuraria.</summary>
    /// <param name="folder">Nula se o programa não sabe qual é.</param>
    public static string Question(int count, string? folder)
    {
        var (it, isIt) = count == 1 ? ("o", "Ele não está") : ("os", "Eles não estão");
        return $"{isIt} em ~mods nem em ~mods_disabled. Quer que o programa {it} procure na pasta de downloads" + (folder is null ? "?" : $", {folder}?");
    }

    /// <summary>
    /// O que o usuário deve saber do que foi achado, e do que não foi, antes de confirmar a troca. Um aviso para todos os do
    /// mesmo caso: num perfil antigo podem ser dezenas.
    /// </summary>
    public static IEnumerable<string> NotesOf(MissingSearch search, ModNames names)
    {
        var others = search.Found.Where(f => f.IsOtherVersion).Select(f => f.Source).ToList();
        if (others is [var other])
        {
            yield return $"A versão do {names.Of(other.Mod)} que o perfil guardou não está nos downloads. Entra a de {Path.GetFileName(other.Archive)}, que tem o mesmo nome e outro conteúdo.";
        }
        else if (others.Count > 1)
        {
            yield return $"De {others.Count} mods, a versão que o perfil guardou não está nos downloads, e entra outra, com o mesmo nome e outro conteúdo: {List(others.Select(o => o.Mod))}.";
        }
        foreach (var unsure in search.Unsure.GroupBy(u => ToggleText.Some(u.Archives.Select(a => Path.GetFileName(a)))))
        {
            yield return unsure.Count() == 1
                ? $"Há mais de uma versão do {names.Of(unsure.First().Mod)} nos downloads, e nenhuma é a que o perfil guardou: {unsure.Key}. A troca é feita sem ele; a que você quiser pode ser instalada pela tela Downloads."
                : $"Há mais de uma versão de {unsure.Count()} mods nos downloads, em {unsure.Key}, e nenhuma é a que o perfil guardou: {List(unsure.Select(u => u.Mod))}. A troca é feita sem eles; as que você quiser podem ser instaladas pela tela Downloads.";
        }
        if (search.Unread.Count > 0)
        {
            yield return $"Não consegui ler {(search.Unread.Count == 1 ? "um dos arquivos baixados, e ele pode trazer" : $"{search.Unread.Count} dos arquivos baixados, e um deles pode trazer")} o que falta: {ToggleText.Some(search.Unread.Select(a => Path.GetFileName(a)))}.";
        }

        string List(IEnumerable<string> mods) => string.Join(", ", names.ListOf(mods.Order(StringComparer.OrdinalIgnoreCase)));
    }

    /// <summary>O que acontece com os arquivos numa troca de perfil, dito antes de confirmar.</summary>
    /// <param name="undo">Como se desfaz a troca, para completar "…, e X desfaz a troca".</param>
    public static string Promise(SwitchPlan plan, string undo) => plan switch
    {
        { IsUndo: true, Downloads.Count: 0 } => ToggleText.UndoPromise,
        { IsUndo: true } => "O que a troca copiou dos downloads sai do jogo e continua no arquivo baixado. Nenhum outro arquivo é apagado: cada mod volta para onde estava antes da mudança.",
        { Downloads.Count: 0 } => $"Nenhum arquivo é apagado: o que sai vai para ~mods_disabled, e {undo} desfaz a troca.",
        _ => $"Nenhum arquivo é apagado: o que sai vai para ~mods_disabled, o que vem dos downloads é copiado, e {undo} desfaz a troca.",
    };
}

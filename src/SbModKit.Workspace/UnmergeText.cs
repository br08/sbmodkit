using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Merge;

namespace SbModKit.Workspace;

/// <summary>As frases sobre desfazer a junção de um pacote que a linha de comando e a janela dizem igual.</summary>
public static class UnmergeText
{
    /// <summary>O que acontece com os arquivos, dito antes de confirmar.</summary>
    public const string Promise = "Nenhum arquivo é apagado: o pacote fica desligado, em ~mods_disabled, e os mods de que ele foi feito voltam para o lugar deles em ~mods.";

    /// <summary>"Desfazer a junção do Combate".</summary>
    /// <param name="package">O ID do pacote.</param>
    public static string ToDo(string package, ModNames names) => $"Desfazer a junção do {names.Of(package)}";

    /// <summary>"A junção do Combate foi desfeita. 2 mods foram ligados e o Combate foi desligado".</summary>
    public static string Done(SwitchPreview preview, ModNames names) => $"A junção do {names.Of(preview.Unmerged!)} foi desfeita. {ToggleText.Done(preview.Plan.Mods, names)}";

    /// <summary>O que dizer dos mods que não voltam, ou que voltam diferentes do que eram.</summary>
    /// <param name="elsewhere">Onde mais há uma cópia de um que não está na instalação, numa frase inteira; nulo se não se sabe.</param>
    internal static IEnumerable<string> NotesOf(IReadOnlyList<PackageSource> sources, ModNames names, Func<PackageInput, string?> elsewhere)
    {
        var lost = new List<string>();
        foreach (var source in sources.Where(s => s.Mod is null))
        {
            var name = names.Of(source.Input.Mod);
            if (elsewhere(source.Input) is { } where) yield return $"O {name} não está em ~mods nem em ~mods_disabled e não volta agora: sem o pacote, as mudanças dele deixam de valer. {where}";
            else lost.Add(name);
        }
        if (lost.Count == 1) yield return $"O {lost[0]} não está mais em ~mods nem em ~mods_disabled e não volta: sem o pacote, as mudanças dele deixam de valer.";
        if (lost.Count > 1) yield return $"{lost.Count} mods não estão mais em ~mods nem em ~mods_disabled e não voltam: {ToggleText.List(lost, "e")}. Sem o pacote, as mudanças deles deixam de valer.";
        foreach (var source in sources.Where(s => s is { Mod: not null, IsSame: false })) yield return $"O {source.Mod!.Label} foi atualizado ou trocado depois da junção. Vale o de agora.";
    }

    /// <summary>Por que não há o que restaurar.</summary>
    internal static InstallException NothingToRestore(ModPackage package, IEnumerable<string> notes) => new(string.Join(' ',
        [$"Nenhum dos mods de que o {package.Label} foi feito está em ~mods ou em ~mods_disabled, então não há o que restaurar. Para só tirar o pacote do jogo, desligue-o.", .. notes]));
}

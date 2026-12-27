using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Install;

namespace SbModKit.Workspace;

/// <summary>As frases sobre dar às pastas o nome dos mods que a linha de comando e a janela dizem igual.</summary>
public static class FolderText
{
    /// <summary>O que acontece com os arquivos, dito antes de confirmar.</summary>
    public const string Promise = "Nenhum arquivo é apagado nem muda de nome: só a pasta em que eles ficam. Isso pode ser desfeito.";

    /// <summary>De que pasta para que pasta, uma vez cada: "9_Trajes → Trajes da Eve".</summary>
    public static IReadOnlyList<string> Lines(SwitchPlan plan, GameLayout game) =>
        [.. plan.Moves.Select(m => LineOf(game, m)).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];

    /// <summary>"O nome do 00_Merged_P mudou para Tudo junto, e o da pasta também", "As pastas de 3 mods mudaram de nome".</summary>
    public static string Done(SwitchRecord record, ModNames names) => record.Rename is { } rename
        ? $"O nome do {rename.File} mudou para {rename.To ?? names.Of(rename.File)}, e o da pasta dele também"
        : record.Mods.Count == 1 ? $"A pasta do {names.Of(record.Mods[0].Mod)} mudou de nome" : $"As pastas de {record.Mods.Count} mods mudaram de nome";

    private static string LineOf(GameLayout game, InstallStep move)
    {
        var isOff = GameLayout.IsIn(game.DisabledMods, move.Source);
        var root = isOff ? game.DisabledMods : game.Mods;
        var (from, to) = (GameLayout.RelativeTo(root, move.Source).Replace('\\', '/').Split('/'), GameLayout.RelativeTo(root, move.Target).Replace('\\', '/').Split('/'));
        // O fim do caminho é igual nos dois: só a primeira pasta muda.
        var same = 0;
        while (same < from.Length && same < to.Length && from[^(same + 1)] == to[^(same + 1)]) same++;
        var before = same == from.Length ? "sem pasta" : string.Join('/', from[..^same]);
        return $"{before} → {string.Join('/', to[..^same])}{(isOff ? ", em ~mods_disabled" : "")}";
    }
}

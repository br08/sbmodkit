using SbModKit.Core.Domain;

namespace SbModKit.Diff;

/// <summary>
/// Acha, numa tabela, as linhas que fogem do que o mod muda no resto dela. Um mod que mexe em 420 golpes da
/// EVE e em 6 de um chefe provavelmente não quis mexer no chefe: a tabela dele é de antes de uma mudança do
/// jogo (§5).
/// </summary>
public static class ThemeFinder
{
    /// <summary>Com menos linhas que isto, não dá para falar em tema.</summary>
    private const int MinRows = 20;

    /// <summary>Parte das linhas que precisa ter o mesmo começo de nome.</summary>
    private const double MinShare = 0.9;

    /// <returns>Mudanças em linhas do jogo fora do tema; vazio se a tabela não tem um tema claro.</returns>
    public static IReadOnlyList<Change> FindOutliers(AssetDiff diff)
    {
        var changes = diff.Changes.Where(c => c.Path.Row is not null).ToList();
        var rows = changes.Select(c => c.Path.Row!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (rows.Count < MinRows) return [];
        // O tema mais específico que ainda cobre quase tudo: "P_Eve" antes de "P".
        var theme = new[] { 2, 1 }
            .Select(words => rows.CountBy(r => Start(r, words), StringComparer.OrdinalIgnoreCase).MaxBy(g => g.Value))
            .FirstOrDefault(g => g.Value >= MinShare * rows.Count).Key;
        if (theme is null) return [];
        return [.. changes.Where(c => !(c.Kind == ChangeKind.Added && c.Path.Field.IsEmpty) && !c.Path.Row!.Equals(theme, StringComparison.OrdinalIgnoreCase) && !c.Path.Row.StartsWith(theme + "_", StringComparison.OrdinalIgnoreCase))];
    }

    /// <summary>As primeiras palavras do nome: <c>P_Eve_Sword_1</c> → <c>P_Eve</c>.</summary>
    private static string Start(string row, int words) => string.Join('_', row.Split('_').Take(words));
}

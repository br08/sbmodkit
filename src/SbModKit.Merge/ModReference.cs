namespace SbModKit.Merge;

/// <summary>Como o usuário se refere a um mod que já está em jogo: pelo ID, pelo nome ou por um trecho.</summary>
public static class ModReference
{
    /// <returns>O ID; nulo se nenhum corresponde, ou se mais de um corresponde.</returns>
    public static string? Match(string text, IEnumerable<string> ids)
    {
        var all = ids.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var wanted = text.Replace('\\', '/').Trim('/', ' ');
        if (wanted.Length == 0) return null;
        foreach (var match in (Func<string, bool>[])
                 [
                     id => id.Equals(wanted, StringComparison.OrdinalIgnoreCase),
                     id => NameOf(id).Equals(wanted, StringComparison.OrdinalIgnoreCase) || NameOf(id).Equals(wanted + "_P", StringComparison.OrdinalIgnoreCase),
                     id => id.Contains(wanted, StringComparison.OrdinalIgnoreCase),
                 ])
        {
            var found = all.Where(match).ToList();
            if (found.Count > 0) return found.Count == 1 ? found[0] : null;
        }
        return null;
    }

    /// <summary>O nome do mod, sem a pasta.</summary>
    public static string NameOf(string id) => id[(id.LastIndexOf('/') + 1)..];

    /// <summary>
    /// O nome do mod, com a marca dos que ficam em LogicMods, que só podem ser comparados. O ID deles começa com a
    /// pasta, como o inventário os registra.
    /// </summary>
    public static string LabelOf(string id) => id.StartsWith("LogicMods/", StringComparison.OrdinalIgnoreCase) ? $"{NameOf(id)} (LogicMods)" : NameOf(id);
}

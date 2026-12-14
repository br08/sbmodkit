using System.Globalization;

namespace SbModKit.Knowledge.Grouping;

/// <summary>Como o usuário aponta um grupo numa lista.</summary>
public static class ChangeGroups
{
    /// <summary>O grupo com aquele número (a partir de 1), aquele título ou, se for único, aquele trecho do título.</summary>
    /// <exception cref="KnowledgeException">Nenhum grupo corresponde, ou mais de um.</exception>
    public static ChangeGroup Pick(this IReadOnlyList<ChangeGroup> groups, string query)
    {
        query = query.Trim();
        if (int.TryParse(query, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= 1 && number <= groups.Count) return groups[number - 1];
        if (groups.FirstOrDefault(g => g.Title.Equals(query, StringComparison.OrdinalIgnoreCase)) is { } exact) return exact;
        var similar = query.Length == 0 ? [] : groups.Where(g => g.Title.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
        return similar.Count switch
        {
            1 => similar[0],
            0 => throw new KnowledgeException($"Nenhum grupo corresponde a \"{query}\". Há {groups.Count}, numerados a partir de 1."),
            _ => throw new KnowledgeException($"\"{query}\" corresponde a mais de um grupo:\n" + string.Join('\n', similar.Select(g => "  " + g.Title))),
        };
    }

    public static int IndexOf(this IReadOnlyList<ChangeGroup> groups, ChangeGroup group)
    {
        for (var i = 0; i < groups.Count; i++)
        {
            if (ReferenceEquals(groups[i], group)) return i;
        }
        return -1;
    }
}

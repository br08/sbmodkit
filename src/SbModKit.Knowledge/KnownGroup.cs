namespace SbModKit.Knowledge;

/// <summary>Nome dado a mudanças que já apareceram em mods reais (<c>knowledge/groups.yaml</c>).</summary>
public sealed record KnownGroup(string Title, IReadOnlyList<NamePattern> Match, IReadOnlyList<string> Tags)
{
    public bool Matches(string table, IEnumerable<string> names) => names.Any(n => Match.Any(p => p.Matches(table, n)));
}

namespace SbModKit.Knowledge;

/// <summary>Nome dado a mudanças que já apareceram em mods reais (<c>knowledge/groups.yaml</c>), ou a um golpe (<c>moves.yaml</c>).</summary>
/// <param name="title">Em inglês, como está no arquivo; as etiquetas também.</param>
public sealed class KnownGroup(string title, IReadOnlyList<NamePattern> match, IReadOnlyList<string> tags)
{
    internal string Name => title;

    public string Title => Language.Current.Translate(title);

    public IReadOnlyList<string> Tags => [.. tags.Select(Language.Current.Translate)];

    public bool Matches(string table, IEnumerable<string> names) => names.Any(n => match.Any(p => p.Matches(table, n)));
}

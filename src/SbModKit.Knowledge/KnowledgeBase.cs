using SbModKit.Core.Domain;
using SbModKit.Core.Values;
using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace SbModKit.Knowledge;

/// <summary>
/// O que se sabe sobre as tabelas do jogo, lido dos arquivos de <c>knowledge/</c>. Os textos deles são em inglês, como os do
/// código, e são traduzidos só quando alguém os lê: a base continua aberta quando o usuário troca de idioma.
/// </summary>
public sealed class KnowledgeBase
{
    private readonly IReadOnlyList<KnownGroup> _groups;
    private readonly IReadOnlyList<KnownGroup> _moves;
    private readonly IReadOnlyList<(string Tag, IReadOnlyList<NamePattern> Patterns)> _tags;

    private KnowledgeBase(
        ArrayRules arrays, Catalog catalog, ReferenceFinder references, AssetReferenceFinder assets, IReadOnlyList<KnownGroup> groups,
        IReadOnlyList<KnownGroup> moves, IReadOnlyList<(string Tag, IReadOnlyList<NamePattern> Patterns)> tags)
    {
        Arrays = arrays;
        Catalog = catalog;
        References = references;
        Assets = assets;
        _groups = groups;
        _moves = moves;
        _tags = tags;
    }

    public ArrayRules Arrays { get; }

    public Catalog Catalog { get; }

    public ReferenceFinder References { get; }

    /// <summary>Que colunas citam assets do jogo pelo caminho (<c>knowledge/assets.yaml</c>).</summary>
    public AssetReferenceFinder Assets { get; }

    /// <param name="directory">Pasta dos arquivos; nulo = a que acompanha o programa.</param>
    public static KnowledgeBase Load(string? directory = null)
    {
        directory ??= Path.Combine(AppContext.BaseDirectory, "knowledge");
        var arrays = Read<ArraysFile>(directory, "arrays.yaml");
        var tables = Read<TablesFile>(directory, "tables.yaml");
        var references = Read<Dictionary<string, Dictionary<string, object>>>(directory, "references.yaml");
        var assets = Read<Dictionary<string, Dictionary<string, string>>>(directory, "assets.yaml");
        var groups = Read<List<GroupEntry>>(directory, "groups.yaml");
        var moves = Read<List<GroupEntry>>(directory, "moves.yaml");
        var tags = Read<Dictionary<string, List<string>>>(directory, "tags.yaml");
        return new KnowledgeBase(
            new ArrayRules(arrays.Keys, AsReadOnly(arrays.Sets), AsReadOnly(arrays.Positional)),
            new Catalog(tables.Tables.ToDictionary(t => t.Key, t => t.Value.ToInfo()), tables.Classes.ToDictionary(t => t.Key, t => t.Value.ToInfo()), tables.Values),
            new ReferenceFinder(references.ToDictionary(t => t.Key, IReadOnlyDictionary<string, IReadOnlyList<string>> (t) => t.Value.ToDictionary(c => c.Key, c => OneOrMany(c.Value)))),
            new AssetReferenceFinder(assets.ToDictionary(t => t.Key, IReadOnlyDictionary<string, string> (t) => t.Value)),
            [.. groups.Select(g => new KnownGroup(g.Title, Patterns(g.Match), g.Tags))],
            [.. moves.Select(g => new KnownGroup(g.Title, Patterns(g.Match), g.Tags))],
            [.. tags.Select(t => (t.Key, Patterns(t.Value)))]);
    }

    /// <summary>Primeira entrada de <c>groups.yaml</c> que reconhece algum dos nomes.</summary>
    public KnownGroup? KnownGroupOf(string table, IEnumerable<string> names) => KnownGroupOf([(table, names)]);

    public KnownGroup? KnownGroupOf(IEnumerable<(string Table, IEnumerable<string> Names)> items)
    {
        var all = items.Select(i => (i.Table, Names: i.Names.ToList())).ToList();
        return _groups.FirstOrDefault(g => all.Any(i => g.Matches(i.Table, i.Names)));
    }

    /// <summary>O título do grupo em que uma mudança solta ficaria, como "Dano de equilíbrio das habilidades"; nulo se nenhum a reconhece.</summary>
    public string? TitleOf(Change change)
    {
        var path = change.Path;
        if (path.Container is not { } row) return null;
        var value = change.Value is ScalarNode { Type: ScalarType.Str or ScalarType.Name } text ? text.Text : null;
        return KnownGroupOf(path.Scope, [.. new[] { path.Field.Segments.LastOrDefault(s => s.Kind is SegmentKind.Element or SegmentKind.Item)?.Key, row, value, path.Field.FieldNames }.OfType<string>(), .. References.Touched(change).Select(r => r.Name)])?.Title;
    }

    /// <summary>O nome, no jogo, do golpe a que uma linha pertence (<c>knowledge/moves.yaml</c>); nulo se ele não o nomeia.</summary>
    public string? MoveOf(string table, string row) => _moves.FirstOrDefault(m => m.Matches(table, [row]))?.Title;

    /// <summary>Todos os nomes de golpe, em inglês, como estão no arquivo.</summary>
    internal IEnumerable<(string Name, string Title)> Moves => _moves.Select(m => (m.Name, m.Title));

    /// <summary>Etiquetas da tabela e as que reconhecem algum dos nomes.</summary>
    public IEnumerable<string> TagsOf(string table, IReadOnlyList<string> names) =>
        _tags.Where(t => names.Any(n => t.Patterns.Any(p => p.Matches(table, n)))).Select(t => Language.Current.Translate(t.Tag))
            .Concat(Catalog.Table(table)?.Tags ?? [])
            .Distinct(StringComparer.OrdinalIgnoreCase);

    private static T Read<T>(string directory, string name)
    {
        var path = Path.Combine(directory, name);
        if (!File.Exists(path)) throw new KnowledgeException(Tr($"Couldn't find {path}."));
        try
        {
            using var reader = File.OpenText(path);
            return new DeserializerBuilder().WithNamingConvention(CamelCaseNamingConvention.Instance).Build().Deserialize<T>(reader)
                ?? throw new KnowledgeException(Tr($"{path} is empty."));
        }
        catch (YamlException e)
        {
            throw new KnowledgeException(Tr($"{path}, line {e.Start.Line}: {e.InnerException?.Message ?? e.Message}"), e);
        }
    }

    private static IReadOnlyList<NamePattern> Patterns(IEnumerable<string> texts) => [.. texts.Select(t => new NamePattern(t))];

    private static IReadOnlyList<string> OneOrMany(object value) =>
        value is List<object> many ? [.. many.Select(v => v.ToString()!)] : [value.ToString()!];

    private static Dictionary<string, IReadOnlyList<string>> AsReadOnly(Dictionary<string, List<string>> rules) =>
        rules.ToDictionary(r => r.Key, IReadOnlyList<string> (r) => r.Value);

    private sealed class ArraysFile
    {
        public List<string> Keys { get; set; } = [];

        public Dictionary<string, List<string>> Sets { get; set; } = [];

        public Dictionary<string, List<string>> Positional { get; set; } = [];
    }

    private sealed class TablesFile
    {
        public Dictionary<string, TableEntry> Tables { get; set; } = [];

        public Dictionary<string, TableEntry> Classes { get; set; } = [];

        public Dictionary<string, string> Values { get; set; } = [];
    }

    private sealed class TableEntry
    {
        public string Title { get; set; } = "";

        public string About { get; set; } = "";

        public List<string> Tags { get; set; } = [];

        public bool NewRows { get; set; } = true;

        public List<string> RowNames { get; set; } = [];

        public Dictionary<string, string> Columns { get; set; } = [];

        public TableInfo ToInfo() => new() { Title = Title, About = About, Tags = Tags, NewRows = NewRows, RowNames = RowNames, Columns = Columns };
    }

    private sealed class GroupEntry
    {
        public string Title { get; set; } = "";

        public List<string> Match { get; set; } = [];

        public List<string> Tags { get; set; } = [];
    }
}

/// <summary>Arquivo de conhecimento ausente ou mal escrito.</summary>
public sealed class KnowledgeException(string message, Exception? inner = null) : Exception(message, inner);

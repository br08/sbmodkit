namespace SbModKit.Core.Values;

/// <summary>Itens pendurados nos caminhos de valor a que se referem, para percorrê-los de fora para dentro.</summary>
public sealed class PathTree<T>
{
    private readonly Dictionary<PathSegment, PathTree<T>> _bySegment = [];
    private readonly List<PathTree<T>> _children = [];
    private readonly List<T> _items = [];

    private PathTree(PathSegment? segment) => Segment = segment;

    /// <summary>Último passo do caminho; nulo na raiz.</summary>
    public PathSegment? Segment { get; }

    /// <summary>Itens que se referem exatamente a este caminho, na ordem em que foram dados.</summary>
    public IReadOnlyList<T> Items => _items;

    /// <summary>Caminhos um passo para dentro, na ordem em que apareceram.</summary>
    public IReadOnlyList<PathTree<T>> Children => _children;

    public PathTree<T>? this[PathSegment segment] => _bySegment.GetValueOrDefault(segment);

    public static PathTree<T> Build(IEnumerable<T> items, Func<T, ValuePath> pathOf)
    {
        var root = new PathTree<T>(null);
        foreach (var item in items)
        {
            var node = root;
            foreach (var segment in pathOf(item).Segments) node = node.Enter(segment);
            node._items.Add(item);
        }
        return root;
    }

    /// <summary>Todos os itens daqui para dentro.</summary>
    public IEnumerable<T> All() => _items.Concat(_children.SelectMany(c => c.All()));

    private PathTree<T> Enter(PathSegment segment)
    {
        if (_bySegment.TryGetValue(segment, out var child)) return child;
        child = new PathTree<T>(segment);
        _bySegment.Add(segment, child);
        _children.Add(child);
        return child;
    }
}

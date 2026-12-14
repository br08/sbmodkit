namespace SbModKit.Knowledge.Grouping;

/// <summary>Conjuntos disjuntos sobre os índices de uma lista.</summary>
internal sealed class DisjointSets(int count)
{
    private readonly int[] _parent = [.. Enumerable.Range(0, count)];

    public int Find(int item)
    {
        while (_parent[item] != item) item = _parent[item] = _parent[_parent[item]];
        return item;
    }

    /// <summary>O menor índice representa o conjunto, para o resultado não depender da ordem das uniões.</summary>
    public void Union(int a, int b)
    {
        a = Find(a);
        b = Find(b);
        if (a != b) _parent[Math.Max(a, b)] = Math.Min(a, b);
    }

    public void UnionAll(IEnumerable<int> items)
    {
        int? first = null;
        foreach (var item in items)
        {
            if (first is null) first = item;
            else Union(first.Value, item);
        }
    }
}

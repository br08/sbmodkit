using SbModKit.Core.Domain;
using SbModKit.Core.Json;
using SbModKit.Core.Values;

namespace SbModKit.Diff;

/// <summary>
/// Compara duas árvores de valores e devolve só as entradas diferentes, cada uma no menor alcance
/// possível: struct por campo, lista por chave, JSON embutido por dentro (§5).
/// </summary>
public sealed class TreeDiffer(ArrayRules rules, string scope)
{
    private static readonly ListNode EmptyJsonList = new("json", [], isJson: true);

    private readonly List<Change> _changes = [];
    private readonly List<Message> _warnings = [];

    public IReadOnlyList<Change> Changes => _changes;

    public IReadOnlyList<Message> Warnings => _warnings;

    public void Compare(EntryPath path, ValueNode vanilla, ValueNode mod)
    {
        if (vanilla.SameValue(mod)) return;
        switch (vanilla, mod)
        {
            case (StructNode a, StructNode b) when a.IsJson == b.IsJson && (a.IsJson || a.TypeName.Equals(b.TypeName, StringComparison.OrdinalIgnoreCase)):
                CompareMembers(path, a, b);
                break;
            case (ListNode a, ListNode b) when a.IsJson == b.IsJson:
                CompareLists(path, a, b, a, b);
                break;
            case (MapNode a, MapNode b):
                CompareMaps(path, a, b);
                break;
            case (JsonCellNode a, JsonCellNode b):
                CompareCells(path, a, b, a.Root, b.Root);
                break;
            // Célula vazia e lista vazia são a mesma coisa: preencher uma célula é acrescentar elementos.
            case (ScalarNode { IsEmptyString: true } a, JsonCellNode { Root: ListNode } b):
                CompareCells(path, a, b, EmptyJsonList, b.Root);
                break;
            case (JsonCellNode { Root: ListNode } a, ScalarNode { IsEmptyString: true } b):
                CompareCells(path, a, b, a.Root, EmptyJsonList);
                break;
            default:
                WarnIfBrokenJson(path, vanilla, isGame: true);
                WarnIfBrokenJson(path, mod, isGame: false);
                Add(path, ChangeKind.Modified, vanilla, mod);
                break;
        }
    }

    private void CompareMembers(EntryPath path, StructNode vanilla, StructNode mod)
    {
        foreach (var (name, ours) in vanilla.Members)
        {
            var inner = Inside(path, PathSegment.Field(name));
            if (mod[name] is { } theirs) Compare(inner, ours, theirs);
            else if (vanilla.IsJson) Add(inner, ChangeKind.Removed, ours, null);
            else Compare(inner, ours, DefaultNode.Instance);
        }
        foreach (var (name, theirs) in mod.Members)
        {
            if (vanilla[name] is not null) continue;
            var inner = Inside(path, PathSegment.Field(name));
            if (vanilla.IsJson) Add(inner, ChangeKind.Added, null, theirs);
            else Compare(inner, DefaultNode.Instance, theirs);
        }
    }

    private void CompareCells(EntryPath path, ValueNode vanilla, ValueNode mod, ValueNode vanillaRoot, ValueNode modRoot)
    {
        switch (vanillaRoot, modRoot)
        {
            case (StructNode a, StructNode b):
                CompareMembers(path, a, b);
                break;
            case (ListNode a, ListNode b):
                CompareLists(path, a, b, vanilla, mod);
                break;
            default:
                Add(path, ChangeKind.Modified, vanilla, mod);
                break;
        }
    }

    /// <param name="vanillaOwner">Nó que aparece na mudança quando a lista só pode ser comparada inteira: a própria lista ou a célula que a contém.</param>
    /// <param name="modOwner">O mesmo, do lado do mod.</param>
    private void CompareLists(EntryPath path, ListNode vanilla, ListNode mod, ValueNode vanillaOwner, ValueNode modOwner)
    {
        if (ListAligner.Align(rules, scope, path.Field.FieldNames, vanilla, mod) is not { } alignment)
        {
            Add(path, ChangeKind.Modified, vanillaOwner, modOwner);
            return;
        }

        var theirs = new Dictionary<PathSegment, int>();
        for (var i = 0; i < alignment.Mod.Count; i++) theirs.Add(alignment.Mod[i], i);
        var ours = alignment.Vanilla.ToHashSet();
        for (var i = 0; i < alignment.Vanilla.Count; i++)
        {
            var inner = Inside(path, alignment.Vanilla[i]);
            if (theirs.TryGetValue(alignment.Vanilla[i], out var match)) Compare(inner, vanilla.Items[i], mod.Items[match]);
            else Add(inner, ChangeKind.Removed, vanilla.Items[i], null);
        }
        for (var i = 0; i < alignment.Mod.Count; i++)
        {
            if (!ours.Contains(alignment.Mod[i])) Add(Inside(path, alignment.Mod[i]), ChangeKind.Added, null, mod.Items[i], new Placement(alignment.Mod, i));
        }

        // Só conta como reordenação se os elementos que já existiam trocaram de ordem entre si.
        var before = alignment.Vanilla.Where(theirs.ContainsKey).ToList();
        var after = alignment.Mod.Where(ours.Contains).ToList();
        if (!before.SequenceEqual(after)) Add(Inside(path, PathSegment.Order), ChangeKind.Modified, ToOrder(before), ToOrder(after));
    }

    private void CompareMaps(EntryPath path, MapNode vanilla, MapNode mod)
    {
        if (ListAligner.Identify(vanilla) is not { } ours || ListAligner.Identify(mod) is not { } theirs)
        {
            Add(path, ChangeKind.Modified, vanilla, mod);
            return;
        }
        var positions = new Dictionary<PathSegment, int>();
        for (var i = 0; i < theirs.Count; i++) positions.Add(theirs[i], i);
        for (var i = 0; i < ours.Count; i++)
        {
            var inner = Inside(path, ours[i]);
            if (positions.Remove(ours[i], out var match)) Compare(inner, vanilla.Entries[i].Value, mod.Entries[match].Value);
            else Add(inner, ChangeKind.Removed, vanilla.Entries[i].Value, null);
        }
        // O que sobrou só existe no mod.
        foreach (var i in positions.Values.Order())
        {
            Add(Inside(path, theirs[i]), ChangeKind.Added, null, mod.Entries[i].Value, new Placement(theirs, i, mod.Entries[i].Key));
        }
    }

    private void WarnIfBrokenJson(EntryPath path, ValueNode node, bool isGame)
    {
        if (node is ScalarNode { Type: ScalarType.Str } cell && JsonText.TryParse(cell.Text, out var error) is null && error is not null)
        {
            _warnings.Add(isGame
                ? Message.Of($"{path.Local}: the game's JSON is malformed ({error}), and the cell was compared as text.")
                : Message.Of($"{path.Local}: the mod's JSON is malformed ({error}), and the cell was compared as text."));
        }
    }

    private void Add(EntryPath path, ChangeKind kind, ValueNode? vanilla, ValueNode? value, Placement? placement = null) =>
        _changes.Add(new Change { Path = path, Kind = kind, Vanilla = vanilla, Value = value, Placement = placement });

    private static EntryPath Inside(EntryPath path, PathSegment segment) => path.WithField(path.Field.Append(segment));

    private static ListNode ToOrder(IEnumerable<PathSegment> segments) =>
        new("ordem", [.. segments.Select(s => new ScalarNode(ScalarType.Name, s.Key + (s.Occurrence > 1 ? $"#{s.Occurrence}" : "")) { Source = s })]);
}

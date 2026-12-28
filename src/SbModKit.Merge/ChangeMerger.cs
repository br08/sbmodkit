using SbModKit.Core.Domain;
using SbModKit.Core.Values;
using SbModKit.Diff;

namespace SbModKit.Merge;

/// <summary>O que um mod muda em relação ao jogo.</summary>
/// <param name="Mod">ID do mod.</param>
public sealed record ModChanges(string Mod, IReadOnlyList<Change> Changes);

/// <summary>
/// Junta as mudanças de vários mods por valor, seguindo a tabela da §5.1. Arquivo em comum ou linha em
/// comum não é disputa: só há conflito quando dois mods querem a mesma entrada de jeitos diferentes, ou
/// quando um troca inteira uma entrada em que o outro mexe por dentro.
/// </summary>
public sealed class ChangeMerger(AssetDiffer differ)
{
    /// <param name="mods">A ordem decide só onde ficam as entradas novas.</param>
    public MergeOutcome Merge(IReadOnlyList<ModChanges> mods)
    {
        var accepted = new List<MergedChange>();
        var conflicts = new List<Conflict>();
        foreach (var asset in mods.SelectMany(m => m.Changes.Select(c => new Vote(m.Mod, c))).GroupBy(v => v.Change.Path.Asset, StringComparer.OrdinalIgnoreCase))
        {
            new Session(differ, accepted, conflicts, newEntryOf: null).Visit(asset);
        }
        return new MergeOutcome(accepted, conflicts);
    }

    private readonly record struct Vote(string Mod, Change Change);

    /// <param name="newEntryOf">
    /// Mods donos da entrada nova que está sendo mesclada por dentro; nulo fora de uma. Não havendo
    /// versão do jogo, a deles faz o papel dela, e ninguém pode mudá-la sem que eles sejam ouvidos.
    /// </param>
    private sealed class Session(AssetDiffer differ, List<MergedChange> accepted, List<Conflict> conflicts, IReadOnlyList<string>? newEntryOf)
    {
        public void Visit(IEnumerable<Vote> votes) => Visit(PathTree<Vote>.Build(votes, v => AddressOf(v.Change.Path)), depth: -1);

        /// <param name="depth">Passos do campo até aqui; a linha é 0 e o asset, -1.</param>
        private void Visit(PathTree<Vote> node, int depth)
        {
            if (node.Items.Count == 0)
            {
                var ambiguous = FindAmbiguous(node);
                if (ambiguous.Count > 0) AddConflict(node, depth, whole: [], inside: ambiguous);
                foreach (var child in node.Children)
                {
                    if (ambiguous.Count == 0 || !child.All().Any(ambiguous.Contains)) Visit(child, depth + 1);
                }
                return;
            }

            var inside = node.Children.SelectMany(c => c.All()).ToList();
            if (inside.Count == 0 && !OwnerHasValue(node))
            {
                var first = node.Items[0].Change;
                if (node.Items.Skip(1).All(v => v.Change.HasSameEffect(first)))
                {
                    accepted.Add(new MergedChange(first, [.. node.Items.Select(v => v.Mod)]));
                    return;
                }
                if (node.Items.All(v => v.Change is { Kind: ChangeKind.Added, Path.Export: not null }) && TryMergeNewEntry(node.Items)) return;
            }
            AddConflict(node, depth, node.Items, inside);
        }

        /// <summary>
        /// Dois mods criam a mesma entrada com conteúdo diferente: junta campo a campo. O que só um deles
        /// tem entra; o que os dois têm diferente é conflito só naquele campo.
        /// </summary>
        /// <returns>Falso se a entrada é um valor simples, que não tem campos para juntar.</returns>
        private bool TryMergeNewEntry(IReadOnlyList<Vote> votes)
        {
            var first = votes[0].Change;
            var owners = votes.Where(v => v.Change.HasSameEffect(first)).Select(v => v.Mod).ToList();
            var inner = votes
                .Where(v => !owners.Contains(v.Mod))
                .SelectMany(v => differ.CompareValues(first.Path, first.Value!, v.Change.Value!).Changes
                    // O que só os donos têm já está na entrada deles.
                    .Where(c => Exists(c.Value))
                    .Select(c => new Vote(v.Mod, c)))
                .ToList();
            if (inner.Any(v => v.Change.Path.Equals(first.Path))) return false;
            accepted.Add(new MergedChange(first, owners));
            new Session(differ, accepted, conflicts, owners).Visit(inner);
            return true;
        }

        private bool OwnerHasValue(PathTree<Vote> node) => newEntryOf is not null && node.Items.Any(v => Exists(v.Change.Vanilla));

        private void AddConflict(PathTree<Vote> node, int depth, IReadOnlyList<Vote> whole, IReadOnlyList<Vote> inside)
        {
            var sample = node.All().First().Change.Path;
            var path = depth < 0 ? new EntryPath(sample.Asset) : sample.WithField(ValuePath.Of([.. sample.Field.Segments.Take(depth)]));
            var sides = new List<ConflictSide>();
            if (OwnerHasValue(node))
            {
                var value = node.Items.Select(v => v.Change.Vanilla).First(Exists)!;
                sides.Add(new ConflictSide { Mods = newEntryOf!, Value = value, Changes = [new Change { Path = path, Kind = ChangeKind.Modified, Value = value }] });
            }
            foreach (var vote in whole)
            {
                var same = sides.FindIndex(s => s.Changes[0].HasSameEffect(vote.Change));
                if (same >= 0) sides[same] = sides[same] with { Mods = [.. sides[same].Mods, vote.Mod] };
                else sides.Add(new ConflictSide { Mods = [vote.Mod], Value = vote.Change.Value, Changes = [vote.Change] });
            }
            var partial = inside.GroupBy(v => v.Mod).Select(g => new ModChanges(g.Key, [.. g.Select(v => v.Change)])).ToList();
            if (whole.Count > 0 && partial.Count > 1 && new ChangeMerger(differ).Merge(partial) is { Conflicts: [] } together)
            {
                // Entre si, eles se entendem: são um lado só contra quem troca tudo.
                sides.Add(new ConflictSide { Mods = [.. partial.Select(p => p.Mod)], IsPartial = true, Changes = [.. together.Accepted.Select(a => a.Change)] });
            }
            else
            {
                sides.AddRange(partial.Select(p => new ConflictSide { Mods = [p.Mod], IsPartial = true, Changes = p.Changes }));
            }
            var vanilla = newEntryOf is null ? whole.Select(v => v.Change.Vanilla).FirstOrDefault(v => v is not null) : null;
            conflicts.Add(new Conflict(path, vanilla, sides) { CanKeepVanilla = newEntryOf is null });
        }

        /// <summary>
        /// Votos numa lista que não dá para juntar elemento a elemento: ou os mods identificam os elementos
        /// por chaves diferentes, ou mexem em elementos com a mesma chave sem concordar sobre quais entram,
        /// saem ou mudam de lugar. Nesse caso, o número de cada repetido quer dizer coisas diferentes neles.
        /// </summary>
        private static List<Vote> FindAmbiguous(PathTree<Vote> list)
        {
            var elements = list.Children.Where(c => c.Segment!.Kind is SegmentKind.Element or SegmentKind.Item).ToList();
            if (elements.Count < 2) return [];
            if (elements.DistinctBy(c => (c.Segment!.Kind, c.Segment.Name.ToLowerInvariant())).Count() > 1) return [.. list.All()];

            var orders = list[PathSegment.Order]?.Items ?? [];
            var ambiguous = new HashSet<Vote>();
            foreach (var key in elements.Where(c => c.Segment!.Kind == SegmentKind.Element).GroupBy(c => c.Segment!.Key, StringComparer.OrdinalIgnoreCase))
            {
                if (key.All(c => c.Segment!.Occurrence < 2) && !orders.Any(o => Cited(o, key.Key).Count() > 1)) continue;
                var votes = key.SelectMany(c => c.All()).Concat(orders.Where(o => Cited(o, key.Key).Any())).ToList();
                if (votes.GroupBy(v => v.Mod).Select(g => StructureOf(g, key.Key)).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1) ambiguous.UnionWith(votes);
            }
            return [.. ambiguous];
        }

        /// <summary>O que um mod faz com a quantidade e a ordem dos elementos que têm esta chave.</summary>
        private static string StructureOf(IEnumerable<Vote> votes, string key) => string.Join('\n', votes.Select(v => v.Change switch
        {
            { Path.Field.Segments: [.., { Kind: SegmentKind.Order }] } => $"order {string.Join(' ', Cited(v, key))}",
            { Kind: ChangeKind.Added, Path.Field.Segments: [.., { Kind: SegmentKind.Element } element], Placement: var place } when element.Key.Equals(key, StringComparison.OrdinalIgnoreCase) =>
                $"adds {element} among {string.Join(' ', place?.Siblings.Where(s => s.Key.Equals(key, StringComparison.OrdinalIgnoreCase)) ?? [])}",
            { Kind: ChangeKind.Removed, Path.Field.Segments: [.., { Kind: SegmentKind.Element } element] } when element.Key.Equals(key, StringComparison.OrdinalIgnoreCase) => $"removes {element}",
            _ => "",
        }).Where(s => s.Length > 0).Order(StringComparer.Ordinal));

        /// <summary>Elementos com esta chave que uma mudança de ordem cita.</summary>
        private static IEnumerable<PathSegment> Cited(Vote order, string key) =>
            ((ListNode)order.Change.Value!).Items.Select(i => i.Source).OfType<PathSegment>().Where(s => s.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
    }

    private static bool Exists(ValueNode? value) => value is not (null or DefaultNode);

    /// <summary>Endereço dentro do asset como um caminho só: a linha, ou o objeto, é o primeiro passo.</summary>
    private static ValuePath AddressOf(EntryPath path) =>
        (path.Row ?? path.Export) is { } first ? ValuePath.Of([PathSegment.Entry(first), .. path.Field.Segments]) : ValuePath.Empty;
}

using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Core.Values;
using SbModKit.Diff;

namespace SbModKit.Edit;

/// <summary>Valor que o usuário digitou para uma entrada.</summary>
public sealed record CustomValue(EntryPath Path, string Text);

public static class CustomValues
{
    /// <summary>
    /// Põe valores digitados por cima das mudanças aceitas de um asset. As linhas (ou objetos) atingidas são
    /// comparadas de novo com as do jogo: digitar o valor do jogo desfaz a mudança, e trocar um JSON
    /// inteiro vira só o que nele ficou diferente.
    /// </summary>
    /// <param name="vanilla">O asset do jogo, recém-lido.</param>
    /// <param name="accepted">Mudanças aceitas deste asset.</param>
    /// <exception cref="EditException">A entrada não existe ou o texto não serve para ela.</exception>
    public static IReadOnlyList<Change> Apply(AssetDiffer differ, string gamePath, AssetTree vanilla, IReadOnlyList<Change> accepted, IEnumerable<CustomValue> values)
    {
        var what = vanilla.Table is null ? "o objeto" : "a linha";
        var result = accepted.ToList();
        foreach (var group in values.GroupBy(v => v.Path.Container ?? "", StringComparer.OrdinalIgnoreCase))
        {
            var mine = result.Where(c => string.Equals(c.Path.Container, group.Key, StringComparison.OrdinalIgnoreCase)).ToList();
            var whole = mine.FirstOrDefault(c => c.Path.Field.IsEmpty);
            if (whole is { Kind: ChangeKind.Removed }) throw new EditException($"O mod tira {what} {group.Key} de {GamePath.ShortName(gamePath)}. Desligue essa mudança para poder mexer ali.");
            var original = vanilla.Find(group.Key);
            var current = whole?.Value ?? (original is { } found ? ValueEditor.Apply(found.Value, mine) : null);
            if (current is null) throw new EditException($"{GamePath.ShortName(gamePath)} não tem {what} \"{group.Key}\".");

            foreach (var value in group) current = Set(current, value);
            result.RemoveAll(mine.Contains);
            if (whole is not null) result.Add(whole with { Value = current });
            else result.AddRange(differ.CompareValues(PathOf(original!.Value.Name), original.Value.Value, current).Changes);
        }
        return result;

        EntryPath PathOf(string container) => vanilla.Table is null ? new EntryPath(gamePath, container) : new EntryPath(gamePath, EntryPath.TableExport, container);
    }

    private static string SimilarColumns(StructNode row, string column)
    {
        var similar = row.Members.Select(m => m.Name).Where(n => n.Contains(column, StringComparison.OrdinalIgnoreCase) || column.Contains(n, StringComparison.OrdinalIgnoreCase)).Take(8).ToList();
        return similar.Count == 0 ? "" : $" Parecidas: {string.Join(", ", similar)}.";
    }

    private static ValueNode Set(ValueNode row, CustomValue value)
    {
        if (value.Path.Field.IsEmpty) throw new EditException($"Falta dizer qual campo de {value.Path.Container} mudar.");
        var column = value.Path.Field.Segments[0].Name;
        if (((StructNode)row)[column] is null) throw new EditException($"{value.Path.Scope} não tem a coluna \"{column}\".{SimilarColumns((StructNode)row, column)}");
        var current = ValueLookup.Find(row, value.Path.Field)
            ?? throw new EditException($"{value.Path.Local}: não existe. Para acrescentar um elemento ou um campo a um JSON, digite o JSON inteiro que o contém.");
        try
        {
            return ValueEditor.Apply(row, [new Change { Path = value.Path, Kind = ChangeKind.Modified, Value = TypedValue.Parse(current, value.Text) }]);
        }
        catch (EditException e)
        {
            throw new EditException($"{value.Path.Local}: {e.Message}");
        }
    }
}

using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Core.Values;
using SbModKit.Diff;

namespace SbModKit.Edit;

/// <summary>Valor que o usuário digitou para uma entrada de uma tabela.</summary>
public sealed record CustomValue(EntryPath Path, string Text);

public static class CustomValues
{
    /// <summary>
    /// Põe valores digitados por cima das mudanças aceitas de uma tabela. As linhas atingidas são
    /// comparadas de novo com as do jogo: digitar o valor do jogo desfaz a mudança, e trocar um JSON
    /// inteiro vira só o que nele ficou diferente.
    /// </summary>
    /// <param name="vanilla">Tabela do jogo, recém-lida.</param>
    /// <exception cref="EditException">A entrada não existe ou o texto não serve para ela.</exception>
    public static IReadOnlyList<Change> Apply(AssetDiffer differ, string gamePath, TableTree vanilla, IReadOnlyList<Change> accepted, IEnumerable<CustomValue> values)
    {
        var result = accepted.ToList();
        foreach (var group in values.GroupBy(v => v.Path.Row ?? "", StringComparer.OrdinalIgnoreCase))
        {
            var mine = result.Where(c => string.Equals(c.Path.Row, group.Key, StringComparison.OrdinalIgnoreCase)).ToList();
            var whole = mine.FirstOrDefault(c => c.Path.Field.IsEmpty);
            if (whole is { Kind: ChangeKind.Removed }) throw new EditException($"O mod tira a linha {group.Key} de {GamePath.ShortName(gamePath)}. Desligue essa mudança para poder editar a linha.");
            var original = vanilla[group.Key];
            var row = whole?.Value ?? (original is null ? null : ValueEditor.Apply(original, mine));
            if (row is null) throw new EditException($"{GamePath.ShortName(gamePath)} não tem a linha \"{group.Key}\".");

            foreach (var value in group) row = Set(row, value);
            result.RemoveAll(mine.Contains);
            if (whole is not null) result.Add(whole with { Value = row });
            else result.AddRange(differ.CompareValues(new EntryPath(gamePath, EntryPath.TableExport, vanilla.RowNames.First(r => r.Equals(group.Key, StringComparison.OrdinalIgnoreCase))), original!, row).Changes);
        }
        return result;
    }

    private static string SimilarColumns(StructNode row, string column)
    {
        var similar = row.Members.Select(m => m.Name).Where(n => n.Contains(column, StringComparison.OrdinalIgnoreCase) || column.Contains(n, StringComparison.OrdinalIgnoreCase)).Take(8).ToList();
        return similar.Count == 0 ? "" : $" Parecidas: {string.Join(", ", similar)}.";
    }

    private static ValueNode Set(ValueNode row, CustomValue value)
    {
        if (value.Path.Field.IsEmpty) throw new EditException($"Falta dizer qual campo da linha {value.Path.Row} mudar.");
        var column = value.Path.Field.Segments[0].Name;
        if (((StructNode)row)[column] is null) throw new EditException($"{GamePath.ShortName(value.Path.Asset)} não tem a coluna \"{column}\".{SimilarColumns((StructNode)row, column)}");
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

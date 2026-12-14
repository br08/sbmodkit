namespace SbModKit.Core.Domain;

/// <summary>
/// Linha de uma tabela. A tabela vai pelo nome curto (<c>EffectTable</c>), como nas regras de
/// <c>knowledge/</c>. Maiúsculas não contam, como no motor.
/// </summary>
public readonly struct RowId(string table, string row) : IEquatable<RowId>
{
    public string Table { get; } = table;

    public string Row { get; } = row;

    public bool Equals(RowId other) =>
        string.Equals(Table, other.Table, StringComparison.OrdinalIgnoreCase) && string.Equals(Row, other.Row, StringComparison.OrdinalIgnoreCase);

    public override bool Equals(object? obj) => obj is RowId other && Equals(other);

    public override int GetHashCode() =>
        HashCode.Combine(Table.GetHashCode(StringComparison.OrdinalIgnoreCase), Row.GetHashCode(StringComparison.OrdinalIgnoreCase));

    public override string ToString() => $"{Table}/{Row}";
}

/// <summary>Quem, no jogo sem mods, cita uma linha: serve para explicar o que a dispara.</summary>
/// <param name="Column">Coluna que faz a citação.</param>
/// <param name="Count">Quantas linhas citam.</param>
/// <param name="Examples">Algumas dessas linhas.</param>
public sealed record RowCallers(string Table, string Row, string SourceTable, string Column, int Count, IReadOnlyList<string> Examples);

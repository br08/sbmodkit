using System.Text.Json;
using Microsoft.Data.Sqlite;
using SbModKit.Core.Domain;

namespace SbModKit.Cache;

/// <summary>
/// Grafo de citações entre as linhas do jogo, gravado uma vez. A chave junta o build e a versão das
/// regras: se qualquer um mudar, o grafo é refeito.
/// </summary>
public sealed class CallerStore(CacheDatabase database)
{
    public async Task<bool> ContainsAsync(string graph, CancellationToken cancellation = default)
    {
        await using var connection = database.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT 1 FROM caller_graph WHERE graph = $graph";
        command.Parameters.AddWithValue("$graph", graph);
        return await command.ExecuteScalarAsync(cancellation) is not null;
    }

    public async Task SaveAsync(string graph, IEnumerable<RowCallers> callers, CancellationToken cancellation = default)
    {
        await using var connection = database.Open();
        await using var transaction = connection.BeginTransaction(deferred: false);
        await using var insert = connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = """
            INSERT OR REPLACE INTO caller (graph, target_table, target_row, source_table, source_column, count, examples)
            VALUES ($graph, $targetTable, $targetRow, $sourceTable, $sourceColumn, $count, $examples)
            """;
        insert.Parameters.AddWithValue("$graph", graph);
        var targetTable = insert.Parameters.Add("$targetTable", SqliteType.Text);
        var targetRow = insert.Parameters.Add("$targetRow", SqliteType.Text);
        var sourceTable = insert.Parameters.Add("$sourceTable", SqliteType.Text);
        var sourceColumn = insert.Parameters.Add("$sourceColumn", SqliteType.Text);
        var count = insert.Parameters.Add("$count", SqliteType.Integer);
        var examples = insert.Parameters.Add("$examples", SqliteType.Text);
        foreach (var caller in callers)
        {
            cancellation.ThrowIfCancellationRequested();
            targetTable.Value = caller.Table;
            targetRow.Value = caller.Row;
            sourceTable.Value = caller.SourceTable;
            sourceColumn.Value = caller.Column;
            count.Value = caller.Count;
            examples.Value = JsonSerializer.Serialize(caller.Examples);
            insert.ExecuteNonQuery();
        }
        await using var done = connection.CreateCommand();
        done.Transaction = transaction;
        done.CommandText = "INSERT OR REPLACE INTO caller_graph (graph) VALUES ($graph)";
        done.Parameters.AddWithValue("$graph", graph);
        await done.ExecuteNonQueryAsync(cancellation);
        await transaction.CommitAsync(cancellation);
    }

    /// <summary>Quem cita cada uma das linhas.</summary>
    public async Task<IReadOnlyList<RowCallers>> FindAsync(string graph, IEnumerable<RowId> rows, CancellationToken cancellation = default)
    {
        await using var connection = database.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT source_table, source_column, count, examples FROM caller
            WHERE graph = $graph AND target_table = $table AND target_row = $row
            """;
        command.Parameters.AddWithValue("$graph", graph);
        var table = command.Parameters.Add("$table", SqliteType.Text);
        var row = command.Parameters.Add("$row", SqliteType.Text);
        var found = new List<RowCallers>();
        foreach (var target in rows.Distinct())
        {
            cancellation.ThrowIfCancellationRequested();
            table.Value = target.Table;
            row.Value = target.Row;
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                found.Add(new RowCallers(
                    target.Table, target.Row, reader.GetString(0), reader.GetString(1), reader.GetInt32(2),
                    JsonSerializer.Deserialize<List<string>>(reader.GetString(3))!));
            }
        }
        return found;
    }
}

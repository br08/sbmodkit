using SbModKit.Toolchain;

namespace SbModKit.Cache;

/// <summary>Índice ID ↔ caminho de todos os pacotes do vanilla, gravado uma vez por build.</summary>
/// <param name="notify">Recebe um aviso quando o índice precisa ser montado, o que demora.</param>
public sealed class PackageIndexStore(CacheDatabase database, Retoc retoc, Action<string>? notify = null)
{
    public async Task<IPackageIndex> GetAsync(string buildId, string paksDirectory, CancellationToken cancellation = default)
    {
        if (await ReadCountAsync(buildId, cancellation) is { } count) return new StoredIndex(database, buildId, count);
        notify?.Invoke(Tr("Indexing the game's assets (only the first time for this build)…"));
        var chunks = await retoc.ListAsync(paksDirectory, includeImports: true, cancellation);
        await SaveAsync(buildId, chunks, cancellation);
        return new StoredIndex(database, buildId, await ReadCountAsync(buildId, cancellation) ?? 0);
    }

    private async Task<int?> ReadCountAsync(string buildId, CancellationToken cancellation)
    {
        await using var connection = database.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT count FROM package_index WHERE build = $build";
        command.Parameters.AddWithValue("$build", buildId);
        return await command.ExecuteScalarAsync(cancellation) is long count ? (int)count : null;
    }

    internal async Task SaveAsync(string buildId, IReadOnlyCollection<ContainerChunk> chunks, CancellationToken cancellation)
    {
        await using var connection = database.Open();
        await using var transaction = connection.BeginTransaction(deferred: false);
        await using var insert = connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = "INSERT OR IGNORE INTO package (build, package_id, file_path, game_path, imported) VALUES ($build, $id, $file, $game, $imported)";
        insert.Parameters.AddWithValue("$build", buildId);
        var id = insert.Parameters.Add("$id", Microsoft.Data.Sqlite.SqliteType.Integer);
        var file = insert.Parameters.Add("$file", Microsoft.Data.Sqlite.SqliteType.Text);
        var game = insert.Parameters.Add("$game", Microsoft.Data.Sqlite.SqliteType.Text);
        var isImported = insert.Parameters.Add("$imported", Microsoft.Data.Sqlite.SqliteType.Integer);
        var imported = chunks.SelectMany(c => c.ImportedPackages).ToHashSet();
        var count = 0;
        foreach (var chunk in chunks)
        {
            if (!chunk.IsPackage || chunk.FilePath is null) continue;
            // O SQLite só tem inteiros com sinal; a conversão preserva os 64 bits.
            id.Value = unchecked((long)chunk.PackageId!.Value);
            file.Value = chunk.FilePath;
            game.Value = chunk.GamePath;
            isImported.Value = imported.Contains(chunk.PackageId!.Value) ? 1 : 0;
            count += insert.ExecuteNonQuery();
        }
        if (count == 0) throw new ToolchainException(Tr("retoc didn't list any package from the game."));

        await using var done = connection.CreateCommand();
        done.Transaction = transaction;
        done.CommandText = "INSERT OR REPLACE INTO package_index (build, count) VALUES ($build, (SELECT COUNT(*) FROM package WHERE build = $build))";
        done.Parameters.AddWithValue("$build", buildId);
        await done.ExecuteNonQueryAsync(cancellation);
        await transaction.CommitAsync(cancellation);
    }

    private sealed class StoredIndex(CacheDatabase database, string buildId, int count) : IPackageIndex
    {
        public int Count => count;

        public string? FilePathOf(ulong packageId)
        {
            using var connection = database.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT file_path FROM package WHERE build = $build AND package_id = $id";
            command.Parameters.AddWithValue("$build", buildId);
            command.Parameters.AddWithValue("$id", unchecked((long)packageId));
            return command.ExecuteScalar() as string;
        }

        public string? FilePathOf(string gamePath)
        {
            using var connection = database.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT file_path FROM package INDEXED BY package_by_path WHERE build = $build AND game_path = $path";
            command.Parameters.AddWithValue("$build", buildId);
            command.Parameters.AddWithValue("$path", gamePath);
            return command.ExecuteScalar() as string;
        }

        public bool IsImported(string gamePath)
        {
            using var connection = database.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT imported FROM package INDEXED BY package_by_path WHERE build = $build AND game_path = $path";
            command.Parameters.AddWithValue("$build", buildId);
            command.Parameters.AddWithValue("$path", gamePath);
            return command.ExecuteScalar() is 1L;
        }

        public IReadOnlyList<string> FindUnder(string folder)
        {
            using var connection = database.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT game_path FROM package WHERE build = $build AND substr(game_path, 1, length($folder)) = $folder COLLATE NOCASE ORDER BY game_path";
            command.Parameters.AddWithValue("$build", buildId);
            command.Parameters.AddWithValue("$folder", folder);
            using var reader = command.ExecuteReader();
            var found = new List<string>();
            while (reader.Read()) found.Add(reader.GetString(0));
            return found;
        }
    }
}

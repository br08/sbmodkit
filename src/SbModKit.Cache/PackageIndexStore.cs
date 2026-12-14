using SbModKit.Toolchain;

namespace SbModKit.Cache;

/// <summary>Índice ID ↔ caminho de todos os pacotes do vanilla, gravado uma vez por build.</summary>
public sealed class PackageIndexStore(CacheDatabase database, Retoc retoc)
{
    public async Task<IPackageIndex> GetAsync(string buildId, string paksDirectory, CancellationToken cancellation = default)
    {
        if (await ReadCountAsync(buildId, cancellation) is { } count) return new StoredIndex(database, buildId, count);
        var chunks = await retoc.ListAsync(paksDirectory, cancellation: cancellation);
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

    internal async Task SaveAsync(string buildId, IEnumerable<ContainerChunk> chunks, CancellationToken cancellation)
    {
        await using var connection = database.Open();
        await using var transaction = connection.BeginTransaction(deferred: false);
        await using var insert = connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = "INSERT OR IGNORE INTO package (build, package_id, file_path) VALUES ($build, $id, $path)";
        insert.Parameters.AddWithValue("$build", buildId);
        var id = insert.Parameters.Add("$id", Microsoft.Data.Sqlite.SqliteType.Integer);
        var path = insert.Parameters.Add("$path", Microsoft.Data.Sqlite.SqliteType.Text);
        var count = 0;
        foreach (var chunk in chunks)
        {
            if (!chunk.IsPackage || chunk.FilePath is null) continue;
            // O SQLite só tem inteiros com sinal; a conversão preserva os 64 bits.
            id.Value = unchecked((long)chunk.PackageId!.Value);
            path.Value = chunk.FilePath;
            count += insert.ExecuteNonQuery();
        }
        if (count == 0) throw new ToolchainException("O retoc não listou nenhum pacote do jogo.");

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
            if (!TryToFilePath(gamePath, out var asset)) return null;
            using var connection = database.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT file_path FROM package WHERE build = $build AND file_path IN ($asset, $map)";
            command.Parameters.AddWithValue("$build", buildId);
            command.Parameters.AddWithValue("$asset", asset);
            command.Parameters.AddWithValue("$map", Path.ChangeExtension(asset, ".umap"));
            return command.ExecuteScalar() as string;
        }

        private static bool TryToFilePath(string gamePath, out string filePath)
        {
            try
            {
                filePath = Core.GamePath.ToFilePath(gamePath);
                return true;
            }
            catch (ArgumentException)
            {
                // Conteúdo de plugin do autor do mod: nunca é um asset do vanilla.
                filePath = "";
                return false;
            }
        }
    }
}

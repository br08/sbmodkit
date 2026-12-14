using SbModKit.Core;

namespace SbModKit.Cache;

/// <summary>Guarda o hash de cada arquivo enquanto tamanho e data de modificação não mudarem.</summary>
public sealed class CachedFileHasher(CacheDatabase database, IFileHasher? inner = null) : IFileHasher
{
    private readonly IFileHasher _inner = inner ?? FileHasher.Instance;

    public async Task<string> Sha256Async(string path, CancellationToken cancellation = default)
    {
        var info = new FileInfo(Path.GetFullPath(path));
        if (!info.Exists) throw new FileNotFoundException($"Arquivo não encontrado: {path}", path);
        var mtime = info.LastWriteTimeUtc.Ticks;

        await using var connection = database.Open();
        await using (var query = connection.CreateCommand())
        {
            query.CommandText = "SELECT sha256 FROM file_hash WHERE path = $path AND size = $size AND mtime = $mtime";
            query.Parameters.AddWithValue("$path", info.FullName);
            query.Parameters.AddWithValue("$size", info.Length);
            query.Parameters.AddWithValue("$mtime", mtime);
            if (await query.ExecuteScalarAsync(cancellation) is string cached) return cached;
        }

        var hash = await _inner.Sha256Async(info.FullName, cancellation);
        await using var save = connection.CreateCommand();
        save.CommandText = "INSERT OR REPLACE INTO file_hash (path, size, mtime, sha256) VALUES ($path, $size, $mtime, $sha256)";
        save.Parameters.AddWithValue("$path", info.FullName);
        save.Parameters.AddWithValue("$size", info.Length);
        save.Parameters.AddWithValue("$mtime", mtime);
        save.Parameters.AddWithValue("$sha256", hash);
        await save.ExecuteNonQueryAsync(cancellation);
        return hash;
    }
}

using Microsoft.Data.Sqlite;

namespace SbModKit.Cache;

/// <param name="Name">Nulo se o Nexus não achou a página.</param>
/// <param name="CheckedAt">Quando se perguntou ao Nexus pela última vez.</param>
public sealed record SavedPage(int Id, string? Name, DateTimeOffset CheckedAt);

/// <summary>Um arquivo baixado que o Nexus reconhece, ou não, pelo conteúdo. Vale enquanto o tamanho e a data dele forem os mesmos.</summary>
/// <param name="Page">O número da página; nulo se o Nexus não conhece o arquivo.</param>
public sealed record SavedFile(string Path, long Size, long ModifiedTicks, string Md5, int? Page, DateTimeOffset CheckedAt)
{
    public bool IsOf(FileInfo file) => file.Length == Size && file.LastWriteTimeUtc.Ticks == ModifiedTicks;
}

/// <summary>O que o Nexus já respondeu, para não perguntar de novo a cada vez que o programa abre.</summary>
public sealed class NexusStore(CacheDatabase database)
{
    public IReadOnlyList<SavedPage> Pages() => Read(
        "SELECT id, name, checked FROM nexus_page",
        r => new SavedPage(r.GetInt32(0), r.IsDBNull(1) ? null : r.GetString(1), DateTimeOffset.FromUnixTimeSeconds(r.GetInt64(2))));

    public IReadOnlyList<SavedFile> Files() => Read(
        "SELECT path, size, mtime, md5, page, checked FROM nexus_file",
        r => new SavedFile(r.GetString(0), r.GetInt64(1), r.GetInt64(2), r.GetString(3), r.IsDBNull(4) ? null : r.GetInt32(4), DateTimeOffset.FromUnixTimeSeconds(r.GetInt64(5))));

    public void Save(IEnumerable<SavedPage> pages) => Write(
        "INSERT OR REPLACE INTO nexus_page (id, name, checked) VALUES ($id, $name, $checked)",
        pages.Select(p => new (string, object?)[] { ("$id", p.Id), ("$name", p.Name), ("$checked", p.CheckedAt.ToUnixTimeSeconds()) }));

    public void Save(IEnumerable<SavedFile> files) => Write(
        "INSERT OR REPLACE INTO nexus_file (path, size, mtime, md5, page, checked) VALUES ($path, $size, $mtime, $md5, $page, $checked)",
        files.Select(f => new (string, object?)[]
        {
            ("$path", f.Path), ("$size", f.Size), ("$mtime", f.ModifiedTicks), ("$md5", f.Md5), ("$page", f.Page), ("$checked", f.CheckedAt.ToUnixTimeSeconds()),
        }));

    private List<T> Read<T>(string sql, Func<SqliteDataReader, T> read)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read()) rows.Add(read(reader));
        return rows;
    }

    private void Write(string sql, IEnumerable<(string Name, object? Value)[]> rows)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        foreach (var row in rows)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = sql;
            foreach (var (name, value) in row) command.Parameters.AddWithValue(name, value ?? DBNull.Value);
            command.ExecuteNonQuery();
        }
        transaction.Commit();
    }
}

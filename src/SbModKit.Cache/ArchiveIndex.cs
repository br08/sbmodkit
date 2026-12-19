using System.Text.Json;
using SbModKit.Core.Domain;

namespace SbModKit.Cache;

/// <summary>O conteúdo dos arquivos baixados. Vale enquanto o tamanho e a data de modificação forem os mesmos.</summary>
public sealed class ArchiveIndex(CacheDatabase database) : IArchiveIndex
{
    /// <summary>Muda quando o programa passa a ler os arquivos de outro jeito; o que foi guardado antes deixa de valer.</summary>
    private const int Reader = 1;

    public ArchiveContent? Find(FileInfo file)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT content FROM archive WHERE path = $path AND size = $size AND mtime = $mtime AND reader = $reader";
        command.Parameters.AddWithValue("$path", file.FullName);
        command.Parameters.AddWithValue("$size", file.Length);
        command.Parameters.AddWithValue("$mtime", file.LastWriteTimeUtc.Ticks);
        command.Parameters.AddWithValue("$reader", Reader);
        return command.ExecuteScalar() is string json ? JsonSerializer.Deserialize<ArchiveContent>(json) : null;
    }

    public void Save(FileInfo file, ArchiveContent content)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT OR REPLACE INTO archive (path, size, mtime, reader, content) VALUES ($path, $size, $mtime, $reader, $content)";
        command.Parameters.AddWithValue("$path", file.FullName);
        command.Parameters.AddWithValue("$size", file.Length);
        command.Parameters.AddWithValue("$mtime", file.LastWriteTimeUtc.Ticks);
        command.Parameters.AddWithValue("$reader", Reader);
        command.Parameters.AddWithValue("$content", JsonSerializer.Serialize(content));
        command.ExecuteNonQuery();
    }
}

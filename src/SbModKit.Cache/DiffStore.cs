using System.IO.Compression;
using System.Text.Json;
using SbModKit.Core.Domain;

namespace SbModKit.Cache;

/// <summary>
/// Diffs já calculados. A chave junta o build do jogo, o conteúdo do mod e a versão do motor de diff:
/// se qualquer um mudar, o diff é refeito.
/// </summary>
public sealed class DiffStore(CacheDatabase database)
{
    public async Task<ModDiff?> FindAsync(string buildId, string fingerprint, string engine, CancellationToken cancellation = default)
    {
        await using var connection = database.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT diff FROM mod_diff WHERE build = $build AND fingerprint = $fingerprint AND engine = $engine";
        command.Parameters.AddWithValue("$build", buildId);
        command.Parameters.AddWithValue("$fingerprint", fingerprint);
        command.Parameters.AddWithValue("$engine", engine);
        if (await command.ExecuteScalarAsync(cancellation) is not byte[] bytes) return null;
        await using var json = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress);
        return await JsonSerializer.DeserializeAsync<ModDiff>(json, cancellationToken: cancellation);
    }

    public async Task SaveAsync(ModDiff diff, string engine, CancellationToken cancellation = default)
    {
        using var buffer = new MemoryStream();
        await using (var json = new GZipStream(buffer, CompressionLevel.Fastest, leaveOpen: true))
        {
            await JsonSerializer.SerializeAsync(json, diff, cancellationToken: cancellation);
        }
        await using var connection = database.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT OR REPLACE INTO mod_diff (build, fingerprint, engine, diff) VALUES ($build, $fingerprint, $engine, $diff)";
        command.Parameters.AddWithValue("$build", diff.BuildId);
        command.Parameters.AddWithValue("$fingerprint", diff.Fingerprint);
        command.Parameters.AddWithValue("$engine", engine);
        command.Parameters.AddWithValue("$diff", buffer.ToArray());
        await command.ExecuteNonQueryAsync(cancellation);
    }
}

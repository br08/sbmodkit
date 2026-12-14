using System.Text.Json;
using SbModKit.Core.Domain;

namespace SbModKit.Cache;

/// <summary>Índice dos mods já lidos, para um build do jogo.</summary>
public sealed class ModIndex(CacheDatabase database, string buildId) : IModIndex
{
    public IReadOnlyList<ListedAsset>? Find(string fingerprint)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT assets FROM mod_assets WHERE build = $build AND fingerprint = $fingerprint";
        command.Parameters.AddWithValue("$build", buildId);
        command.Parameters.AddWithValue("$fingerprint", fingerprint);
        return command.ExecuteScalar() is string json ? JsonSerializer.Deserialize<List<ListedAsset>>(json) : null;
    }

    public void Save(string fingerprint, IReadOnlyList<ListedAsset> assets)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT OR REPLACE INTO mod_assets (build, fingerprint, assets) VALUES ($build, $fingerprint, $assets)";
        command.Parameters.AddWithValue("$build", buildId);
        command.Parameters.AddWithValue("$fingerprint", fingerprint);
        command.Parameters.AddWithValue("$assets", JsonSerializer.Serialize(assets));
        command.ExecuteNonQuery();
    }

    public string? ClassOf(string gamePath)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT class FROM package INDEXED BY package_by_path WHERE build = $build AND game_path = $path";
        command.Parameters.AddWithValue("$build", buildId);
        command.Parameters.AddWithValue("$path", gamePath);
        return command.ExecuteScalar() as string;
    }

    /// <summary>Registra a classe de assets do vanilla que foram abertos.</summary>
    public void SaveClasses(IEnumerable<(string GamePath, string ClassName)> classes)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction(deferred: false);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "UPDATE package INDEXED BY package_by_path SET class = $class WHERE build = $build AND game_path = $path AND class IS NOT $class";
        command.Parameters.AddWithValue("$build", buildId);
        var path = command.Parameters.Add("$path", Microsoft.Data.Sqlite.SqliteType.Text);
        var name = command.Parameters.Add("$class", Microsoft.Data.Sqlite.SqliteType.Text);
        foreach (var (gamePath, className) in classes)
        {
            path.Value = gamePath;
            name.Value = className;
            command.ExecuteNonQuery();
        }
        transaction.Commit();
    }
}

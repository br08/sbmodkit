using System.Globalization;

namespace SbModKit.Cache;

/// <summary>Os pacotes que cada mod usa e não traz, pela impressão digital do mod. Não dependem da versão do jogo.</summary>
public sealed class ImportStore(CacheDatabase database)
{
    /// <returns>Nulo se o mod ainda não foi lido.</returns>
    public IReadOnlySet<ulong>? Find(string fingerprint)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT packages FROM mod_import WHERE fingerprint = $fingerprint";
        command.Parameters.AddWithValue("$fingerprint", fingerprint);
        return command.ExecuteScalar() is string packages
            ? packages.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(p => ulong.Parse(p, CultureInfo.InvariantCulture)).ToHashSet()
            : null;
    }

    public void Save(string fingerprint, IReadOnlySet<ulong> packages)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT OR REPLACE INTO mod_import (fingerprint, packages) VALUES ($fingerprint, $packages)";
        command.Parameters.AddWithValue("$fingerprint", fingerprint);
        command.Parameters.AddWithValue("$packages", string.Join(' ', packages.Order()));
        command.ExecuteNonQuery();
    }
}

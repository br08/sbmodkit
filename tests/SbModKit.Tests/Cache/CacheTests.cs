using Microsoft.Data.Sqlite;
using SbModKit.Cache;
using SbModKit.Core;
using SbModKit.Toolchain;

namespace SbModKit.Tests.Cache;

public sealed class CacheTests : IDisposable
{
    private readonly TempDirectory _directory = new(Path.GetTempPath(), "sbmodkit-cache");

    private string DatabasePath => _directory.Combine("cache.db");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        _directory.Dispose();
    }

    [Fact]
    public async Task Hash_so_e_recalculado_quando_o_arquivo_muda()
    {
        var file = _directory.Combine("arquivo.bin");
        File.WriteAllText(file, "um");
        var counter = new CountingHasher();
        var hasher = new CachedFileHasher(new CacheDatabase(DatabasePath), counter);
        var cancellation = TestContext.Current.CancellationToken;

        var first = await hasher.Sha256Async(file, cancellation);
        Assert.Equal(first, await hasher.Sha256Async(file, cancellation));
        Assert.Equal(1, counter.Calls);

        File.WriteAllText(file, "outro conteúdo");
        Assert.NotEqual(first, await hasher.Sha256Async(file, cancellation));
        Assert.Equal(2, counter.Calls);
    }

    [Fact]
    public async Task Indice_acha_pacotes_por_id_e_por_caminho()
    {
        var cancellation = TestContext.Current.CancellationToken;
        var store = new PackageIndexStore(new CacheDatabase(DatabasePath), retoc: null!);
        // O primeiro ID não cabe em um inteiro de 64 bits com sinal.
        await store.SaveAsync("build", [Package(ulong.MaxValue - 5, "SB/Content/Local/Data/EffectTable.uasset"), Package(7, "SB/Content/Maps/Xion.umap")], cancellation);

        var index = await store.GetAsync("build", "não é usado", cancellation);

        Assert.Equal(2, index.Count);
        Assert.Equal("SB/Content/Local/Data/EffectTable.uasset", index.FilePathOf(ulong.MaxValue - 5));
        Assert.Equal("SB/Content/Local/Data/EffectTable.uasset", index.FilePathOf("/game/local/data/effecttable"));
        Assert.Equal("SB/Content/Maps/Xion.umap", index.FilePathOf("/Game/Maps/Xion"));
        Assert.Null(index.FilePathOf("/Game/Local/Data/NaoExiste"));
        Assert.Null(index.FilePathOf("/PluginDoAutor/X"));
    }

    [Fact]
    public void Banco_de_outra_versao_e_recriado()
    {
        _ = new CacheDatabase(DatabasePath);
        using (var connection = new SqliteConnection($"Data Source={DatabasePath}"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE antiga (x); PRAGMA user_version = 999";
            command.ExecuteNonQuery();
        }

        using var reopened = new CacheDatabase(DatabasePath).Open();
        using var query = reopened.CreateCommand();
        query.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'antiga'";
        Assert.Equal(0L, query.ExecuteScalar());
    }

    private static ContainerChunk Package(ulong id, string path) => new("pakchunk0", "", "ExportBundleData", id, 1, "", path, []);

    private sealed class CountingHasher : IFileHasher
    {
        public int Calls { get; private set; }

        public Task<string> Sha256Async(string path, CancellationToken cancellation = default)
        {
            Calls++;
            return FileHasher.Instance.Sha256Async(path, cancellation);
        }
    }
}

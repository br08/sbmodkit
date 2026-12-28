using Microsoft.Data.Sqlite;
using SbModKit.Cache;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Toolchain;
using static SbModKit.Tests.Support.Trees;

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
    public void Os_pacotes_que_um_mod_usa_voltam_iguais_mesmo_se_nao_ha_nenhum()
    {
        var store = new ImportStore(new CacheDatabase(DatabasePath));
        Assert.Null(store.Find("a"));
        // O ID de um pacote usa os 64 bits, mais do que cabe num inteiro do SQLite.
        store.Save("a", new HashSet<ulong> { ulong.MaxValue, 0, 12754281803945845072 });
        store.Save("b", new HashSet<ulong>());

        store = new ImportStore(new CacheDatabase(DatabasePath));
        Assert.Equal((ulong[])[0, 12754281803945845072, ulong.MaxValue], store.Find("a")!.Order());
        Assert.Empty(store.Find("b")!);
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
    public async Task Grafo_devolve_quem_cita_cada_linha()
    {
        var cancellation = TestContext.Current.CancellationToken;
        var store = new CallerStore(new CacheDatabase(DatabasePath));
        Assert.False(await store.ContainsAsync("build-1", cancellation));

        await store.SaveAsync("build-1", [
            new RowCallers("EffectTable", "Quebra", "CharacterTable", "Inicio", 2, ["Player", "Player_NoHair"]),
            new RowCallers("EffectTable", "Quebra", "SkillTable", "Alvo.Alias", 1, ["Golpe"]),
            new RowCallers("ItemTable", "Quebra", "ShopTable", "Item", 1, ["Loja"]),
        ], cancellation);

        Assert.True(await store.ContainsAsync("build-1", cancellation));
        Assert.False(await store.ContainsAsync("build-2", cancellation));
        // Maiúsculas não contam, e pedir a mesma linha duas vezes não a repete.
        var found = await store.FindAsync("build-1", [new RowId("effecttable", "QUEBRA"), new RowId("EffectTable", "Quebra"), new RowId("EffectTable", "Outra")], cancellation);
        Assert.Equal(["CharacterTable.Inicio x2", "SkillTable.Alvo.Alias x1"], found.Select(c => $"{c.SourceTable}.{c.Column} x{c.Count}").Order());
        Assert.Equal(["Player", "Player_NoHair"], found.Single(c => c.SourceTable == "CharacterTable").Examples);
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
        Assert.Equal(["/Game/Local/Data/EffectTable"], index.FindUnder("/game/local/data/"));
    }

    [Fact]
    public async Task Indice_de_mods_e_classes_vale_so_para_o_build()
    {
        var database = new CacheDatabase(DatabasePath);
        await new PackageIndexStore(database, retoc: null!).SaveAsync(
            "build", [Package(7, "SB/Content/Local/Data/EffectTable.uasset")], TestContext.Current.CancellationToken);
        var index = new ModIndex(database, "build");
        var asset = new ListedAsset("/Game/Local/Data/EffectTable", "SB/Content/Local/Data/EffectTable.uasset", ulong.MaxValue, 10, false);

        index.Save("mod", [asset]);
        index.SaveClasses([("/Game/Local/Data/EffectTable", "DataTable"), ("/Game/Fora/DoVanilla", "X")]);

        Assert.Equal([asset], index.Find("mod"));
        Assert.Null(index.Find("outro"));
        Assert.Equal("DataTable", index.ClassOf("/game/local/data/EffectTable"));
        Assert.Null(index.ClassOf("/Game/Fora/DoVanilla"));
        Assert.Null(new ModIndex(database, "build novo").Find("mod"));
    }

    [Fact]
    public async Task Diff_volta_igual_do_cache_e_depende_da_versao_do_motor()
    {
        var cancellation = TestContext.Current.CancellationToken;
        var store = new DiffStore(new CacheDatabase(DatabasePath));
        var vanilla = Table(("Igual", Row(("A", 1))), ("Some", Row(("A", 1))), ("Muda", Row(("A", 1.5), ("Efeitos", Names("X")), ("Json", """[{"Alias":"B","V":1}]"""))));
        var mod = Table(("Igual", Row(("A", 1))), ("Muda", Row(("A", 2.5), ("Efeitos", Names("X", "Y")), ("Json", """[{"Alias":"B","V":2}]"""))), ("Nova", Row(("A", 1))));
        var diff = new ModDiff { ModId = "Pasta/Mod_P", Fingerprint = "f", BuildId = "b", Assets = [DiffTables(vanilla, mod)] };

        await store.SaveAsync(diff, "1", cancellation);

        Assert.Null(await store.FindAsync("b", "f", "2", cancellation));
        Assert.Null(await store.FindAsync("outro build", "f", "1", cancellation));
        var cached = (await store.FindAsync("b", "f", "1", cancellation))!;
        Assert.Equal(5, diff.Changes.Count());
        Assert.Equal(diff.Changes.Select(Describe), cached.Changes.Select(Describe));
        Assert.Equal(diff.Changes.Select(c => (c.Path, c.Suspicion)), cached.Changes.Select(c => (c.Path, c.Suspicion)));
        Assert.All(diff.Changes.Zip(cached.Changes), pair => Assert.True(pair.First.HasSameEffect(pair.Second)));
    }

    [Fact]
    public void O_que_ha_num_download_vale_enquanto_o_arquivo_nao_mudar()
    {
        var file = _directory.Combine("Mod.7z");
        File.WriteAllText(file, "um");
        var content = new ArchiveContent
        {
            Files = [new ArchivedFile("Pasta/Mod_P.utoc", 10, DateTimeOffset.UnixEpoch), new ArchivedFile("Extra v2.0", 20, null) { IsArchive = true }],
            Mods = [new ArchivedMod("Pasta/Mod_P", "Mod_P", ModKind.Zen, ["Pasta/Mod_P.utoc"], "impressão", Message.Raw("Trio incompleto"))],
        };
        var index = new ArchiveIndex(new CacheDatabase(DatabasePath));
        Assert.Null(index.Find(new FileInfo(file)));

        index.Save(new FileInfo(file), content);

        var found = index.Find(new FileInfo(file))!;
        Assert.Equal(content.Files, found.Files);
        Assert.Equal(["Extra v2.0"], found.Files.Where(f => f.IsArchive).Select(f => f.Name));
        var mod = Assert.Single(found.Mods!);
        Assert.Equal(("Pasta/Mod_P", "Mod_P", ModKind.Zen, "impressão", "Trio incompleto"), (mod.Id, mod.Name, mod.Kind, mod.Fingerprint, mod.Detail));

        // A configuração de um script volta igual.
        var config = new ScriptConfig(
            [new ScriptSetting("Luz.cfg", 2, "Temperature", "7500", "em kelvin", "Luz"), new ScriptSetting("Scripts/config.lua", 4, "Config.Total", null)],
            [new ScriptKey("F9", ["CONTROL"], "Scripts/main.lua", 10, "MENU.KEY"), new ScriptKey(null, [], "Scripts/main.lua", 12)],
            "codigo");
        index.Save(new FileInfo(file), content with { Mods = [new ArchivedMod("Luz", "Luz", ModKind.Ue4ssLua, ["Luz/Luz.cfg"], "luz", null, config)] });
        var read = Assert.Single(index.Find(new FileInfo(file))!.Mods!).Config!;
        Assert.Equal(config.Settings, read.Settings);
        Assert.Equal(config.Keys.Select(k => (k.Key, string.Join('+', k.Modifiers), k.File, k.Line, k.Setting)), read.Keys.Select(k => (k.Key, string.Join('+', k.Modifiers), k.File, k.Line, k.Setting)));
        Assert.Equal("codigo", read.CodeFingerprint);

        // Baixado de novo com o mesmo tamanho: a data muda.
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(5));
        Assert.Null(index.Find(new FileInfo(file)));
        index.Save(new FileInfo(file), new ArchiveContent { Files = [], Problem = Message.Raw("está vazio") });
        Assert.Equal("está vazio", index.Find(new FileInfo(file))!.Problem);
        File.WriteAllText(file, "outro tamanho");
        Assert.Null(index.Find(new FileInfo(file)));
    }

    [Fact]
    public void A_tabela_dos_downloads_entra_num_banco_que_ja_existe_sem_apagar_o_resto()
    {
        var index = new ModIndex(new CacheDatabase(DatabasePath), "build");
        index.Save("mod", [new ListedAsset("/Game/X", "SB/Content/X.uasset", 1, 10, false)]);
        using (var connection = new SqliteConnection($"Data Source={DatabasePath}"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "DROP TABLE archive";
            command.ExecuteNonQuery();
        }
        var file = _directory.Combine("Mod.zip");
        File.WriteAllText(file, "x");

        // Como ao abrir, com esta versão do programa, o cache de uma anterior.
        var database = new CacheDatabase(DatabasePath);
        new ArchiveIndex(database).Save(new FileInfo(file), new ArchiveContent { Files = [] });

        Assert.NotNull(new ArchiveIndex(database).Find(new FileInfo(file)));
        Assert.NotNull(new ModIndex(database, "build").Find("mod"));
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

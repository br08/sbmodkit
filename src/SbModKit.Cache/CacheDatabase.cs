using Microsoft.Data.Sqlite;

namespace SbModKit.Cache;

/// <summary>
/// Banco SQLite do cache. Tudo nele pode ser refeito a partir do jogo e dos mods; por isso, quando
/// o esquema muda de versão, as tabelas são recriadas em vez de migradas.
/// </summary>
public sealed class CacheDatabase
{
    private const int SchemaVersion = 5;

    private const string Schema = """
        CREATE TABLE file_hash (
            path   TEXT PRIMARY KEY,
            size   INTEGER NOT NULL,
            mtime  INTEGER NOT NULL,
            sha256 TEXT NOT NULL
        ) WITHOUT ROWID;

        CREATE TABLE package (
            build      TEXT NOT NULL,
            package_id INTEGER NOT NULL,
            file_path  TEXT NOT NULL,
            game_path  TEXT NOT NULL COLLATE NOCASE,
            -- 1 se outro pacote do jogo importa este.
            imported   INTEGER NOT NULL,
            -- Preenchida quando o asset é aberto.
            class      TEXT,
            PRIMARY KEY (build, package_id)
        ) WITHOUT ROWID;
        -- As consultas por caminho citam este índice com INDEXED BY: por conta própria, o SQLite escolhe a
        -- chave primária e percorre o build inteiro.
        CREATE INDEX package_by_path ON package (build, game_path);

        -- Só existe a linha depois que o índice inteiro foi gravado.
        CREATE TABLE package_index (
            build TEXT PRIMARY KEY,
            count INTEGER NOT NULL
        ) WITHOUT ROWID;

        -- O caminho de jogo de cada asset do mod depende do índice do vanilla, por isso o build na chave.
        CREATE TABLE mod_assets (
            build       TEXT NOT NULL,
            fingerprint TEXT NOT NULL,
            assets      TEXT NOT NULL,
            PRIMARY KEY (build, fingerprint)
        ) WITHOUT ROWID;

        CREATE TABLE mod_diff (
            build       TEXT NOT NULL,
            fingerprint TEXT NOT NULL,
            engine      TEXT NOT NULL,
            diff        BLOB NOT NULL,
            PRIMARY KEY (build, fingerprint, engine)
        );

        -- Quantas linhas de source_table citam a linha, e alguns exemplos.
        CREATE TABLE caller (
            graph         TEXT NOT NULL,
            target_table  TEXT NOT NULL COLLATE NOCASE,
            target_row    TEXT NOT NULL COLLATE NOCASE,
            source_table  TEXT NOT NULL,
            source_column TEXT NOT NULL,
            count         INTEGER NOT NULL,
            examples      TEXT NOT NULL,
            PRIMARY KEY (graph, target_table, target_row, source_table, source_column)
        ) WITHOUT ROWID;

        -- Só existe a linha depois que o grafo inteiro foi gravado.
        CREATE TABLE caller_graph (graph TEXT PRIMARY KEY) WITHOUT ROWID;
        """;

    /// <summary>
    /// Tabelas que vieram depois e não mudam as outras. Criadas assim, dispensam uma versão nova do esquema, que apagaria o
    /// cache e faria o programa indexar o jogo de novo, o que leva minutos.
    /// </summary>
    private const string Additions = """
        -- O que há em cada arquivo baixado.
        CREATE TABLE IF NOT EXISTS archive (
            path    TEXT PRIMARY KEY,
            size    INTEGER NOT NULL,
            mtime   INTEGER NOT NULL,
            reader  INTEGER NOT NULL,
            content TEXT NOT NULL
        ) WITHOUT ROWID;

        -- Os pacotes que o mod usa e não traz, separados por espaço.
        CREATE TABLE IF NOT EXISTS mod_import (
            fingerprint TEXT PRIMARY KEY,
            packages    TEXT NOT NULL
        ) WITHOUT ROWID;

        -- As páginas do Nexus, pelo número. Sem nome, ele não achou a página.
        CREATE TABLE IF NOT EXISTS nexus_page (
            id      INTEGER PRIMARY KEY,
            name    TEXT,
            checked INTEGER NOT NULL
        );

        -- De que página veio cada arquivo baixado cujo nome não diz. Sem página, o Nexus não conhece o arquivo.
        CREATE TABLE IF NOT EXISTS nexus_file (
            path    TEXT PRIMARY KEY,
            size    INTEGER NOT NULL,
            mtime   INTEGER NOT NULL,
            md5     TEXT NOT NULL,
            page    INTEGER,
            checked INTEGER NOT NULL
        ) WITHOUT ROWID;
        """;

    private readonly string _connectionString;

    public CacheDatabase(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            DefaultTimeout = 30,
        }.ToString();

        using var connection = Open();
        Execute(connection, "PRAGMA journal_mode = WAL");
        EnsureSchema(connection);
        Execute(connection, Additions);
    }

    internal SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        Execute(connection, "PRAGMA synchronous = NORMAL");
        return connection;
    }

    private static void EnsureSchema(SqliteConnection connection)
    {
        if (ReadVersion(connection) == SchemaVersion) return;
        using var transaction = connection.BeginTransaction(deferred: false);
        // Outro processo pode ter criado o esquema enquanto esperávamos a trava.
        if (ReadVersion(connection, transaction) != SchemaVersion)
        {
            var tables = new List<string>();
            using (var list = connection.CreateCommand())
            {
                list.Transaction = transaction;
                list.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%'";
                using var reader = list.ExecuteReader();
                while (reader.Read()) tables.Add(reader.GetString(0));
            }
            foreach (var table in tables) Execute(connection, $"DROP TABLE \"{table}\"", transaction);
            Execute(connection, Schema, transaction);
            Execute(connection, $"PRAGMA user_version = {SchemaVersion}", transaction);
        }
        transaction.Commit();
    }

    private static long ReadVersion(SqliteConnection connection, SqliteTransaction? transaction = null)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "PRAGMA user_version";
        return (long)command.ExecuteScalar()!;
    }

    private static void Execute(SqliteConnection connection, string sql, SqliteTransaction? transaction = null)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}

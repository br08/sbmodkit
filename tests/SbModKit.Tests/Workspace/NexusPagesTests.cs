using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using SbModKit.Cache;
using SbModKit.Core.Domain;
using SbModKit.Toolchain;
using SbModKit.Workspace;

namespace SbModKit.Tests.Workspace;

/// <summary>De que página é cada download: quando se pergunta ao Nexus, e o que vale sem ele.</summary>
public sealed class NexusPagesTests : IDisposable
{
    private readonly TempDirectory _root = new(Path.GetTempPath(), "sbmodkit-nexus");
    private readonly Clock _clock = new();
    private readonly FakeClient _nexus = new();
    private readonly List<string> _notices = [];

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        _root.Dispose();
    }

    [Fact]
    public async Task O_numero_no_nome_do_download_diz_a_pagina_e_a_resposta_fica_guardada()
    {
        _nexus.Pages[77] = "Cabelo Bonito";
        var file = Download("KH_v2-77-1-0-1755820800.zip");

        var pages = Open();
        Assert.Null(pages.Find(file));
        await pages.UpdateAsync([file], Cancellation);
        Assert.Equal(new NexusPage(77, "Cabelo Bonito"), pages.Find(file));

        // Aberto de novo, o programa não pergunta outra vez.
        pages = Open();
        await pages.UpdateAsync([file], Cancellation);
        Assert.Equal("Cabelo Bonito", pages.Find(file)?.Name);
        Assert.Equal(["77"], _nexus.Asked);
    }

    [Fact]
    public async Task Um_download_renomeado_e_reconhecido_pelo_conteudo()
    {
        var file = Download("cabelo novo.zip");
        _nexus.Files[Md5(file)] = new NexusPage(1123, "Blonde Hair");
        var other = Download("nunca publicado.zip");

        var pages = Open();
        await pages.UpdateAsync([file, other], Cancellation);
        await pages.UpdateAsync([file, other], Cancellation);

        Assert.Equal(new NexusPage(1123, "Blonde Hair"), pages.Find(file));
        Assert.Null(pages.Find(other));
        // O que o Nexus não conhece também fica anotado: não se pergunta a cada leitura.
        Assert.Equal([$"{Md5(file)} {Md5(other)}"], _nexus.Asked);

        // Trocado o conteúdo, o que se sabia não vale mais.
        File.WriteAllText(file.FullName, "outro arquivo, com o mesmo nome");
        file = new FileInfo(file.FullName);
        Assert.Null(pages.Find(file));
        await pages.UpdateAsync([file], Cancellation);
        Assert.Equal(Md5(file), _nexus.Asked[^1]);
    }

    [Fact]
    public async Task Uma_pagina_que_nao_aparece_pelo_numero_e_procurada_pelo_conteudo()
    {
        var file = Download("Traje-2349-1-0-1755820800.zip");
        _nexus.Files[Md5(file)] = new NexusPage(2349, "Traje Escondido");

        var pages = Open();
        await pages.UpdateAsync([file], Cancellation);

        Assert.Equal("Traje Escondido", pages.Find(file)?.Name);
        Assert.Equal(["2349", Md5(file)], _nexus.Asked);
    }

    [Fact]
    public async Task Os_nomes_sao_conferidos_de_novo_de_tempos_em_tempos()
    {
        _nexus.Pages[77] = "Antes";
        var file = Download("A-77-1-0-1755820800.zip");
        var pages = Open();
        await pages.UpdateAsync([file], Cancellation);

        _nexus.Pages[77] = "Depois";
        _clock.Now += TimeSpan.FromDays(29);
        await pages.UpdateAsync([file], Cancellation);
        Assert.Equal("Antes", pages.Find(file)?.Name);

        _clock.Now += TimeSpan.FromDays(2);
        await pages.UpdateAsync([file], Cancellation);
        Assert.Equal("Depois", pages.Find(file)?.Name);

        // Tirado do Nexus, o mod continua com o nome que tinha.
        _nexus.Pages.Clear();
        _clock.Now += TimeSpan.FromDays(31);
        await pages.UpdateAsync([file], Cancellation);
        Assert.Equal("Depois", pages.Find(file)?.Name);
        Assert.Equal(["77", "77", "77"], _nexus.Asked);
    }

    [Fact]
    public async Task Sem_internet_valem_os_nomes_guardados_e_nao_se_insiste()
    {
        _nexus.Pages[77] = "Cabelo";
        var (known, unknown) = (Download("A-77-1-0-1755820800.zip"), Download("B-78-1-0-1755820800.zip"));
        var pages = Open();
        await pages.UpdateAsync([known], Cancellation);

        _nexus.IsOffline = true;
        await pages.UpdateAsync([known, unknown], Cancellation);
        await pages.UpdateAsync([known, unknown], Cancellation);
        Assert.Equal(("Cabelo", null), (pages.Find(known)?.Name, pages.Find(unknown)?.Name));
        Assert.Equal(["77", "78"], _nexus.Asked);
        Assert.Contains(_notices, n => n.StartsWith("Não consegui buscar no Nexus", StringComparison.Ordinal));

        // Com a internet de volta, a pergunta é refeita depois de um tempo.
        (_nexus.IsOffline, _nexus.Pages[78]) = (false, "Traje");
        _clock.Now += TimeSpan.FromMinutes(11);
        await pages.UpdateAsync([known, unknown], Cancellation);
        Assert.Equal("Traje", pages.Find(unknown)?.Name);
    }

    [Fact]
    public async Task Desligado_nunca_pergunta_mas_usa_o_que_ja_sabe()
    {
        _nexus.Pages[77] = "Cabelo";
        var (known, unknown) = (Download("A-77-1-0-1755820800.zip"), Download("B-78-1-0-1755820800.zip"));
        await Open().UpdateAsync([known], Cancellation);

        var pages = new NexusPages(new NexusStore(new CacheDatabase(_root.Combine("cache.db"))), client: null, _notices.Add, _clock);
        await pages.UpdateAsync([known, unknown], Cancellation);

        Assert.Equal(("Cabelo", null), (pages.Find(known)?.Name, pages.Find(unknown)?.Name));
        Assert.Equal(["77"], _nexus.Asked);
    }

    [Fact]
    public async Task Um_download_que_ainda_esta_sendo_gravado_fica_para_depois()
    {
        var file = Download("sem número.zip");
        _nexus.Files[Md5(file)] = new NexusPage(5, "Mod");
        File.Delete(file.FullName);

        var pages = Open();
        await pages.UpdateAsync([file], Cancellation);

        Assert.Empty(_nexus.Asked);
        Assert.Null(pages.Find(new FileInfo(file.FullName)));
    }

    private NexusPages Open() => new(new NexusStore(new CacheDatabase(_root.Combine("cache.db"))), _nexus, _notices.Add, _clock);

    private FileInfo Download(string name)
    {
        var file = new FileInfo(_root.Combine(name));
        File.WriteAllText(file.FullName, "conteúdo de " + name);
        // Lê o tamanho e a data agora, como faz quem lista a pasta.
        file.Refresh();
        _ = file.Length;
        return file;
    }

    private static string Md5(FileInfo file) => Convert.ToHexStringLower(MD5.HashData(File.ReadAllBytes(file.FullName)));

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeClient : INexusClient
    {
        public Dictionary<int, string> Pages { get; } = [];

        public Dictionary<string, NexusPage> Files { get; } = [];

        public bool IsOffline { get; set; }

        /// <summary>Cada pergunta feita: os números, ou os MD5.</summary>
        public List<string> Asked { get; } = [];

        public Task<IReadOnlyList<NexusPage>> FindPagesAsync(IReadOnlyCollection<int> ids, CancellationToken cancellation)
        {
            Asked.Add(string.Join(' ', ids));
            if (IsOffline) throw new NexusException("sem conexão");
            return Task.FromResult<IReadOnlyList<NexusPage>>([.. ids.Where(Pages.ContainsKey).Select(id => new NexusPage(id, Pages[id]))]);
        }

        public Task<IReadOnlyDictionary<string, NexusPage>> FindFilesAsync(IReadOnlyCollection<string> hashes, CancellationToken cancellation)
        {
            Asked.Add(string.Join(' ', hashes));
            if (IsOffline) throw new NexusException("sem conexão");
            return Task.FromResult<IReadOnlyDictionary<string, NexusPage>>(Files.Where(f => hashes.Contains(f.Key)).ToDictionary());
        }
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using SbModKit.Core.Domain;

namespace SbModKit.Workspace;

/// <summary>As perguntas que o programa faz ao Nexus.</summary>
public interface INexusClient
{
    /// <returns>Só as páginas que existem.</returns>
    /// <exception cref="NexusException">Não deu para perguntar, ou a resposta não foi entendida.</exception>
    Task<IReadOnlyList<NexusPage>> FindPagesAsync(IReadOnlyCollection<int> ids, CancellationToken cancellation);

    /// <returns>A página de cada arquivo que o Nexus conhece, pelo MD5.</returns>
    /// <exception cref="NexusException">Não deu para perguntar, ou a resposta não foi entendida.</exception>
    Task<IReadOnlyDictionary<string, NexusPage>> FindFilesAsync(IReadOnlyCollection<string> hashes, CancellationToken cancellation);
}

public sealed class NexusException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// A API pública do Nexus, que não pede chave nem conta. Vão só o número das páginas e o MD5 dos arquivos baixados: nada
/// que diga quem pergunta ou o que está instalado.
/// </summary>
public sealed partial class NexusClient : INexusClient, IDisposable
{
    private const string Game = "stellarblade";
    private const int GameId = 7804;

    /// <summary>Uma resposta traz no máximo 80 mods, qualquer que seja o número pedido, e não avisa que cortou o resto.</summary>
    private const int BatchSize = 50;

    private const string PagesQuery = "query($ids: [CompositeDomainWithIdInput!]!, $count: Int) { legacyModsByDomain(ids: $ids, count: $count) { nodes { modId name } } }";
    private const string FilesQuery = "query($hashes: [String!]!) { fileHashes(md5s: $hashes) { md5 gameId modFile { modId mod { name } } } }";

    private readonly HttpClient _http;

    /// <param name="handler">Só para os testes responderem no lugar do Nexus.</param>
    public NexusClient(HttpMessageHandler? handler = null)
    {
        // Sem conexão, quem espera é o usuário, com a lista de mods ainda por aparecer.
        _http = new HttpClient(handler ?? new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(5) })
        {
            BaseAddress = new Uri("https://api.nexusmods.com/v2/graphql"),
            Timeout = TimeSpan.FromSeconds(15),
        };
    }

    public async Task<IReadOnlyList<NexusPage>> FindPagesAsync(IReadOnlyCollection<int> ids, CancellationToken cancellation)
    {
        var pages = new List<NexusPage>();
        foreach (var batch in ids.Chunk(BatchSize))
        {
            var variables = new { ids = batch.Select(id => new { gameDomain = Game, modId = id }), count = BatchSize };
            pages.AddRange(await AskAsync(PagesQuery, variables, data => data.GetProperty("legacyModsByDomain").GetProperty("nodes").EnumerateArray()
                .Select(m => PageOf(m.GetProperty("modId"), m)).OfType<NexusPage>().ToList(), cancellation));
        }
        return pages;
    }

    public async Task<IReadOnlyDictionary<string, NexusPage>> FindFilesAsync(IReadOnlyCollection<string> hashes, CancellationToken cancellation)
    {
        var pages = new Dictionary<string, NexusPage>(StringComparer.OrdinalIgnoreCase);
        foreach (var batch in hashes.Chunk(BatchSize))
        {
            var found = await AskAsync(FilesQuery, new { hashes = batch }, data => data.GetProperty("fileHashes").EnumerateArray()
                // O mesmo arquivo pode estar também na página de outro jogo.
                .Where(f => f.GetProperty("gameId").GetInt32() == GameId && f.GetProperty("modFile").ValueKind == JsonValueKind.Object)
                .Select(f => (Hash: f.GetProperty("md5").GetString()!, File: f.GetProperty("modFile")))
                .Where(f => f.File.GetProperty("mod").ValueKind == JsonValueKind.Object)
                .Select(f => (f.Hash, Page: PageOf(f.File.GetProperty("modId"), f.File.GetProperty("mod"))))
                .ToList(), cancellation);
            foreach (var (hash, page) in found.Where(f => f.Page is not null).OrderBy(f => f.Page!.Id)) pages.TryAdd(hash, page!);
        }
        return pages;
    }

    private async Task<T> AskAsync<T>(string query, object variables, Func<JsonElement, T> read, CancellationToken cancellation)
    {
        try
        {
            using var response = await _http.PostAsJsonAsync((Uri?)null, new { query, variables }, cancellation);
            if (!response.IsSuccessStatusCode) throw new NexusException(Tr($"it answered with the error {(int)response.StatusCode}"));
            using var answer = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellation), cancellationToken: cancellation);
            return read(answer.RootElement.GetProperty("data"));
        }
        catch (Exception e) when (e is HttpRequestException or IOException || (e is OperationCanceledException && !cancellation.IsCancellationRequested))
        {
            throw new NexusException(Tr("no connection, or it took too long to answer"), e);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new NexusException(Tr("the answer came in an unknown format"), e);
        }
    }

    private static NexusPage? PageOf(JsonElement id, JsonElement mod) =>
        Clean(mod.GetProperty("name").GetString()) is { Length: > 0 } name ? new NexusPage(id.GetInt32(), name) : null;

    /// <summary>Alguns nomes têm espaços repetidos ou códigos de HTML.</summary>
    private static string Clean(string? name) => Blanks().Replace(WebUtility.HtmlDecode(name ?? ""), " ").Trim();

    [GeneratedRegex(@"[\s\p{C}]+")]
    private static partial Regex Blanks();

    public void Dispose() => _http.Dispose();
}

using System.Net;
using System.Text;
using System.Text.Json;
using SbModKit.Workspace;

namespace SbModKit.Tests.Workspace;

/// <summary>As perguntas feitas ao Nexus e o que se entende das respostas, sem usar a internet.</summary>
public sealed class NexusClientTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Os_nomes_das_paginas_saem_limpos()
    {
        var nexus = new FakeNexus(_ => """{"data":{"legacyModsByDomain":{"nodes":[{"modId":77,"name":" Rock &amp; Roll  Hair\n"},{"modId":78,"name":"Traje"},{"modId":79,"name":" "}]}}}""");

        var pages = await new NexusClient(nexus).FindPagesAsync([77, 78, 79, 80], Cancellation);

        Assert.Equal([(77, "Rock & Roll Hair"), (78, "Traje")], pages.Select(p => (p.Id, p.Name)));
    }

    [Fact]
    public async Task Muitas_paginas_sao_pedidas_em_lotes_porque_a_resposta_e_cortada_em_80()
    {
        var nexus = new FakeNexus(question => JsonSerializer.Serialize(new
        {
            data = new { legacyModsByDomain = new { nodes = Ids(question).Take(80).Select(id => new { modId = id, name = $"Mod {id}" }) } },
        }));

        var pages = await new NexusClient(nexus).FindPagesAsync([.. Enumerable.Range(1, 120)], Cancellation);

        Assert.Equal(Enumerable.Range(1, 120), pages.Select(p => p.Id));
        Assert.Equal(3, nexus.Questions.Count);

        static IEnumerable<int> Ids(JsonElement question) => question.GetProperty("variables").GetProperty("ids").EnumerateArray().Select(i => i.GetProperty("modId").GetInt32());
    }

    [Fact]
    public async Task Um_arquivo_e_reconhecido_so_nas_paginas_do_Stellar_Blade()
    {
        var nexus = new FakeNexus(_ => """
            {"data":{"fileHashes":[
              {"md5":"aa","gameId":1704,"modFile":{"modId":5,"mod":{"name":"De outro jogo"}}},
              {"md5":"aa","gameId":7804,"modFile":{"modId":771,"mod":{"name":"Traje"}}},
              {"md5":"bb","gameId":7804,"modFile":null}
            ]}}
            """);

        var pages = await new NexusClient(nexus).FindFilesAsync(["aa", "bb"], Cancellation);

        Assert.Equal((771, "Traje"), (Assert.Single(pages).Value.Id, pages["AA"].Name));
    }

    [Fact]
    public async Task A_pergunta_nao_diz_quem_pergunta()
    {
        var nexus = new FakeNexus(_ => """{"data":{"legacyModsByDomain":{"nodes":[]}}}""");

        await new NexusClient(nexus).FindPagesAsync([77], Cancellation);

        Assert.Equal("https://api.nexusmods.com/v2/graphql", nexus.Address?.ToString());
        Assert.Empty(nexus.Headers);
        Assert.Equal("""{"ids":[{"gameDomain":"stellarblade","modId":77}],"count":50}""", Assert.Single(nexus.Questions).GetProperty("variables").GetRawText());
    }

    [Theory]
    [InlineData("isto não é JSON")]
    [InlineData("""{"errors":[{"message":"x"}],"data":null}""")]
    [InlineData("""{"errors":[{"message":"x"}]}""")]
    [InlineData("""{"data":{"legacyModsByDomain":{"nodes":[{"modId":"77","name":"x"}]}}}""")]
    public async Task Uma_resposta_estranha_vira_um_erro_que_da_para_tratar(string answer) =>
        await Assert.ThrowsAsync<NexusException>(() => new NexusClient(new FakeNexus(_ => answer)).FindPagesAsync([77], Cancellation));

    [Fact]
    public async Task Sem_internet_ou_com_o_Nexus_fora_do_ar_o_erro_e_do_mesmo_tipo()
    {
        await Assert.ThrowsAsync<NexusException>(() => new NexusClient(new FakeNexus(_ => throw new HttpRequestException("sem rede"))).FindPagesAsync([77], Cancellation));
        await Assert.ThrowsAsync<NexusException>(() => new NexusClient(new FakeNexus(_ => throw new TaskCanceledException("demorou"))).FindPagesAsync([77], Cancellation));
        var down = await Assert.ThrowsAsync<NexusException>(() => new NexusClient(new FakeNexus(_ => "{}") { Status = HttpStatusCode.BadGateway }).FindPagesAsync([77], Cancellation));
        Assert.Contains("502", down.Message);
    }

    [Fact]
    public async Task Cancelar_nao_e_uma_falha_do_Nexus()
    {
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new NexusClient(new FakeNexus(_ => "{}")).FindPagesAsync([77], source.Token));
    }

    /// <summary>Responde no lugar do Nexus e anota o que foi perguntado.</summary>
    private sealed class FakeNexus(Func<JsonElement, string> answer) : HttpMessageHandler
    {
        public HttpStatusCode Status { get; init; } = HttpStatusCode.OK;

        public List<JsonElement> Questions { get; } = [];

        public Uri? Address { get; private set; }

        public IReadOnlyList<string> Headers { get; private set; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Address = request.RequestUri;
            Headers = [.. request.Headers.Select(h => h.Key)];
            using var question = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            Questions.Add(question.RootElement.Clone());
            return new HttpResponseMessage(Status) { Content = new StringContent(answer(Questions[^1]), Encoding.UTF8, "application/json") };
        }
    }
}

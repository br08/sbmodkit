using System.Text.Json;
using SbModKit.App.ViewModels;
using SbModKit.Core.Domain;
using SbModKit.Tests.Interface;
using SbModKit.Tests.Localization;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;
using SbModKit.Workspace;

namespace SbModKit.Tests.Workspace;

/// <summary>O idioma escolhido, que fica no <c>settings.json</c>, junto das outras configurações.</summary>
[Collection(LanguageCollection.Name)]
public sealed class LanguageSettingTests : IDisposable
{
    private readonly TempDirectory _folder = new(Path.GetTempPath(), "sbmodkit-idioma");
    private readonly IDisposable _language = LanguageCollection.Use(Language.English);

    private string SettingsFile => _folder.Combine("settings.json");

    public void Dispose()
    {
        _language.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public void Sem_escolha_vale_o_ingles()
    {
        var setting = Load();

        Assert.Same(Language.English, setting.Chosen);
        Assert.Empty(setting.Problems);
        Assert.False(File.Exists(SettingsFile));
    }

    /// <summary>Os dois leem a escolha do mesmo arquivo: o que um guarda, o outro acha na próxima vez.</summary>
    [Fact]
    public async Task A_escolha_fica_guardada_e_vale_para_a_janela_e_para_o_sbmod()
    {
        Assert.Contains("O idioma agora é Português (Brasil).", await RunSbmodAsync("language", "pt-BR"));

        var languages = Load();
        Language.Current = languages.Chosen;
        var window = new ShellViewModel(new FakePlatform(_ => new FakeKit()) { Languages = languages });
        await window.StartAsync();
        Assert.Equal("Arquivos em comum", window.Pages[2].Title);

        await window.ChangeLanguageAsync(Language.English);
        Assert.Equal("Files in common", window.Pages[2].Title);
        Assert.Contains("* en     English", await RunSbmodAsync("language"));
    }

    [Fact]
    public void Guardar_a_escolha_nao_mexe_nas_outras_configuracoes()
    {
        File.WriteAllText(SettingsFile, """{ "game": "D:\\Jogos\\Stellar Blade", "nexus": false }""");

        Assert.Null(Load().Save(LanguageCollection.All.Find("pt-BR")!));

        var saved = JsonDocument.Parse(File.ReadAllText(SettingsFile)).RootElement;
        Assert.Equal(["game", "nexus", "language"], saved.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).OrderBy(p => p == "language"));
        Assert.Equal(@"D:\Jogos\Stellar Blade", saved.GetProperty("game").GetString());
        Assert.False(saved.GetProperty("nexus").GetBoolean());
        Assert.Equal("pt-BR", saved.GetProperty("language").GetString());
        Assert.Equal("pt-BR", Load().Chosen.Code);
    }

    [Fact]
    public void A_variavel_de_ambiente_vem_antes_do_que_esta_guardado()
    {
        File.WriteAllText(SettingsFile, """{ "language": "en" }""");

        Assert.Equal("pt-BR", Load(" PT-br ").Chosen.Code);
        Assert.Equal("en", Load("  ").Chosen.Code);
        // O que for guardado só vale depois de tirar a variável, e isso é dito.
        Assert.StartsWith("The choice was saved, but the variable SBMODKIT_LANGUAGE asks for pt-BR", Load("pt-BR").Save(Language.English)?.ToString());
        Assert.Null(Load("PT-BR").Save(LanguageCollection.All.Find("pt-BR")!));
    }

    [Theory]
    [InlineData("xx", null, "The language you chose, xx, isn't among")]
    [InlineData("pt-BR", "xx", "The variable SBMODKIT_LANGUAGE asks for the language xx, which isn't among")]
    public void Um_idioma_que_nao_ha_mais_vira_ingles_e_o_motivo_e_dito_ate_escolher_outro(string saved, string? variable, string expected)
    {
        File.WriteAllText(SettingsFile, $$"""{ "language": "{{saved}}" }""");

        var setting = Load(variable);

        Assert.Same(Language.English, setting.Chosen);
        Assert.StartsWith(expected, Assert.Single(setting.Problems).ToString());
        setting.Save(LanguageCollection.All.Find("pt-BR")!);
        Assert.Empty(setting.Problems);
    }

    /// <summary>Abrir o jogo lê o mesmo arquivo e diz o que há com ele; aqui, isso não pode impedir de abrir.</summary>
    [Fact]
    public void Com_o_arquivo_de_configuracoes_estragado_vale_o_ingles()
    {
        File.WriteAllText(SettingsFile, "{");

        Assert.Same(Language.English, Load().Chosen);
    }

    private LanguageSetting Load(string? variable = null) => LanguageSetting.Load(LanguageCollection.All, variable, () => SettingsFile);

    private async Task<string> RunSbmodAsync(params string[] args)
    {
        var (code, output) = await SbmodRunner.RunAsync(Load(), args);
        Assert.Equal(0, code);
        return output;
    }
}

using System.CommandLine;
using System.Text.RegularExpressions;
using SbModKit.Cli;
using SbModKit.Tests.Localization;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;
using SbModKit.Workspace;

namespace SbModKit.Tests.Cli;

/// <summary><c>sbmod language</c>, e o idioma em que os outros comandos falam.</summary>
[Collection(LanguageCollection.Name)]
public sealed partial class LanguageCommandTests(GameFixture fixture) : IDisposable
{
    private readonly TempDirectory _folder = new(Path.GetTempPath(), "sbmodkit-idioma");
    private readonly IDisposable _language = LanguageCollection.Use(Language.English);

    public void Dispose()
    {
        _language.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task Sem_escolha_o_sbmod_fala_ingles()
    {
        var (code, help) = await RunAsync("--help");
        Assert.Equal(0, code);
        Assert.Contains("Usage:", help);
        Assert.Contains("Lists the languages, or changes the one that sbmod and the window use.", help);
        Assert.DoesNotMatch(AccentRegex(), help);

        var (_, list) = await RunAsync("language");
        Assert.Equal("""
            * en     English
              pt-BR  Português (Brasil)

            To change it, for the window too:
              sbmod language pt-BR

            """, list, ignoreLineEndingDifferences: true);
    }

    /// <summary>O GitHub Actions põe esta variável, e as cores que o Spectre liga por causa dela entravam no meio do texto conferido.</summary>
    [Fact]
    public async Task No_GitHub_a_saida_conferida_tambem_nao_tem_cores()
    {
        var before = Environment.GetEnvironmentVariable("GITHUB_ACTIONS");
        Environment.SetEnvironmentVariable("GITHUB_ACTIONS", "true");
        try
        {
            var (_, list) = await RunAsync("language");
            Assert.DoesNotContain('\e', list);
        }
        finally
        {
            Environment.SetEnvironmentVariable("GITHUB_ACTIONS", before);
        }
    }

    [Fact]
    public async Task Escolher_o_idioma_vale_para_os_comandos_seguintes()
    {
        var (code, answer) = await RunAsync("language", "PT-br");
        Assert.Equal(0, code);
        // A resposta já sai no idioma escolhido.
        Assert.StartsWith("Pronto. O idioma agora é Português (Brasil).", answer);

        var (_, help) = await RunAsync("--help");
        Assert.Contains("Mostra os idiomas que há", help);

        // E um erro também.
        (code, var error) = await RunAsync("language", "xx");
        Assert.NotEqual(0, code);
        Assert.StartsWith("Erro: Não há um idioma com o código \"xx\". Use um destes: en (English), pt-BR (Português (Brasil)).", error);
        (_, var list) = await RunAsync("language");
        Assert.Contains("* pt-BR  Português (Brasil)", list);
        Assert.Contains("  sbmod language en", list);
    }

    /// <summary>Se a palavra vazia valesse, o Enter de quem desiste seria igual a ela e mudaria a pasta do jogo.</summary>
    [Fact]
    public async Task Com_o_sim_vazio_na_traducao_o_Enter_continua_a_desistir()
    {
        File.WriteAllText(_folder.Combine("de.json"), """{ "name": "Deutsch", "texts": { "yes": "", "Nothing was done.": "Nichts." } }""");
        using var german = LanguageCollection.Use(Languages.Load(_folder.Path).Find("de")!);
        Assert.Equal("Nichts.", Texts.Tr("Nothing was done."));

        Assert.False(await Confirmation.IsGivenAsync(null, "abc", "", () => "", () => Task.FromResult(false)));
        Assert.True(await Confirmation.IsGivenAsync(null, "abc", "", () => "yes", () => Task.FromResult(false)));
    }

    /// <summary>
    /// O programa como ele é aberto num terminal. Os títulos da ajuda e os erros de digitação vêm do System.CommandLine, num
    /// arquivo por idioma que só acompanha o <c>sbmod</c>.
    /// </summary>
    [Theory]
    [InlineData("en", "Usage:", "Lists the languages, or changes the one", "'edt' was not matched.", "Unrecognized command or argument 'edt'.")]
    [InlineData("pt-BR", "Uso:", "Mostra os idiomas que há", "'edt'", "Comando ou argumento 'edt' não reconhecido.")]
    public async Task O_sbmod_aberto_num_terminal_segue_o_idioma(string code, params string[] expected)
    {
        var output = new DirectoryInfo(AppContext.BaseDirectory);
        var program = Path.Combine(fixture.RepositoryRoot, "src", "SbModKit.Cli", "bin", output.Parent!.Name, output.Name, "sbmod.dll");
        Assert.SkipUnless(File.Exists(program), $"{program} não foi compilado.");
        var before = Environment.GetEnvironmentVariable("SBMODKIT_LANGUAGE");
        // Com a variável, a escolha do usuário deste computador nem é lida.
        Environment.SetEnvironmentVariable("SBMODKIT_LANGUAGE", code);
        try
        {
            // No Windows, o sbmod escreve na codificação do console, e a do GitHub (437) não tem todos os acentos.
            var result = OperatingSystem.IsWindows()
                ? await ToolProcess.RunAsync("cmd.exe", ["/d", "/c", "chcp", "65001", ">nul", "&", "dotnet", program, "edt"], TestContext.Current.CancellationToken)
                : await ToolProcess.RunAsync("dotnet", [program, "edt"], TestContext.Current.CancellationToken);
            Assert.All(expected, text => Assert.Contains(text, result.StdOut + result.StdErr));
        }
        finally
        {
            Environment.SetEnvironmentVariable("SBMODKIT_LANGUAGE", before);
        }
    }

    [Fact]
    public async Task O_que_ha_de_errado_com_a_escolha_e_dito_na_lista()
    {
        var (_, list) = await RunWithVariableAsync("xx", "language");
        Assert.Contains("! The variable SBMODKIT_LANGUAGE asks for the language xx", list);

        var (_, answer) = await RunWithVariableAsync("xx", "language", "pt-BR");
        Assert.Contains("Atenção: A escolha foi guardada, mas a variável SBMODKIT_LANGUAGE pede xx", answer);
    }

    /// <summary>A descrição de cada comando, argumento e opção sai da tradução. Uma que ficasse de fora sairia sempre em inglês.</summary>
    [Fact]
    public void Toda_a_ajuda_passa_pela_traducao()
    {
        var marks = new Language("xx", "Marks", "en", "yyyy-MM-dd", ".", LanguageCollection.All.Find("pt-BR")!.Translations.ToDictionary(t => t.Key, t => new Translation(null, $"⟦{t.Key}⟧")));
        Language.Current = marks;

        var symbols = new List<(string Name, string? Text)>();
        Collect(Sbmod.Create(Load()), "");

        Assert.True(symbols.Count > 60, $"Só {symbols.Count} foram vistos.");
        Assert.Empty(symbols.Where(s => s.Text is null || !s.Text.StartsWith('⟦') || !s.Text.EndsWith('⟧')).Select(s => $"{s.Name}: {s.Text}"));

        void Collect(Command command, string path)
        {
            path = $"{path} {command.Name}".Trim();
            symbols.Add((path, command.Description));
            symbols.AddRange(command.Arguments.Select(a => ($"{path} <{a.Name}>", a.Description)));
            symbols.AddRange(command.Options.Where(o => !o.Hidden).Select(o => ($"{path} {o.Name}", o.Description)));
            foreach (var child in command.Subcommands) Collect(child, path);
        }
    }

    private LanguageSetting Load(string? variable = null) => LanguageSetting.Load(LanguageCollection.All, variable, () => _folder.Combine("settings.json"));

    private Task<(int Code, string Output)> RunAsync(params string[] args) => SbmodRunner.RunAsync(Load(), args);

    private Task<(int Code, string Output)> RunWithVariableAsync(string variable, params string[] args) => SbmodRunner.RunAsync(Load(variable), args);

    [GeneratedRegex("[áàâãéêíóôõúçÁÀÂÃÉÊÍÓÔÕÚÇ]")]
    private static partial Regex AccentRegex();
}


namespace SbModKit.Tests.Localization;

/// <summary>Os arquivos de <c>translations/</c>: quem quiser outro idioma só precisa de um arquivo novo.</summary>
public sealed class LanguagesTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("sbmodkit-idiomas-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void O_programa_vem_com_ingles_e_portugues()
    {
        var languages = Languages.Load();

        Assert.Equal(["en", "pt-BR"], languages.All.Select(l => l.Code));
        Assert.Equal(["English", "Português (Brasil)"], languages.All.Select(l => l.Name));
        Assert.Equal(["en", "pt-BR"], languages.All.Select(l => l.GameTexts));
        Assert.Empty(languages.Problems);
        Assert.Same(Language.English, languages.All[0]);
    }

    [Fact]
    public void Um_arquivo_novo_vira_um_idioma_e_o_que_falta_nele_sai_em_ingles()
    {
        Write("de", """{ "name": "Deutsch", "gameTexts": "de", "shortDate": "dd.MM.yyyy", "decimalSeparator": ",", "texts": { "Merge Mods": "Mods zusammenführen" } }""");

        var languages = Languages.Load(_folder);

        Assert.Empty(languages.Problems);
        Assert.Equal(["en", "de"], languages.All.Select(l => l.Code));
        var german = languages.Find("DE")!;
        Assert.Equal("Deutsch", german.Name);
        Assert.Equal("de", german.GameTexts);
        Assert.Equal("Mods zusammenführen", german.Translate("Merge Mods"));
        Assert.Equal("Packages", german.Translate("Packages"));
        Assert.Equal("31.12.2026 1,5", string.Format(german.Culture, "{0:d} {1:0.0}", new DateTime(2026, 12, 31), 1.5));
        Assert.Null(languages.Find("fr"));
        Assert.Null(languages.Find(null));
    }

    [Theory]
    [InlineData("{ \"name\": \"Deutsch\", \"texts\": { ", "", "")]
    [InlineData("""{ "texts": { } }""", "the \"name\" is missing.", "falta o \"name\".")]
    [InlineData("""{ "name": null, "texts": { } }""", "the \"name\" is missing.", "falta o \"name\".")]
    [InlineData("""{ "name": " ", "texts": { } }""", "the \"name\" is missing.", "falta o \"name\".")]
    [InlineData("""{ "name": "Deutsch", "shortDate": "dd 'de", "texts": { } }""", "\"dd 'de\" isn't a valid \"shortDate\".", "\"dd 'de\" não é um \"shortDate\" válido.")]
    [InlineData("""{ "name": "Deutsch", "texts": { "Packages": "Pakete", "Packages": "Paketen" } }""", "", "")]
    [InlineData("""{ "name": "Deutsch", "texts": { "{0} mods": { "one": "{0} Mod" } } }""", "the pair with \"{0} Mod\" has no \"other\".", "o par com \"{0} Mod\" não tem \"other\".")]
    [InlineData("null", "there's nothing in it.", "não há nada nele.")]
    public void Um_arquivo_estragado_nao_impede_de_abrir_e_o_motivo_e_dito(string content, string reason, string portuguese)
    {
        Write("de", content);
        Write("fr", """{ "name": "Français", "texts": { "Packages": "Paquets" } }""");

        var languages = Languages.Load(_folder);

        Assert.Equal(["en", "fr"], languages.All.Select(l => l.Code));
        var problem = Assert.Single(languages.Problems);
        var file = Path.Combine(_folder, "de.json");
        Assert.StartsWith($"Couldn't read the translation file {file}, so its language isn't on the list. Fix the file, or take it out of the folder. The reason: ", problem.In(Language.English));
        Assert.EndsWith(reason, problem.In(Language.English));
        // Quem tem o arquivo de outro idioma estragado lê o motivo no seu.
        Assert.StartsWith($"Não consegui ler o arquivo de tradução {file}, e por isso o idioma dele não está na lista. Corrija o arquivo ou tire-o da pasta. O motivo: ", problem.In(Portuguese));
        Assert.EndsWith(portuguese, problem.In(Portuguese));
    }

    /// <summary>É como fica o arquivo de quem ainda está traduzindo.</summary>
    [Fact]
    public void O_que_esta_vazio_conta_como_falta_e_sai_em_ingles()
    {
        Write("de", """
            {
              "name": "Deutsch", "gameTexts": "", "shortDate": null, "decimalSeparator": "",
              "texts": { "Packages": "", "Mods": null, "{0} mods": { "one": "", "other": "{0} Mods!" }, "{0} files": { "one": "{0} Datei", "other": null } }
            }
            """);
        Write("fr", """{ "name": "Français", "texts": null }""");

        var languages = Languages.Load(_folder);

        Assert.Empty(languages.Problems);
        var german = languages.Find("de")!;
        Assert.Equal(["Packages", "Mods", "Downloads"], new[] { "Packages", "Mods", "Downloads" }.Select(german.Translate));
        Assert.Equal(["{0} Mods!", "{0} Mods!"], new[] { 1, 2 }.Select(n => german.Translate(n, "{0} mod", "{0} mods")));
        Assert.Equal(["{0} file", "{0} files"], new[] { 1, 2 }.Select(n => german.Translate(n, "{0} file", "{0} files")));
        Assert.Equal("en 2026-12-31 1.5", string.Format(german.Culture, "{0} {1:d} {2:0.0}", german.GameTexts, new DateTime(2026, 12, 31), 1.5));
        Assert.Equal("Packages", languages.Find("fr")!.Translate("Packages"));
    }

    [Fact]
    public void Sem_a_pasta_das_traducoes_resta_o_ingles()
    {
        var languages = Languages.Load(Path.Combine(_folder, "nao-existe"));

        Assert.Same(Language.English, Assert.Single(languages.All));
        Assert.Empty(languages.Problems);
    }

    /// <summary>Um <c>{1}</c> a mais derrubaria a tela que mostrasse o texto.</summary>
    [Fact]
    public void Um_texto_com_o_numero_errado_sai_em_ingles_e_o_motivo_e_dito()
    {
        Write("de", """{ "name": "Deutsch", "texts": { "Delete {0}?": "{1} löschen?", "{0} mods": { "one": "{0 Mod", "other": "{0} Mods" }, "{0} in {1}": "in {1}: {0}", "Closed.": "Zu {.", "expected '}'": "'}' erwartet" } }""");

        var languages = Languages.Load(_folder);

        var german = languages.Find("de")!;
        Assert.Equal("Delete {0}?", german.Translate("Delete {0}?"));
        Assert.Equal("{0} mods", german.Translate("{0} mods"));
        Assert.Equal("in {1}: {0}", german.Translate("{0} in {1}"));
        Assert.Equal("Closed.", german.Translate("Closed."));
        Assert.Equal("'}' erwartet", german.Translate("expected '}'"));
        Assert.EndsWith("Delete {0}? | {0} mods | Closed.", Assert.Single(languages.Problems).In(Language.English));
    }

    /// <summary>No terminal, uma cor que não fecha ou que não existe derrubaria o comando, às vezes já depois de ele mexer no jogo.</summary>
    [Fact]
    public void Um_texto_com_a_cor_errada_sai_em_ingles_e_o_motivo_e_dito()
    {
        Write("de", """
            {
              "name": "Deutsch",
              "texts": {
                "[bold]{0}[/] is on.": "[bold]{0} ist an.", "[bold]{0}[/] is off.": "[fett]{0}[/] ist aus.", "[red]Error[/] in {0}": "[/]Fehler[red] in {0}", "Done.": "[Fertig]", "Closed.": "Zu]",
                "[bold]{0}[/] is in [grey]{1}[/].": "In [grey]{1}[/] ist [bold]{0}[/].", "{0} [the same as in the game]": "{0} [wie im Spiel]"
              }
            }
            """);

        var languages = Languages.Load(_folder);

        var german = languages.Find("de")!;
        Assert.Equal("[bold]{0}[/] is on.", german.Translate("[bold]{0}[/] is on."));
        Assert.Equal("In [grey]{1}[/] ist [bold]{0}[/].", german.Translate("[bold]{0}[/] is in [grey]{1}[/]."));
        Assert.Equal("{0} [wie im Spiel]", german.Translate("{0} [the same as in the game]"));
        const string Wrong = "[bold]{0}[/] is on. | [bold]{0}[/] is off. | [red]Error[/] in {0} | Done. | Closed.";
        var problem = Assert.Single(languages.Problems);
        Assert.EndsWith($", as the English ones. They appear in English until you fix them there: {Wrong}", problem.In(Language.English));
        Assert.EndsWith($", dos textos em inglês. Eles aparecem em inglês até você corrigi-los lá: {Wrong}", problem.In(Portuguese));
    }

    private static Language Portuguese => LanguageCollection.All.Find("pt-BR")!;

    private void Write(string code, string content) => File.WriteAllText(Path.Combine(_folder, $"{code}.json"), content);
}

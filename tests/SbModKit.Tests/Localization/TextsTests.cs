using System.Text.Json;
using static SbModKit.Core.Localization.Texts;

namespace SbModKit.Tests.Localization;

/// <summary>Os textos com valores no meio, que mudam de ordem de um idioma para outro.</summary>
[Collection(LanguageCollection.Name)]
public class TextsTests
{
    private static readonly Language Portuguese = new("pt", "Português", "pt-BR", "dd/MM/yyyy", ",", new Dictionary<string, Translation>
    {
        ["{0} and {1}"] = new(null, "{0} e {1}"),
        ["{0} or {1}"] = new(null, "{0} ou {1}"),
        ["Merge Mods"] = new(null, "Juntar Mods"),
        ["Open"] = new(null, "Aberto"),
        ["Open##button"] = new(null, "Abrir"),
        ["{0}'s folder is {1}"] = new(null, "{1} é a pasta de {0}"),
        ["Saved on {0}"] = new(null, "Salvo em {0}"),
        ["{0} files"] = new("{0} arquivo", "{0} arquivos"),
        ["{0} mods in {1}"] = new("um mod em {1}", "{0} mods em {1}"),
        ["Took {0} s in {{braces}}"] = new(null, "Levou {0} s entre {{chaves}}"),
        ["Row {0} is gone"] = new(null, "A linha {0} saiu"),
        ["{0}: {1}"] = new(null, "{0}: {1}"),
        ["old table"] = new(null, "tabela velha"),
    });

    [Fact]
    public void Um_texto_sai_no_idioma_em_uso_e_sem_traducao_em_ingles()
    {
        Assert.Equal(("Juntar Mods", "Packages"), In(Portuguese, () => (Tr("Merge Mods"), Tr("Packages"))));
        Assert.Equal(("Merge Mods", "Packages"), In(Language.English, () => (Tr("Merge Mods"), Tr("Packages"))));
    }

    [Fact]
    public void Dois_sentidos_da_mesma_palavra_tem_cada_um_a_sua_traducao()
    {
        Assert.Equal(("Aberto", "Abrir"), In(Portuguese, () => (Tr("Open"), Tr("Open##button"))));
        Assert.Equal(("Open", "Open"), In(Language.English, () => (Tr("Open"), Tr("Open##button"))));
    }

    [Fact]
    public void Os_valores_mudam_de_ordem_com_o_idioma()
    {
        var (mod, folder) = ("Azul_P", "~mods/{Azul}");

        Assert.Equal("~mods/{Azul} é a pasta de Azul_P", In(Portuguese, () => Tr($"{mod}'s folder is {folder}")));
        Assert.Equal("Azul_P's folder is ~mods/{Azul}", In(Language.English, () => Tr($"{mod}'s folder is {folder}")));
    }

    [Fact]
    public void Datas_e_numeros_seguem_o_idioma()
    {
        var date = new DateTime(2026, 12, 28, 9, 5, 0);
        Assert.Equal("Salvo em 28/12/2026", In(Portuguese, () => Tr($"Saved on {date:d}")));
        Assert.Equal("Salvo em 28/12/2026 09:05", In(Portuguese, () => Tr($"Saved on {date:g}")));
        Assert.Equal("Saved on 2026-12-28", In(Language.English, () => Tr($"Saved on {date:d}")));
        Assert.Equal("Saved on 2026-12-28 09:05", In(Language.English, () => Tr($"Saved on {date:g}")));
        Assert.Equal("Levou 1,5 s entre {chaves}", In(Portuguese, () => Tr($"Took {1.5} s in {{braces}}")));
        Assert.Equal("Took 1.5 s in {braces}", In(Language.English, () => Tr($"Took {1.5} s in {{braces}}")));
    }

    [Theory]
    [InlineData(0, "0 arquivos", "0 files")]
    [InlineData(1, "1 arquivo", "1 file")]
    [InlineData(2, "2 arquivos", "2 files")]
    public void O_texto_muda_com_a_quantidade(int count, string portuguese, string english)
    {
        Assert.Equal(portuguese, In(Portuguese, () => Plural(count, "{0} file", "{0} files")));
        Assert.Equal(english, In(Language.English, () => Plural(count, "{0} file", "{0} files")));
    }

    [Fact]
    public void A_quantidade_pode_vir_com_outros_valores()
    {
        Assert.Equal(["um mod em ~mods", "3 mods em ~mods"], In(Portuguese, () => new[] { 1, 3 }.Select(n => Plural(n, "a mod in {1}", "{0} mods in {1}", "~mods")).ToList()));
        Assert.Equal(["a mod in ~mods", "3 mods in ~mods"], In(Language.English, () => new[] { 1, 3 }.Select(n => Plural(n, "a mod in {1}", "{0} mods in {1}", "~mods")).ToList()));
    }

    [Fact]
    public void Listas_viram_frase()
    {
        string[] names = ["A", "B", "C"];
        Assert.Equal(["", "A", "A e B", "A, B e C"], In(Portuguese, () => Enumerable.Range(0, 4).Select(n => ListOf(names.Take(n))).ToList()));
        Assert.Equal(["", "A", "A and B", "A, B and C"], In(Language.English, () => Enumerable.Range(0, 4).Select(n => ListOf(names.Take(n))).ToList()));
        Assert.Equal("A, B ou C", In(Portuguese, () => AnyOf(names)));
        Assert.Equal("A, B or C", In(Language.English, () => AnyOf(names)));
    }

    /// <summary>O cache passa de um dia para o outro: um texto gravado em português continuaria nele depois da troca.</summary>
    [Fact]
    public void Um_texto_guardado_no_cache_aparece_no_idioma_em_uso()
    {
        var row = "Eve [1]";
        Message[] messages = [Message.Of("old table"), Message.Of($"Row {row} is gone"), Message.Of($"{7}: {Message.Of("old table")}"), Message.Of($"{1L}: {Message.Of($"Row {2} is gone")}")];

        var read = JsonSerializer.Deserialize<Message[]>(JsonSerializer.Serialize(messages))!;

        Assert.Equal(messages, read);
        Assert.Equal(["tabela velha", "A linha Eve [1] saiu", "7: tabela velha", "1: A linha 2 saiu"], In(Portuguese, () => read.Select(m => m.ToString()).ToList()));
        Assert.Equal(["old table", "Row Eve [1] is gone", "7: old table", "1: Row 2 is gone"], In(Language.English, () => read.Select(m => (string)m).ToList()));
        Assert.Equal("tabela velha", read[0].In(Portuguese));
    }

    private static T In<T>(Language language, Func<T> read)
    {
        using var _ = LanguageCollection.Use(language);
        return read();
    }
}

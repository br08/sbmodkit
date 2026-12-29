using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using System.Text.RegularExpressions;
using SbModKit.App;
using SbModKit.Cli;
using SbModKit.Tests.Support;
using YamlDotNet.Serialization;

namespace SbModKit.Tests.Localization;

/// <summary>
/// O que a tradução precisa ter. Os textos que o usuário lê são achados no programa já compilado: cada chamada a <c>Tr</c>,
/// <c>Plural</c>, <c>Say</c> e <c>Message.Of</c> e cada <c>{l:Tr}</c> dos layouts está lá com o texto em inglês por extenso.
/// </summary>
public sealed partial class TranslationTests(GameFixture fixture)
{
    /// <summary>A janela, o <c>sbmod</c> e tudo o que os dois usam, menos os testes.</summary>
    private static readonly Assembly[] Assemblies =
    [
        .. Directory.GetFiles(AppContext.BaseDirectory, "*.dll").Select(f => Path.GetFileNameWithoutExtension(f)!)
            .Where(n => n is "sbmod" or "SbModKit" || (n.StartsWith("SbModKit.", StringComparison.Ordinal) && n != "SbModKit.Tests")).Select(Assembly.Load),
    ];

    private static readonly Lazy<IReadOnlyList<Use>> Code = new(() => [.. Methods().SelectMany(UsesIn)]);

    /// <summary>Os idiomas que têm arquivo. O inglês é o próprio texto do código.</summary>
    public static TheoryData<string> Translated => [.. LanguageCollection.All.All.Where(l => l != Language.English).Select(l => l.Code)];

    /// <summary>Sem a tradução, o texto sairia em inglês no meio dos outros.</summary>
    [Theory]
    [MemberData(nameof(Translated))]
    public void Todo_texto_tem_traducao_em_todos_os_idiomas(string code)
    {
        var translations = LanguageCollection.All.Find(code)!.Translations;
        var uses = AllUses();

        Assert.True(uses.Count > 1500, $"Só {uses.Count} textos foram achados.");
        AssertNone(uses.Where(u => !translations.ContainsKey(u.Text)).Select(u => $"{u.Place}: falta {u.Text}"));
    }

    /// <summary>Uma tradução sem uso é a de um texto que mudou em inglês, e que agora sai sem tradução.</summary>
    [Theory]
    [MemberData(nameof(Translated))]
    public void Toda_traducao_e_de_um_texto_que_ainda_existe(string code)
    {
        var texts = AllUses().Select(u => u.Text).ToHashSet(StringComparer.Ordinal);

        AssertNone(LanguageCollection.All.Find(code)!.Translations.Keys.Where(k => !texts.Contains(k)).Select(k => $"sem uso: {k}"));
    }

    /// <summary>Um valor a menos esconde do usuário o nome de um mod ou uma quantidade; uma cor a menos deixa a linha sem o destaque.</summary>
    [Theory]
    [MemberData(nameof(Translated))]
    public void Cada_traducao_traz_os_mesmos_valores_cores_e_pontas_do_original(string code)
    {
        // No teclado brasileiro, a tecla é a da vírgula.
        string[] different = ["Num ."];
        var problems = new List<string>();
        foreach (var (text, (one, other)) in LanguageCollection.All.Find(code)!.Translations)
        {
            var original = Language.English.Translate(text);
            foreach (var translation in new[] { one, other }.OfType<string>())
            {
                // Com a quantidade 1, "um mod" dispensa o número.
                if (!Languages.HolesOf(translation).Union(translation == one ? ["0"] : []).ToHashSet().SetEquals(Languages.HolesOf(text).Union(translation == one ? ["0"] : []))) problems.Add($"{text}: outros valores em {translation}");
                if (!Markup().Matches(translation).Select(m => m.Value).Order().SequenceEqual(Markup().Matches(original).Select(m => m.Value).Order())) problems.Add($"{text}: outras cores em {translation}");
                if (Edges().Replace(translation, "") != Edges().Replace(original, "") && !different.Contains(text)) problems.Add($"{text}: começa ou termina de outro jeito em {translation}");
                if (translation.Contains("##", StringComparison.Ordinal)) problems.Add($"{text}: a explicação depois de ## não vai na tradução");
            }
        }
        AssertNone(problems);
    }

    /// <summary>O singular de uma tradução só pode usar os valores que o plural do original tem.</summary>
    [Fact]
    public void O_singular_em_ingles_usa_os_valores_do_plural() =>
        AssertNone(Code.Value.Where(u => u.One is not null && !Languages.HolesOf(u.One).IsSubsetOf(Languages.HolesOf(u.Text))).Select(u => $"{u.Place}: {u.One} | {u.Text}"));

    /// <summary>O que é iniciado uma vez só, junto com a classe, ficaria para sempre no idioma do começo.</summary>
    [Fact]
    public void Nenhum_texto_e_traduzido_uma_vez_so() =>
        AssertNone(Code.Value.Where(u => u.IsStatic).Select(u => $"{u.Place}: {u.Text}"));

    /// <summary>No layout não há de onde tirar um valor: ele apareceria como <c>{0}</c>.</summary>
    [Fact]
    public void Nenhum_texto_de_layout_tem_valores_no_meio() =>
        AssertNone(Code.Value.Where(u => u.IsLayout && Languages.HolesOf(u.Text).Count > 0).Select(u => $"{u.Place}: {u.Text}"));

    /// <summary>O que se escreve no código é o inglês. Uma frase em português ali sairia igual em todos os idiomas.</summary>
    [Fact]
    public void Nenhuma_frase_do_codigo_esta_em_portugues()
    {
        // As pastas que já existem em disco com esse nome, o que se pode digitar como valor e o que os autores de scripts escrevem.
        string[] allowed = ["outra cópia ", @"^outra cópia \d+[/\\]", "não", "opção", "opções"];
        AssertNone(MethodsWithSentences()
            .SelectMany(m => Read(m).Select(i => i.Operand).OfType<string>().Where(t => Accent().IsMatch(t) && !allowed.Contains(t)).Select(t => $"{NameOf(m)}: {t}")));
    }

    /// <summary>
    /// Uma frase fora de <c>Tr</c> e de <c>Message.Of</c> sai em inglês em todos os idiomas, e os testes acima não a veem. Vale
    /// também para o erro que só um defeito do programa causa: ele é mostrado do mesmo jeito.
    /// </summary>
    [Fact]
    public void Nenhuma_frase_do_codigo_fica_fora_da_traducao() =>
        AssertNone(MethodsWithSentences().Where(m => m.DeclaringType!.Namespace != "System.Text.RegularExpressions.Generated").SelectMany(method =>
        {
            // No mesmo método, um texto pode estar traduzido num lugar e solto em outro: num layout, o nome de um botão e a dica dele.
            var translated = UsesIn(method).SelectMany(u => new[] { u.Text, u.One }).ToLookup(t => t, StringComparer.Ordinal);
            return LooseTextsIn(method).Where(t => TwoWords().IsMatch(Markup().Replace(t, "")) && !SameInEveryLanguage().IsMatch(t))
                .GroupBy(t => t, StringComparer.Ordinal).Where(g => g.Count() > translated[g.Key].Count()).Select(g => $"{NameOf(method)}: {g.Key}");
        }));

    private IReadOnlyList<Use> AllUses() => [.. Code.Value, .. TextsOfKnowledge()];

    /// <summary>Os textos de <c>knowledge/</c>, que o programa traduz ao mostrar.</summary>
    private IEnumerable<Use> TextsOfKnowledge()
    {
        var folder = Path.Combine(fixture.RepositoryRoot, "knowledge");
        Assert.SkipUnless(Directory.Exists(folder), "A pasta knowledge/ não está junto dos testes.");
        foreach (var file in Directory.GetFiles(folder, "*.yaml").Select(f => (Name: Path.GetFileName(f), Root: new DeserializerBuilder().Build().Deserialize<object>(File.ReadAllText(f)))))
        {
            // Ali cada etiqueta é a chave, com os arquivos dela ao lado.
            var texts = file.Name == "tags.yaml" ? ((IDictionary<object, object>)file.Root).Keys.Cast<string>() : TextsIn(file.Root, isText: false);
            foreach (var text in texts) yield return new Use(file.Name, text);
        }

        static IEnumerable<string> TextsIn(object? node, bool isText) => node switch
        {
            IDictionary<object, object> map => map.SelectMany(p => TextsIn(p.Value, isText || p.Key is "title" or "about" or "tags" or "columns" or "values")),
            IEnumerable<object> list => list.SelectMany(n => TextsIn(n, isText)),
            string text when isText => [text],
            _ => [],
        };
    }

    /// <summary>Um texto que o programa procura nas traduções.</summary>
    /// <param name="Place">Onde ele está.</param>
    /// <param name="Text">A chave dele; num texto que muda com a quantidade, o plural.</param>
    /// <param name="One">O singular em inglês.</param>
    /// <param name="IsStatic">Ele já vira frase ao iniciar a classe, no idioma daquele momento.</param>
    /// <param name="IsLayout">Ele é de um <c>{l:Tr}</c>.</param>
    private sealed record Use(string Place, string Text, string? One = null, bool IsStatic = false, bool IsLayout = false);

    /// <summary>
    /// Os textos que um método traduz. Um com valores no meio, <c>$"{mod} is on"</c>, é compilado em pedaços: um
    /// <see cref="TextHandler"/> novo, um <c>AppendLiteral</c> ou <c>AppendFormatted</c> para cada parte e a chamada que o
    /// recebe. Um valor pode ter outro texto dentro dele, e por isso os que estão pela metade formam uma pilha.
    /// </summary>
    private static IEnumerable<Use> UsesIn(MethodBase method)
    {
        // Ele só repassa o texto que recebeu.
        if (method.DeclaringType == typeof(Say)) yield break;
        var (place, isStatic) = (NameOf(method), method.Name == ".cctor");
        var handlers = new Stack<(StringBuilder Text, int[] Values)>();
        var plurals = new Stack<(string One, string Other)>();
        string? last = null, beforeLast = null;
        foreach (var (code, operand) in Read(method))
        {
            if (operand is string text)
            {
                (beforeLast, last) = (last, text);
                continue;
            }
            // Os dois textos de um Plural vêm um logo depois do outro, antes da lista dos valores.
            if (beforeLast is not null && last is not null && IsObjectArray(code, operand)) plurals.Push((beforeLast, last));
            if (operand is MethodBase called)
            {
                if (called.DeclaringType == typeof(TextHandler))
                {
                    if (called.IsConstructor) handlers.Push((new StringBuilder(), [0]));
                    else if (called.Name == nameof(TextHandler.AppendLiteral)) handlers.Peek().Text.Append(last!.Replace("{", "{{").Replace("}", "}}"));
                    else if (called.Name == nameof(TextHandler.AppendFormatted)) handlers.Peek().Text.Append('{').Append(handlers.Peek().Values[0]++).Append('}');
                }
                else if (called.DeclaringType == typeof(TrExtension) && called.IsConstructor) yield return new Use(place, last!, IsLayout: true);
                else if (called.Name == nameof(Texts.Plural) && (called.DeclaringType == typeof(Texts) || called.DeclaringType == typeof(Say)))
                {
                    var (one, other) = plurals.Pop();
                    yield return new Use(place, other, one, isStatic);
                }
                else if ((called.DeclaringType == typeof(Texts) && called.Name == nameof(Texts.Tr)) || (called.DeclaringType == typeof(Message) && called.Name == nameof(Message.Of)) || (called.DeclaringType == typeof(Say) && called.Name == nameof(Say.Line)))
                {
                    // Uma Message não tem idioma: ela pode ficar guardada.
                    yield return new Use(place, called.GetParameters()[0].ParameterType == typeof(string) ? last! : handlers.Pop().Text.ToString(), IsStatic: isStatic && called.DeclaringType != typeof(Message));
                }
            }
            (beforeLast, last) = (null, null);
        }
    }

    private static bool IsObjectArray(OpCode code, object? operand) =>
        code == OpCodes.Ldc_I4_0 || code == OpCodes.Ldc_I4_1 || code == OpCodes.Ldc_I4_2 || code == OpCodes.Ldc_I4_3 || code == OpCodes.Ldc_I4_4 || code == OpCodes.Ldc_I4_5 || code == OpCodes.Ldc_I4_6
        || operand is MethodInfo { Name: nameof(Array.Empty), IsGenericMethod: true } empty && empty.GetGenericArguments()[0] == typeof(object);

    private static IEnumerable<MethodBase> Methods() => Assemblies.SelectMany(a => a.GetTypes())
        .SelectMany(t => t.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly).OfType<MethodBase>());

    /// <summary>Sem as sondas, que trocam frases do próprio jogo, achadas nele em português, e sem o banco do cache, que só tem consultas e comentários.</summary>
    private static IEnumerable<MethodBase> MethodsWithSentences() => Methods().Where(m => m.DeclaringType!.Namespace is not ("SbModKit.Toolchain.Probes" or "SbModKit.Cache"));

    /// <summary>Os textos de um método, menos os pedaços de um <see cref="TextHandler"/>, que já são de uma tradução.</summary>
    private static IEnumerable<string> LooseTextsIn(MethodBase method)
    {
        string? text = null;
        foreach (var (_, operand) in Read(method))
        {
            if (text is not null && (operand as MethodBase)?.DeclaringType != typeof(TextHandler)) yield return text;
            text = operand as string;
        }
    }

    private static string NameOf(MethodBase method) => $"{method.DeclaringType!.FullName}.{method.Name}";

    /// <summary>As instruções de um método, cada uma com o texto que carrega ou o método que chama.</summary>
    private static IEnumerable<(OpCode Code, object? Operand)> Read(MethodBase method)
    {
        if (method.GetMethodBody()?.GetILAsByteArray() is not { } il) yield break;
        var types = method.DeclaringType is { IsGenericType: true } type ? type.GetGenericArguments() : null;
        var arguments = method.IsGenericMethod ? method.GetGenericArguments() : null;
        for (var i = 0; i < il.Length;)
        {
            var code = OpCodesByValue[il[i] == 0xFE ? (short)(0xFE00 | il[i + 1]) : il[i]];
            i += code.Size;
            yield return (code, code.OperandType switch
            {
                OperandType.InlineString => method.Module.ResolveString(BitConverter.ToInt32(il, i)),
                OperandType.InlineMethod => method.Module.ResolveMethod(BitConverter.ToInt32(il, i), types, arguments),
                _ => null,
            });
            i += code.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, i),
                _ => 4,
            };
        }
    }

    private static readonly Dictionary<short, OpCode> OpCodesByValue = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => (OpCode)f.GetValue(null)!).ToDictionary(c => c.Value);

    private static void AssertNone(IEnumerable<string> problems)
    {
        var all = problems.Distinct().ToList();
        Assert.True(all.Count == 0, string.Join('\n', all));
    }

    /// <summary>As cores e o negrito do Spectre: <c>[bold]</c>, <c>[/]</c>.</summary>
    [GeneratedRegex(@"\[(/|bold|grey|red|green|yellow)[^\]]*\]")]
    private static partial Regex Markup();

    /// <summary>O miolo de um texto. Sobram os espaços das pontas e a pontuação do fim.</summary>
    [GeneratedRegex(@"(?<=^\s*)\S(.*[^\s:.…?!])?(?=[:.…?!]*\s*$)", RegexOptions.Singleline)]
    private static partial Regex Edges();

    [GeneratedRegex("[áàâãéêíóôõúçÁÀÂÃÉÊÍÓÔÕÚÇ]")]
    private static partial Regex Accent();

    [GeneratedRegex(@"\p{L}[\p{L}'’-]+[,;:.]? \p{L}")]
    private static partial Regex TwoWords();

    /// <summary>Comandos para copiar, consultas, formatos de data, pastas, endereços das letras, registros, teclas e o que se procura na saída das ferramentas.</summary>
    [GeneratedRegex(@"^ *sbmod (diff|install|language|profile|rollback) |^query\(|^yyyy-MM-dd|^avares://SbModKit/Assets/Fonts#|^(Games/)?Stellar Blade$|^Program Files|^outra cópia $|^ligar e desligar$|^(Page|Caps|Num|Scroll|Print) \w+$|^IMAGENAME eq $|^Failed to convert$")]
    private static partial Regex SameInEveryLanguage();
}

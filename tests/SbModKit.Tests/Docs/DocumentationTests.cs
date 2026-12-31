using System.Text.RegularExpressions;
using SbModKit.Tests.Support;

namespace SbModKit.Tests.Docs;

/// <summary>
/// Os documentos que pessoas e agentes seguem. Um link quebrado ou um cenário sem teste passaria despercebido até alguém
/// precisar dele.
/// </summary>
public partial class DocumentationTests(GameFixture fixture)
{
    /// <summary>As pastas em que há documentos ou textos que os citam.</summary>
    private static readonly string[] Folders = [".claude", "docs", "knowledge", "scripts", "src", "tests"];

    private static readonly string[] Extensions = [".axaml", ".cs", ".md", ".py", ".yaml"];

    [Fact]
    public void Todo_link_leva_a_um_arquivo_e_a_um_titulo_que_existem()
    {
        var problems = new List<string>();
        foreach (var file in Files().Where(f => f.EndsWith(".md", StringComparison.Ordinal)))
        {
            foreach (var target in Link().Matches(WithoutCode(File.ReadAllText(file))).Select(m => m.Groups[1].Value).Where(t => !t.Contains(':')))
            {
                var parts = target.Split('#', 2);
                var path = parts[0].Length == 0 ? file : Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, parts[0]));
                if (!Path.Exists(path)) problems.Add($"{NameOf(file)}: {target} não existe");
                else if (parts.Length == 2 && !AnchorsOf(path).Contains(parts[1])) problems.Add($"{NameOf(file)}: {target} aponta para um título que não existe");
            }
        }
        AssertNone(problems);
    }

    [Fact]
    public void Todo_documento_citado_pelo_caminho_existe() =>
        AssertNone([.. Files().SelectMany(f => Citation().Matches(File.ReadAllText(f)).Select(m => m.Value).Distinct()
            .Where(c => !File.Exists(Path.Combine(fixture.RepositoryRoot, c))).Select(c => $"{NameOf(f)}: {c} não existe"))]);

    [Fact]
    public void Todo_documento_tem_o_nome_em_caixa_alta_com_underscore() =>
        AssertNone([.. Files().Select(NameOf).Where(f => f.EndsWith(".md", StringComparison.Ordinal) && !DocumentName().IsMatch(f))
            .Select(f => $"{f}: o nome deve ser em CAIXA_ALTA, com underscore entre as palavras")]);

    /// <summary>Quem lê o README quer usar o programa. Para quem mexe no código, o índice dos documentos é o AGENTS.md.</summary>
    [Fact]
    public void O_README_nao_cita_documentos_internos() =>
        AssertNone([.. InternalDocument().Matches(File.ReadAllText(Files().Single(f => NameOf(f) == "README.md")))
            .Select(m => $"README.md: {m.Value} é documento interno")]);

    /// <summary>Se o teste cobre mesmo o cenário, só quem lê os dois sabe; aqui se confere que ele existe.</summary>
    [Fact]
    public void Todo_cenario_da_spec_cita_um_teste_que_existe()
    {
        var spec = Files().Single(f => NameOf(f) == "docs/specs/SPEC.md");
        var tests = typeof(DocumentationTests).Assembly.GetTypes()
            .SelectMany(t => t.GetMethods().Where(m => m.IsDefined(typeof(FactAttribute), inherit: true)).Select(m => $"{t.Name}.{m.Name}")).ToHashSet(StringComparer.Ordinal);
        var scenarios = Scenario().Matches(File.ReadAllText(spec));
        var problems = new List<string>();
        foreach (Match scenario in scenarios)
        {
            var name = scenario.Groups["name"].Value;
            var cited = TestName().Matches(scenario.Groups["body"].Value).Select(m => m.Groups[1].Value).ToList();
            if (cited.Count == 0) problems.Add($"{name}: não cita nenhum teste");
            problems.AddRange(cited.Where(c => !tests.Contains(c)).Select(c => $"{name}: {c} não existe"));
        }

        Assert.NotEmpty(scenarios);
        AssertNone(problems);
    }

    /// <summary>Uma rodada chamada à mão leva só o nome do workflow, a não ser que o comando mande o título do PR.</summary>
    [Fact]
    public void Todo_comando_que_chama_os_testes_do_GitHub_manda_o_titulo_da_rodada()
    {
        var calls = Files().Where(f => f.EndsWith(".md", StringComparison.Ordinal))
            .SelectMany(f => File.ReadLines(f).Where(l => l.StartsWith("gh workflow run", StringComparison.Ordinal)).Select(l => $"{NameOf(f)}: {l}")).ToList();
        Assert.NotEmpty(calls);
        AssertNone([.. calls.Where(c => !c.Contains(" -f titulo=\"", StringComparison.Ordinal))]);

        var workflow = File.ReadAllText(Path.Combine(fixture.RepositoryRoot, ".github", "workflows", "testes.yml"));
        Assert.Contains("\nrun-name: ${{ inputs.titulo }}\n", workflow);
        Assert.Matches(@"\n  workflow_dispatch:\n    inputs:\n      titulo:\n(        .+\n)*        required: true\n", workflow);
    }

    private IEnumerable<string> Files()
    {
        Assert.SkipUnless(Directory.Exists(Path.Combine(fixture.RepositoryRoot, "docs")), "Os documentos não estão junto dos testes.");
        return Directory.EnumerateFiles(fixture.RepositoryRoot, "*.md")
            .Concat(Folders.SelectMany(f => Directory.EnumerateFiles(Path.Combine(fixture.RepositoryRoot, f), "*", SearchOption.AllDirectories)))
            .Where(f => Extensions.Contains(Path.GetExtension(f)) && !NameOf(f).Split('/').Any(p => p is "bin" or "obj"));
    }

    private string NameOf(string file) => Path.GetRelativePath(fixture.RepositoryRoot, file).Replace('\\', '/');

    private static void AssertNone(IReadOnlyCollection<string> problems) => Assert.True(problems.Count == 0, string.Join('\n', problems));

    private static string WithoutCode(string markdown) => CodeBlock().Replace(markdown, "");

    /// <summary>Os endereços que o GitHub dá aos títulos: em minúsculas, sem pontuação e com hífens no lugar dos espaços.</summary>
    private static HashSet<string> AnchorsOf(string file)
    {
        var anchors = new HashSet<string>(StringComparer.Ordinal);
        foreach (var title in Heading().Matches(WithoutCode(File.ReadAllText(file))).Select(m => LinkText().Replace(m.Groups[1].Value, "$1").Trim().ToLowerInvariant()))
        {
            var slug = new string([.. title.Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_')]).Replace(' ', '-');
            for (var (anchor, n) = (slug, 1); !anchors.Add(anchor); n++) anchor = $"{slug}-{n}";
        }
        return anchors;
    }

    [GeneratedRegex(@"\]\(([^)\s]+)\)")]
    private static partial Regex Link();

    [GeneratedRegex(@"\[([^\]]*)\]\([^)]*\)")]
    private static partial Regex LinkText();

    [GeneratedRegex(@"^#{1,6} +(.+)$", RegexOptions.Multiline)]
    private static partial Regex Heading();

    [GeneratedRegex(@"^```.*?^```", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex CodeBlock();

    [GeneratedRegex(@"\bdocs/[\w./-]+\.md\b")]
    private static partial Regex Citation();

    [GeneratedRegex(@"(^|/)[A-Z0-9]+(_[A-Z0-9]+)*\.md$")]
    private static partial Regex DocumentName();

    [GeneratedRegex(@"\bdocs/[\w./-]*|\b\w+\.md\b")]
    private static partial Regex InternalDocument();

    [GeneratedRegex(@"^\*\*Cenário: (?<name>[^*\n]+)\*\*(?<body>.*?)(?=^\*\*Cenário: |^#|\z)", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex Scenario();

    [GeneratedRegex(@"`(\w+Tests\.\w+)`")]
    private static partial Regex TestName();
}

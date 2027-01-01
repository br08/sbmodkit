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

    /// <summary>A regra da main exige só o "Testes OK": ele tem de sair em todo PR e depender de todos os outros jobs.</summary>
    [Fact]
    public void Os_testes_do_GitHub_rodam_em_todo_PR_e_terminam_num_resultado_so()
    {
        var calls = Files().Where(f => f.EndsWith(".md", StringComparison.Ordinal))
            .SelectMany(f => File.ReadLines(f).Where(l => l.StartsWith("gh workflow run", StringComparison.Ordinal)).Select(l => $"{NameOf(f)}: {l}")).ToList();
        AssertNone(calls);

        var workflow = File.ReadAllText(Path.Combine(fixture.RepositoryRoot, ".github", "workflows", "testes.yml"));
        Assert.Contains("\non:\n  pull_request:\n\npermissions:\n", workflow);
        Assert.DoesNotContain("cancel-in-progress: true", workflow);

        var jobs = workflow[workflow.IndexOf("\njobs:\n", StringComparison.Ordinal)..];
        var last = jobs.IndexOf("\n  ok:\n    name: Testes OK\n", StringComparison.Ordinal);
        Assert.True(last > 0, "O job ok, com o nome Testes OK, não existe.");
        var others = JobName().Matches(jobs[..last]).Select(m => m.Groups[1].Value).ToList();
        Assert.NotEmpty(others);
        Assert.Contains($"\n    needs: [{string.Join(", ", others)}]\n    if: always()\n", jobs[last..]);
        Assert.Equal("ok", Assert.Single(JobName().Matches(jobs[last..])).Groups[1].Value);
    }

    /// <summary>Um PR que quebrasse um hook ou uma skill, ou um link de um documento, sairia verde.</summary>
    [Fact]
    public void Os_testes_do_GitHub_incluem_os_de_Python_e_os_dos_documentos()
    {
        var workflow = File.ReadAllText(Path.Combine(fixture.RepositoryRoot, ".github", "workflows", "testes.yml"));

        // Todos os que estão no git, e não uma lista: um teste novo não fica de fora por esquecimento
        Assert.Contains("git ls-files '*_test.py'", workflow);
        Assert.Contains("if: needs.mudanca.outputs.codigo == 'false'", workflow);
        Assert.Contains($"dotnet test --no-build --filter \"FullyQualifiedName~{nameof(DocumentationTests)}\"", workflow);
    }

    /// <summary>O hook do push tira o critério da rubrica e a aprovação da resposta do revisor. Sem estes textos, ele recusaria todo push.</summary>
    [Fact]
    public void A_rubrica_e_o_revisor_tem_o_que_o_hook_do_push_procura()
    {
        var hook = File.ReadAllText(Path.Combine(fixture.RepositoryRoot, ".claude", "hooks", "push.py"));
        var rubric = File.ReadAllText(Files().Single(f => NameOf(f) == "docs/RUBRIC.md"));
        var reviewer = File.ReadAllText(Files().Single(f => NameOf(f) == ".claude/agents/REVISOR.md"));

        foreach (var (title, command) in new[] { ("Quando a camada 2 se aplica", "git diff "), ("Nenhum código sem revisão", "<commit revisto>..HEAD") })
        {
            Assert.Contains($"\"{title}\"", hook);
            var section = rubric.Split($"\n### {title}\n")[1].Split("\n##")[0];
            Assert.Contains(command, section.Split("```bash")[1].Split("```")[0]);
        }

        Assert.Contains("Na primeira linha, `Commit revisto: <hash>`", reviewer);
        Assert.Matches("Na última linha, `REPROVADO`.*`APROVADO COM LACUNAS`.*`APROVADO`", reviewer);
    }

    /// <summary>O FALHAS.md é lido inteiro antes de cada mudança. O que já foi resolvido vai para o FALHAS_TRATADAS.md.</summary>
    [Fact]
    public void O_FALHAS_so_tem_o_que_ainda_esta_aberto()
    {
        var open = WithoutCode(File.ReadAllText(Files().Single(f => NameOf(f) == "docs/FALHAS.md")));
        var plan = File.ReadAllText(Files().Single(f => NameOf(f) == "docs/tasks/PLANO.md"));
        var problems = open.Split('\n').Where(l => l.Contains("*Hoje:*", StringComparison.Ordinal))
            .Select(l => $"Já foi tratada, e o lugar dela é o FALHAS_TRATADAS.md: {l[..Math.Min(l.Length, 100)]}").ToList();
        foreach (Match attempt in Attempt().Matches(open))
        {
            var phase = Phase(attempt.Groups["phase"].Value).Match(plan).Value;
            var step = attempt.Groups["step"].Value;
            var done = step.Length > 0 ? phase.Contains($"\n- [x] {step}. ", StringComparison.Ordinal) : phase.Contains("Pronta em ", StringComparison.Ordinal);
            if (phase.Length == 0) problems.Add($"{attempt.Value}: a fase não está no PLANO.md");
            else if (done) problems.Add($"{attempt.Value}: já está pronta no PLANO.md");
        }
        AssertNone(problems);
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

    [GeneratedRegex(@"^  (\w+):$", RegexOptions.Multiline)]
    private static partial Regex JobName();

    private static Regex Phase(string name) => new($@"^### {name} .*?(?=^### |\z)", RegexOptions.Multiline | RegexOptions.Singleline);

    [GeneratedRegex(@"^### (?<phase>F\d+)(, etapa (?<step>\d+))?, tentativa \d+", RegexOptions.Multiline)]
    private static partial Regex Attempt();

    [GeneratedRegex(@"`(\w+Tests\.\w+)`")]
    private static partial Regex TestName();
}

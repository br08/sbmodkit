using System.Globalization;
using System.Text;
using SbModKit.Core;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.UnrealTypes;

namespace SbModKit.Toolchain.Probes;

/// <summary>Onde o arquivo do teste fica no pak.</summary>
public enum OrderContent
{
    /// <summary>No container, como em quase todo mod.</summary>
    Container,
    /// <summary>Num <c>.pak</c> sem container, em formato legacy.</summary>
    PakOnly,
    /// <summary>O arquivo de textos do jogo, num <c>.pak</c> sem container.</summary>
    Texts,
}

/// <summary>Um dos paks que disputam o arquivo de um caso.</summary>
/// <param name="File">O caminho do pak a partir de <c>Paks</c>, sem extensão.</param>
/// <param name="Meaning">O que quer dizer ele vencer.</param>
public sealed record OrderCandidate(string File, string Meaning, OrderContent Content = OrderContent.Container)
{
    public string Name => File[(File.LastIndexOf('/') + 1)..];
}

/// <summary>Uma pergunta do teste: os paks dela só diferem no detalhe medido.</summary>
public sealed record OrderCase(string Id, string Question, params IReadOnlyList<OrderCandidate> Candidates)
{
    /// <summary>O arquivo que os paks disputam. É novo: nada no jogo o usa.</summary>
    public string Asset => $"/Game/SBModKit/Ordem/Caso{Id}";

    /// <summary>O número que identifica cada pak dentro do arquivo, para o script dizer qual deles o jogo leu.</summary>
    public int MarkOf(OrderCandidate candidate) => int.Parse(Id, CultureInfo.InvariantCulture) * 10 + Candidates.ToList().IndexOf(candidate) + 1;
}

/// <summary>
/// Mede no jogo os casos que o teste 1 não cobriu: que pak vale quando os nomes diferem num <c>_</c>, num acento, num número
/// antes do <c>_P</c>, e assim por diante (F9).
/// <para>
/// Cada caso é um arquivo novo, que nada no jogo usa, com um número diferente em cada pak. Um script do UE4SS o carrega e
/// anota o número, então uma abertura do jogo, sem carregar um save, responde a todos. O último caso é dos arquivos que
/// ficam soltos no <c>.pak</c>, que o script não lê: ele troca um texto do menu inicial.
/// </para>
/// </summary>
public sealed class OrderProbe(VanillaPaks vanilla, AssetLoader loader, ZenPackager packager, Repak repak, string workDirectory)
{
    /// <summary>A pasta dos paks, em <c>~mods</c> e em <c>LogicMods</c>.</summary>
    public const string Folder = "SBModKit_Ordem";

    /// <summary>A pasta do script, em <c>ue4ss/Mods</c>.</summary>
    public const string ScriptMod = "SBModKitOrdem";

    public const string ResultFile = "resultado.txt";

    /// <summary>O texto do menu inicial que o último caso troca. Os dois novos têm o mesmo tamanho.</summary>
    public const string MenuText = "Carregar Jogo";

    public const string FirstText = "PRIMEIRO PAK!";

    public const string LastText = "ULTIMO PAK!!!";

    private const string TextsFile = "SB/Content/Localization/Game/pt-BR/Game.locres";

    /// <summary>Um material sem uso nenhum na jogabilidade depois de copiado com outro nome. A densidade guarda o número.</summary>
    private const string Template = "/Game/GameDesign/PhysicalMaterial/M_StatueC_Shot_Projectile1_Bounce";

    private const string Mark = "Density";

    private const string Mods = "~mods/" + Folder;

    private const string Logic = "LogicMods/" + Folder;

    private const string Alphabetical = "vale o primeiro em ordem alfabética";

    private const string Patch = "o final do nome pesa mais que a ordem alfabética";

    public static IReadOnlyList<OrderCase> Cases { get; } =
    [
        new("01", "Controle: duas pastas, como no teste 1",
            new($"{Mods}/01/Alfa/Ctl2_P", "vale a primeira pasta, como no teste 1"),
            new($"{Mods}/01/Zeta/Ctl1_P", "o contrário do teste 1: desconfie de todo o resto")),
        new("02", "O _ contra uma letra, como em MR09G_P e MR09GR_P",
            new($"{Mods}/02/Mg_P", "o _ vem antes das letras"),
            new($"{Mods}/02/Mgr_P", "o _ vem depois das letras")),
        new("03", "Minúsculas e maiúsculas",
            new($"{Mods}/03/bola_P", "não há diferença entre maiúsculas e minúsculas"),
            new($"{Mods}/03/CASA_P", "as maiúsculas vêm antes de todas as minúsculas")),
        new("04", "Uma pasta cujo nome é o começo do de outra, como Smooth Combat",
            new($"{Mods}/04/Sol/Pre1_P", "a pasta de nome mais curto vem antes: o jogo compara pasta por pasta"),
            new($"{Mods}/04/Sol - Extra/Pre2_P", "a pasta de nome mais longo vem antes: o jogo compara o caminho inteiro")),
        new("05", "Uma letra acentuada contra uma sem acento",
            new($"{Mods}/05/Água_P", "a letra acentuada fica junto da letra sem acento"),
            new($"{Mods}/05/Zebra_P", "as letras acentuadas vêm depois de todas as outras")),
        new("06", "Letras acentuadas, minúscula e maiúscula",
            new($"{Mods}/06/áb_P", "não há diferença entre maiúsculas e minúsculas com acento"),
            new($"{Mods}/06/Éa_P", "com acento, as maiúsculas vêm antes das minúsculas")),
        new("07", "Um número antes do _P, como em A2_Hair_Red_2_P",
            new($"{Mods}/07/Alfb_P", "o número não muda nada"),
            new($"{Mods}/07/Zetb_2_P", "o número passa na frente dos nomes sem número")),
        new("08", "O número 0 antes do _P",
            new($"{Mods}/08/Alfc_P", "o 0 não conta como número"),
            new($"{Mods}/08/Zetc_0_P", "o 0 também passa na frente")),
        new("09", "Dois números antes do _P",
            new($"{Mods}/09/Alfd_9_P", "entre dois com número, " + Alphabetical),
            new($"{Mods}/09/Zetd_10_P", "entre dois com número, vale o maior")),
        new("10", "O mesmo número antes do _P nos dois",
            new($"{Mods}/10/Alfe_3_P", "com o mesmo número, " + Alphabetical),
            new($"{Mods}/10/Zete_3_P", "com o mesmo número, vale o último em ordem alfabética")),
        new("11", "Um número com ponto antes do _P",
            new($"{Mods}/11/Alff_P", "1.3 não conta como número"),
            new($"{Mods}/11/Zetf_1.3_P", "1.3 também passa na frente")),
        new("12", "Sem o _P no fim, contra um com _P",
            new($"{Mods}/12/Alfg", "o _P não muda nada"),
            new($"{Mods}/12/Zetg_P", "o _P passa na frente dos nomes sem ele")),
        new("13", "Os dois sem o _P no fim",
            new($"{Mods}/13/Alfh", "sem _P, " + Alphabetical),
            new($"{Mods}/13/Zeth", "sem _P, vale o último em ordem alfabética")),
        new("14", "Um _p minúsculo, contra um sem _P",
            new($"{Mods}/14/Alfi", "o _p minúsculo não vale como _P"),
            new($"{Mods}/14/Zeti_p", "o _p minúsculo vale como _P")),
        new("15", "LogicMods contra ~mods, os dois com _P",
            new($"{Logic}/15/Zetj_P", "vale o de LogicMods, que vem antes em ordem alfabética"),
            new($"{Mods}/15/Alfj_P", "vale o de ~mods")),
        new("16", "LogicMods sem _P, como quase todos, contra ~mods com _P",
            new($"{Logic}/16/Zetk", "vale o de LogicMods, mesmo sem _P"),
            new($"{Mods}/16/Alfk_P", "vale o de ~mods: " + Patch)),
        new("17", "Um pak solto ao lado de uma pasta",
            new($"{Mods}/17/Base/Dentro_P", "o da pasta vem antes, pela ordem alfabética"),
            new($"{Mods}/17/Marca_P", "os paks soltos vêm antes das pastas")),
        new("18", "Algarismos no começo do nome",
            new($"{Mods}/18/10x_P", "o 10 vem antes do 2: conta um algarismo de cada vez"),
            new($"{Mods}/18/2x_P", "o 2 vem antes do 10: conta o número inteiro")),
        new("19", "Um símbolo contra um algarismo",
            new($"{Mods}/19/#a_P", "os símbolos como # vêm antes dos algarismos"),
            new($"{Mods}/19/0a_P", "os algarismos vêm antes dos símbolos como #")),
        new("20", "Um pak sem container contra um com container",
            new($"{Mods}/20/Alfl_P", "o pak sem container conta como os outros", OrderContent.PakOnly),
            new($"{Mods}/20/Zetl_P", "vale o que está em container, qualquer que seja o nome")),
        new("21", "Um asset que só existe num pak sem container",
            new OrderCandidate($"{Mods}/21/Unico_P", "o jogo lê assets de um pak sem container", OrderContent.PakOnly)),
        new("22", "Arquivos soltos no .pak, como textos e .ini",
            new($"{Mods}/22/Alfm_P", $"no menu inicial aparece \"{FirstText}\": {Alphabetical}", OrderContent.Texts),
            new($"{Mods}/22/Zetm_P", $"no menu inicial aparece \"{LastText}\": vale o último em ordem alfabética", OrderContent.Texts)),
    ];

    /// <summary>
    /// Gera tudo em <paramref name="outputDirectory"/>, com as pastas como ficam na do jogo: basta copiar a <c>SB</c> por
    /// cima da dele.
    /// </summary>
    /// <param name="texts">O arquivo de textos em português do jogo.</param>
    public async Task<IReadOnlyList<string>> BuildAsync(string outputDirectory, string texts, CancellationToken cancellation = default)
    {
        var source = await vanilla.GetAsync(Template, cancellation)
            ?? throw new ToolchainException($"O vanilla não tem {Template}.");
        var layout = new GameLayout(outputDirectory);
        var published = new List<string>();
        foreach (var test in Cases)
        {
            foreach (var candidate in test.Candidates)
            {
                cancellation.ThrowIfCancellationRequested();
                using var work = new TempDirectory(workDirectory, "sonda");
                var target = Path.Combine([layout.Paks, .. candidate.File.Split('/')]);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                // As ferramentas trabalham com um nome simples, e o do teste, que pode ter acento ou não ter _P, só vem depois.
                var name = $"SBModKit_Ordem{test.MarkOf(candidate)}_P";
                if (candidate.Content == OrderContent.Container)
                {
                    WriteMaterial(source, test.Asset, test.MarkOf(candidate), work.Path);
                    using var staged = await packager.StageAsync(work.Path, name, cancellation: cancellation);
                    CheckMaterial(staged.Reread.Assets.Single().UassetPath, test, candidate);
                    foreach (var extension in (string[])[".ucas", ".utoc", ".pak"]) Publish(Path.ChangeExtension(staged.Utoc, extension), target + extension);
                }
                else
                {
                    var content = work.Combine("conteudo");
                    if (candidate.Content == OrderContent.Texts) await WriteTextsAsync(texts, ReferenceEquals(candidate, test.Candidates[0]) ? FirstText : LastText, content, cancellation);
                    else WriteMaterial(source, test.Asset, test.MarkOf(candidate), content);
                    var pak = work.Combine(name + ".pak");
                    await repak.PackAsync(content, pak, cancellation: cancellation);
                    await CheckPakAsync(pak, content, work.Combine("relido"), cancellation);
                    Publish(pak, target + ".pak");
                }
            }
        }
        published.AddRange(WriteScript(Path.Combine(layout.Binaries, "ue4ss", "Mods", ScriptMod)));
        return published;

        void Publish(string file, string target)
        {
            File.Copy(file, target, overwrite: true);
            published.Add(target);
        }
    }

    /// <summary>Copia o material com outro nome e o número na densidade.</summary>
    private void WriteMaterial(string source, string gamePath, int mark, string root)
    {
        var asset = loader.Load(source).Asset;
        var (oldName, newName) = (GamePath.ShortName(Template), GamePath.ShortName(gamePath));
        // Os dois nomes só aparecem no caminho do pacote e no export; trocados no NameMap, nenhum nome novo entra.
        for (var i = 0; i < asset.GetNameMapIndexList().Count; i++)
        {
            var name = asset.GetNameReference(i).Value;
            if (name == Template) asset.SetNameReference(i, new FString(gamePath));
            else if (name == oldName) asset.SetNameReference(i, new FString(newName));
        }
        asset.FolderName = new FString(gamePath);
        MarkOf(asset).Value = mark;
        loader.Save(asset, Path.Combine(root, GamePath.ToFilePath(gamePath)));
    }

    private void CheckMaterial(string uasset, OrderCase test, OrderCandidate candidate)
    {
        var asset = loader.Load(uasset).Asset;
        if (MarkOf(asset).Value != test.MarkOf(candidate) || asset.Exports.Single().ObjectName.ToString() != GamePath.ShortName(test.Asset))
        {
            throw new ToolchainException($"O arquivo do caso {test.Id} não saiu como planejado em {candidate.Name}; o pacote foi descartado.");
        }
    }

    private static FloatPropertyData MarkOf(UAsset asset) =>
        asset.Exports.OfType<NormalExport>().Single().Data.OfType<FloatPropertyData>().SingleOrDefault(p => p.Name.ToString() == Mark)
        ?? throw new ToolchainException($"No jogo atual, {Template} não tem mais o valor {Mark}. O teste precisa ser revisto.");

    private static async Task WriteTextsAsync(string texts, string replacement, string root, CancellationToken cancellation)
    {
        var target = Path.Combine([root, .. TextsFile.Split('/')]);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        await File.WriteAllBytesAsync(target, LocalizationFile.ReplaceText(await File.ReadAllBytesAsync(texts, cancellation), MenuText, replacement), cancellation);
    }

    /// <summary>Tudo o que entrou no <c>.pak</c> sai dele igual.</summary>
    private async Task CheckPakAsync(string pak, string content, string reread, CancellationToken cancellation)
    {
        await repak.UnpackAsync(pak, reread, cancellation: cancellation);
        foreach (var file in Directory.EnumerateFiles(content, "*", SearchOption.AllDirectories))
        {
            var copy = Path.Combine(reread, Path.GetRelativePath(content, file));
            if (!File.Exists(copy) || !File.ReadAllBytes(file).AsSpan().SequenceEqual(File.ReadAllBytes(copy)))
            {
                throw new ToolchainException($"{Path.GetFileName(file)} não saiu igual do .pak; o pacote foi descartado.");
            }
        }
    }

    private static IEnumerable<string> WriteScript(string folder)
    {
        using var stream = typeof(OrderProbe).Assembly.GetManifestResourceStream("ordem.lua")!;
        using var reader = new StreamReader(stream);
        var cases = new StringBuilder();
        foreach (var test in Cases.Where(c => c.Candidates[0].Content != OrderContent.Texts))
        {
            cases.Append(CultureInfo.InvariantCulture, $"    {{ id = {Lua(test.Id)}, question = {Lua(test.Question)}, asset = {Lua($"{test.Asset}.{GamePath.ShortName(test.Asset)}")}, candidates = {{\n");
            foreach (var candidate in test.Candidates) cases.Append(CultureInfo.InvariantCulture, $"        [{test.MarkOf(candidate)}] = {{ file = {Lua(candidate.File)}, meaning = {Lua(candidate.Meaning)} }},\n");
            cases.Append("    } },\n");
        }
        var script = Path.Combine(folder, "Scripts", "main.lua");
        Directory.CreateDirectory(Path.GetDirectoryName(script)!);
        File.WriteAllText(script, reader.ReadToEnd().Replace("\r\n", "\n", StringComparison.Ordinal).Replace("    --[[CASOS]]\n", cases.ToString(), StringComparison.Ordinal));
        yield return script;
        // Com este arquivo, o UE4SS liga o script sem que seja preciso mexer no mods.txt.
        var enabled = Path.Combine(folder, "enabled.txt");
        File.WriteAllText(enabled, "");
        yield return enabled;
    }

    private static string Lua(string text) => $"\"{text.Replace("\\", @"\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)}\"";
}

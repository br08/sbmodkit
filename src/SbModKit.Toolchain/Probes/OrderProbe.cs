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

    /// <summary>O idioma do jogo em que o último caso troca um texto: o <see cref="MenuText"/> é dele.</summary>
    public const string TextsLanguage = "pt-BR";

    /// <summary>O texto do menu inicial que o último caso troca. Os dois novos têm o mesmo tamanho.</summary>
    public const string MenuText = "Carregar Jogo";

    public const string FirstText = "PRIMEIRO PAK!";

    public const string LastText = "ULTIMO PAK!!!";

    private const string TextsFile = $"SB/Content/Localization/Game/{TextsLanguage}/Game.locres";

    /// <summary>Um material sem uso nenhum na jogabilidade depois de copiado com outro nome. A densidade guarda o número.</summary>
    private const string Template = "/Game/GameDesign/PhysicalMaterial/M_StatueC_Shot_Projectile1_Bounce";

    private const string Mark = "Density";

    private const string Mods = "~mods/" + Folder;

    private const string Logic = "LogicMods/" + Folder;

    public static IReadOnlyList<OrderCase> Cases =>
    [
        new("01", Tr("Control: two folders, as in test 1"),
            new($"{Mods}/01/Alfa/Ctl2_P", Tr("the first folder wins, as in test 1")),
            new($"{Mods}/01/Zeta/Ctl1_P", Tr("the opposite of test 1: be suspicious of all the rest"))),
        new("02", Tr("The _ against a letter, as in MR09G_P and MR09GR_P"),
            new($"{Mods}/02/Mg_P", Tr("the _ comes before letters")),
            new($"{Mods}/02/Mgr_P", Tr("the _ comes after letters"))),
        new("03", Tr("Lowercase and uppercase"),
            new($"{Mods}/03/bola_P", Tr("there's no difference between uppercase and lowercase")),
            new($"{Mods}/03/CASA_P", Tr("uppercase letters come before all the lowercase ones"))),
        new("04", Tr("A folder whose name is the beginning of another's, like Smooth Combat"),
            new($"{Mods}/04/Sol/Pre1_P", Tr("the folder with the shorter name comes first: the game compares folder by folder")),
            new($"{Mods}/04/Sol - Extra/Pre2_P", Tr("the folder with the longer name comes first: the game compares the whole path"))),
        new("05", Tr("An accented letter against one without an accent"),
            new($"{Mods}/05/Água_P", Tr("the accented letter is next to the letter without the accent")),
            new($"{Mods}/05/Zebra_P", Tr("accented letters come after all the others"))),
        new("06", Tr("Accented letters, lowercase and uppercase"),
            new($"{Mods}/06/áb_P", Tr("there's no difference between uppercase and lowercase with accents")),
            new($"{Mods}/06/Éa_P", Tr("with accents, uppercase letters come before lowercase ones"))),
        new("07", Tr("A number before the _P, as in A2_Hair_Red_2_P"),
            new($"{Mods}/07/Alfb_P", Tr("the number changes nothing")),
            new($"{Mods}/07/Zetb_2_P", Tr("the number goes ahead of names without a number"))),
        new("08", Tr("The number 0 before the _P"),
            new($"{Mods}/08/Alfc_P", Tr("the 0 doesn't count as a number")),
            new($"{Mods}/08/Zetc_0_P", Tr("the 0 goes ahead too"))),
        new("09", Tr("Two numbers before the _P"),
            new($"{Mods}/09/Alfd_9_P", Tr("between two with a number, the first one in alphabetical order wins")),
            new($"{Mods}/09/Zetd_10_P", Tr("between two with a number, the larger one wins"))),
        new("10", Tr("The same number before the _P in both"),
            new($"{Mods}/10/Alfe_3_P", Tr("with the same number, the first one in alphabetical order wins")),
            new($"{Mods}/10/Zete_3_P", Tr("with the same number, the last one in alphabetical order wins"))),
        new("11", Tr("A number with a dot before the _P"),
            new($"{Mods}/11/Alff_P", Tr("1.3 doesn't count as a number")),
            new($"{Mods}/11/Zetf_1.3_P", Tr("1.3 goes ahead too"))),
        new("12", Tr("Without the _P at the end, against one with _P"),
            new($"{Mods}/12/Alfg", Tr("the _P changes nothing")),
            new($"{Mods}/12/Zetg_P", Tr("the _P goes ahead of names without it"))),
        new("13", Tr("Both without the _P at the end"),
            new($"{Mods}/13/Alfh", Tr("without _P, the first one in alphabetical order wins")),
            new($"{Mods}/13/Zeth", Tr("without _P, the last one in alphabetical order wins"))),
        new("14", Tr("A lowercase _p, against one without _P"),
            new($"{Mods}/14/Alfi", Tr("the lowercase _p doesn't work as _P")),
            new($"{Mods}/14/Zeti_p", Tr("the lowercase _p works as _P"))),
        new("15", Tr("LogicMods against ~mods, both with _P"),
            new($"{Logic}/15/Zetj_P", Tr("the one in LogicMods wins, which comes first in alphabetical order")),
            new($"{Mods}/15/Alfj_P", Tr("the one in ~mods wins"))),
        new("16", Tr("LogicMods without _P, like almost all of them, against ~mods with _P"),
            new($"{Logic}/16/Zetk", Tr("the one in LogicMods wins, even without _P")),
            new($"{Mods}/16/Alfk_P", Tr("the one in ~mods wins: the end of the name weighs more than the alphabetical order"))),
        new("17", Tr("A loose pak next to a folder"),
            new($"{Mods}/17/Base/Dentro_P", Tr("the one in the folder comes first, by alphabetical order")),
            new($"{Mods}/17/Marca_P", Tr("loose paks come before folders"))),
        new("18", Tr("Digits at the start of the name"),
            new($"{Mods}/18/10x_P", Tr("10 comes before 2: one digit counts at a time")),
            new($"{Mods}/18/2x_P", Tr("2 comes before 10: the whole number counts"))),
        new("19", Tr("A symbol against a digit"),
            new($"{Mods}/19/#a_P", Tr("symbols like # come before digits")),
            new($"{Mods}/19/0a_P", Tr("digits come before symbols like #"))),
        new("20", Tr("A pak without a container against one with a container"),
            new($"{Mods}/20/Alfl_P", Tr("the pak without a container counts like the others"), OrderContent.PakOnly),
            new($"{Mods}/20/Zetl_P", Tr("the one in a container wins, whatever its name"))),
        new("21", Tr("An asset that only exists in a pak without a container"),
            new OrderCandidate($"{Mods}/21/Unico_P", Tr("the game reads assets from a pak without a container"), OrderContent.PakOnly)),
        new("22", Tr("Loose files in the .pak, such as texts and .ini"),
            new($"{Mods}/22/Alfm_P", Tr("the start menu shows \"PRIMEIRO PAK!\": the first one in alphabetical order wins"), OrderContent.Texts),
            new($"{Mods}/22/Zetm_P", Tr("the start menu shows \"ULTIMO PAK!!!\": the last one in alphabetical order wins"), OrderContent.Texts)),
    ];

    /// <summary>
    /// Gera tudo em <paramref name="outputDirectory"/>, com as pastas como ficam na do jogo: basta copiar a <c>SB</c> por
    /// cima da dele.
    /// </summary>
    /// <param name="texts">O arquivo de textos em português do jogo.</param>
    public async Task<IReadOnlyList<string>> BuildAsync(string outputDirectory, string texts, CancellationToken cancellation = default)
    {
        var source = await vanilla.RequireAsync(Template, cancellation);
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
            throw new ToolchainException(Tr($"The file of case {test.Id} didn't come out as planned in {candidate.Name}, so the package was discarded."));
        }
    }

    private static FloatPropertyData MarkOf(UAsset asset) =>
        asset.Exports.OfType<NormalExport>().Single().Data.OfType<FloatPropertyData>().SingleOrDefault(p => p.Name.ToString() == Mark)
        ?? throw new ToolchainException(Tr("In the current game, the material used by the test no longer has the value Density. The test needs a review."));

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
                throw new ToolchainException(Tr($"{Path.GetFileName(file)} didn't come out of the .pak unchanged, so the package was discarded."));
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
        File.WriteAllText(script, reader.ReadToEnd().Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace("    --[[CASOS]]\n", cases.ToString(), StringComparison.Ordinal)
            .Replace("    --[[TEXTOS]]\n", string.Concat(ScriptTexts().Select(t => $"    {t.Key} = {Lua(t.Text)},\n")), StringComparison.Ordinal));
        yield return script;
        // Com este arquivo, o UE4SS liga o script sem que seja preciso mexer no mods.txt.
        var enabled = Path.Combine(folder, "enabled.txt");
        File.WriteAllText(enabled, "");
        yield return enabled;
    }

    /// <summary>O que o script escreve, com os valores no formato do Lua.</summary>
    private static IEnumerable<(string Key, string Text)> ScriptTexts() =>
    [
        ("title", Tr("Order of the mods: %s")),
        ("summary", Tr("%d of %d cases answered, on %s")),
        ("wins", Tr("%s wins")),
        ("noAnswer", Tr("no answer: %s")),
        ("unexpected", Tr("unexpected number, %s")),
        ("tooEarly", Tr("the game doesn't let files be loaded yet")),
        ("notLoaded", Tr("the game didn't load the file")),
        ("error", Tr("error: %s")),
        ("notWritten", Tr("Couldn't write the result: %s")),
    ];

    private static string Lua(string text) => $"\"{text.Replace("\\", @"\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)}\"";
}

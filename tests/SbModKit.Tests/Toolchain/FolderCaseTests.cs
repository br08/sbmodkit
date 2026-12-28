using SbModKit.Core;
using SbModKit.Diff;
using SbModKit.Edit;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;
using UAssetAPI.UnrealTypes;

namespace SbModKit.Tests.Toolchain;

/// <summary>
/// Um mod que cita um pacote do jogo com outra grafia na pasta, como <c>materials</c> no lugar de <c>Materials</c>, e traz
/// esse pacote: copiado sem ele, o import passa a ter o nome do jogo, e a cópia continua inteira (docs/tasks/F9_TRAJES.md, item 3).
/// </summary>
[Collection(GameCollection.Name)]
[Trait("Categoria", "Integração")]
public sealed class FolderCaseTests(GameFixture game) : IDisposable
{
    /// <summary>Uma camada de paisagem que importa só um pacote do jogo: o material físico dela.</summary>
    private const string Layer = "/Game/DLC_2/Art/TA/Material/Landscape_NK/LayerA_LayerInfo";

    private const string Material = "/Game/Art/BG/Physics_Material/Grass";

    /// <summary>O mesmo material, com a pasta em minúsculas: o mesmo pacote para o jogo.</summary>
    private const string LowerMaterial = "/Game/Art/BG/physics_material/Grass";

    private const string ModLayer = "/Game/SBModKitTeste/Grafia/Camada";

    private readonly TempDirectory _work = new(game.WorkDirectory, "grafia");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose() => _work.Dispose();

    [Fact]
    public async Task Copia_sem_o_pacote_citado_com_outra_grafia_na_pasta_continua_inteira()
    {
        game.RequireGame();
        var root = _work.Combine("mod");
        await CopyRenamedAsync(Layer, root, new Dictionary<string, string> { [Layer] = ModLayer, [Material] = LowerMaterial });
        await CopyRenamedAsync(Material, root, new Dictionary<string, string> { [Material] = LowerMaterial });
        var mod = Path.Combine(root, "trio", "Grafia_P.utoc");
        await game.Retoc.ToZenAsync(Path.Combine(root, "legacy"), mod, Cancellation);

        var extraction = await game.Extractor.ExtractAsync(mod, _work.Combine("extraido"), cancellation: Cancellation);
        var layer = extraction.Find(ModLayer)!.UassetPath;
        // No mod, o import tem o nome que o autor escreveu, porque o pacote está nele.
        Assert.Contains(game.Loader.Load(layer).Asset.Imports, i => i.ObjectName.ToString() == LowerMaterial);

        var imports = (await game.Retoc.ListAsync(mod, includeImports: true, Cancellation)).Single(c => c.GamePath == ModLayer).ImportedPackages;
        var builder = new PackageBuilder(game.Loader, game.Vanilla, game.Packager, game.Retoc, game.Repak, new AssetDiffer(Trees.Rules), _work.Combine("tmp"));
        var content = new PackageContent { Name = "TesteGrafia_P", Copies = [new AssetCopySource(ModLayer, layer, imports)] };

        // Sem o material, a releitura acha o do jogo, com a grafia do jogo; antes, a conferência recusava o pacote por isso.
        var files = await builder.BuildAsync(content, _work.Combine("pacote"), Cancellation);

        Assert.Contains(files, f => f.EndsWith("TesteGrafia_P.utoc", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("/game/art/bg/physics_material/grass", false)]
    [InlineData("/Game/Art/BG/Physics_Material/Rock", true)]
    public async Task So_a_grafia_e_ignorada_outro_pacote_continua_sendo_diferenca(string renamed, bool isLoss)
    {
        game.RequireGame();
        var original = (await game.Vanilla.GetAsync(Layer, Cancellation))!;
        var asset = game.Loader.Load(original).Asset;
        // Como faz o retoc ao reconstruir o cabeçalho: o nome novo vai para o fim, e o import passa a apontar para ele.
        asset.AddNameReference(new FString(renamed));
        asset.Imports.Single(i => i.ObjectName.ToString() == Material).ObjectName = new FName(asset, renamed);
        var copy = _work.Combine("copia", GamePath.ToFilePath(Layer).Replace('/', Path.DirectorySeparatorChar));
        game.Loader.Save(asset, copy);

        var loss = AssetCopy.FindLoss(original, copy);

        if (isLoss) Assert.Contains("import", loss, StringComparison.Ordinal);
        else Assert.Null(loss);
    }

    /// <summary>Grava um asset do jogo em outro caminho, trocando nos nomes dele os caminhos dados. O primeiro é o do asset.</summary>
    private async Task CopyRenamedAsync(string gamePath, string root, IReadOnlyDictionary<string, string> renames)
    {
        var asset = game.Loader.Load((await game.Vanilla.GetAsync(gamePath, Cancellation))!).Asset;
        var names = renames.SelectMany(r => new[] { (r.Key, r.Value), (GamePath.ShortName(r.Key), GamePath.ShortName(r.Value)) }).DistinctBy(r => r.Item1).ToDictionary(StringComparer.Ordinal);
        for (var i = 0; i < asset.GetNameMapIndexList().Count; i++)
        {
            if (names.TryGetValue(asset.GetNameReference(i).Value, out var renamed)) asset.SetNameReference(i, new FString(renamed));
        }
        var target = renames[gamePath];
        asset.FolderName = new FString(target);
        game.Loader.Save(asset, Path.Combine(root, "legacy", GamePath.ToFilePath(target).Replace('/', Path.DirectorySeparatorChar)));
    }
}

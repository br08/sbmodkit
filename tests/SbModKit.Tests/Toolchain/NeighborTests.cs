using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Diff;
using SbModKit.Edit;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;
using SbModKit.Workspace;
using UAssetAPI.UnrealTypes;

namespace SbModKit.Tests.Toolchain;

/// <summary>
/// Um mod que importa um pacote de outro mod, como um traje que usa a pele de outro: com o outro mod ao lado na extração,
/// o import tem nome e o asset sai inteiro (docs/tasks/F9_TRAJES.md). Os dois mods são feitos aqui, com arquivos pequenos do jogo
/// em caminhos novos; não dependem de nenhum mod instalado.
/// </summary>
[Collection(GameCollection.Name)]
[Trait("Categoria", "Integração")]
public sealed class NeighborTests(GameFixture game) : IDisposable
{
    /// <summary>Uma camada de paisagem que importa só um pacote do jogo: o material físico dela.</summary>
    private const string Layer = "/Game/DLC_2/Art/TA/Material/Landscape_NK/LayerA_LayerInfo";

    private const string Material = "/Game/Art/BG/Physics_Material/Grass";

    private const string ModLayer = "/Game/SBModKitTeste/Vizinhos/Camada";

    private const string NeighborMaterial = "/Game/SBModKitTeste/Vizinhos/Grama";

    private readonly TempDirectory _work = new(game.WorkDirectory, "vizinhos");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose() => _work.Dispose();

    [Fact]
    public async Task Sem_o_vizinho_o_import_fica_sem_nome()
    {
        var mods = await CreateModsAsync();

        var asset = await ExtractAsync(mods.Mod, []);

        Assert.NotEmpty(game.Loader.Load(asset).UnresolvedImports);
    }

    [Fact]
    public async Task Com_o_vizinho_ao_lado_o_import_tem_nome_e_o_asset_sai_inteiro()
    {
        var mods = await CreateModsAsync();

        var asset = await ExtractAsync(mods.Mod, [mods.Neighbor]);

        Assert.Empty(game.Loader.Load(asset).UnresolvedImports);
        Assert.Null(AssetCopy.FindLoss(mods.Original, asset));
    }

    [Fact]
    public async Task Vizinho_que_traz_o_proprio_asset_com_outro_conteudo_fica_de_fora()
    {
        var mods = await CreateModsAsync();

        var alone = await ExtractAsync(mods.Mod, [mods.Rival]);
        Assert.NotEmpty(game.Loader.Load(alone).UnresolvedImports);

        // Com os dois, vale o que não troca o asset do mod.
        var both = await ExtractAsync(mods.Mod, [mods.Rival, mods.Neighbor]);
        Assert.Empty(game.Loader.Load(both).UnresolvedImports);
        Assert.Null(AssetCopy.FindLoss(mods.Original, both));
    }

    [Fact]
    public async Task O_pacote_novo_e_relido_com_os_mesmos_vizinhos()
    {
        var mods = await CreateModsAsync();
        var asset = await ExtractAsync(mods.Mod, [mods.Neighbor]);
        var index = await game.Vanilla.GetIndexAsync(Cancellation);
        var imports = (await game.Retoc.ListAsync(mods.Mod, includeImports: true, Cancellation)).Single(c => c.IsPackage).ImportedPackages;
        var builder = new PackageBuilder(game.Loader, game.Vanilla, game.Packager, game.Retoc, game.Repak, new AssetDiffer(Trees.Rules), _work.Combine("tmp"));
        var copy = new PackageContent { Name = "TesteVizinhos_P", Copies = [new AssetCopySource(ModLayer, asset, imports)] };

        // Sem eles, a releitura perde o nome do import, e a conferência recusa o pacote.
        var refused = await Assert.ThrowsAsync<PackageCheckException>(() => builder.BuildAsync(copy, _work.Combine("sem"), Cancellation));
        Assert.Contains("não ficou inteira", refused.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(_work.Combine("sem")));

        var files = await builder.BuildAsync(copy with { Neighbors = [mods.Neighbor] }, _work.Combine("com"), Cancellation);

        Assert.Contains(files, f => f.EndsWith("TesteVizinhos_P.utoc", StringComparison.Ordinal));
        Assert.Null(index.FilePathOf(NeighborMaterial));
        Assert.DoesNotContain((await game.Retoc.ListAsync(files.Single(f => f.EndsWith(".utoc", StringComparison.Ordinal)), cancellation: Cancellation)), c => c.GamePath == NeighborMaterial);
    }

    [Fact]
    public async Task O_que_foi_extraido_sem_o_vizinho_nao_e_reaproveitado_depois_que_ele_aparece()
    {
        var mods = await CreateModsAsync();
        var mod = await PackageOfAsync(mods.Mod);
        var neighbor = await PackageOfAsync(mods.Neighbor);
        IReadOnlyList<ModPackage> around = [];
        var store = new ModAssetStore(game.Extractor, game.Repak, _work.Combine("cache"), (_, _) => Task.FromResult(around));

        var before = (await store.GetAsync(mod, mod.Assets, Cancellation))[ModLayer];
        Assert.NotEmpty(game.Loader.Load(before).UnresolvedImports);

        around = [neighbor];
        var after = (await store.GetAsync(mod, mod.Assets, Cancellation))[ModLayer];

        Assert.NotEqual(before, after);
        Assert.Empty(game.Loader.Load(after).UnresolvedImports);
        Assert.Equal([mods.Neighbor], await store.NeighborContainersAsync(mod, Cancellation));
    }

    private async Task<ModPackage> PackageOfAsync(string utoc)
    {
        var chunks = (await game.Retoc.ListAsync(utoc, cancellation: Cancellation)).Where(c => c.IsPackage).ToList();
        return new ModPackage
        {
            Id = Path.GetFileNameWithoutExtension(utoc),
            Name = Path.GetFileNameWithoutExtension(utoc),
            Folder = Path.GetDirectoryName(utoc)!,
            Kind = ModKind.Zen,
            Files = [utoc],
            Fingerprint = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(utoc))),
            Assets = [.. chunks.Select(c => new ProvidedAsset(c.GamePath!, c.FilePath!, c.PackageId, "", true, c.Size, false))],
        };
    }

    private async Task<string> ExtractAsync(string utoc, IReadOnlyList<string> neighbors)
    {
        var output = _work.Combine("extraido", Guid.NewGuid().ToString("N"));
        var extraction = await game.Extractor.ExtractAsync(utoc, output, neighbors: neighbors, cancellation: Cancellation);
        Assert.Empty(extraction.Errors);
        return Assert.Single(extraction.Assets).UassetPath;
    }

    /// <param name="Mod">A camada, num caminho novo, importando o material do vizinho.</param>
    /// <param name="Neighbor">O material, num caminho que o jogo não tem.</param>
    /// <param name="Rival">O mesmo material e, no caminho da camada do mod, outra cópia dele.</param>
    /// <param name="Original">A camada do mod antes de empacotar.</param>
    private sealed record Mods(string Mod, string Neighbor, string Rival, string Original);

    private async Task<Mods> CreateModsAsync()
    {
        game.RequireGame();
        var renames = new Dictionary<string, string> { [Material] = NeighborMaterial, [Layer] = ModLayer };

        var neighbor = _work.Combine("vizinho");
        await CopyRenamedAsync(Material, NeighborMaterial, neighbor, renames);
        var mod = _work.Combine("mod");
        var original = await CopyRenamedAsync(Layer, ModLayer, mod, renames);
        var rival = _work.Combine("rival");
        await CopyRenamedAsync(Material, NeighborMaterial, rival, renames);
        await CopyRenamedAsync(Material, ModLayer, rival, new Dictionary<string, string> { [Material] = ModLayer });

        return new Mods(await PackAsync(mod, "Camada_P"), await PackAsync(neighbor, "Grama_P"), await PackAsync(rival, "Rival_P"), original);
    }

    /// <summary>Grava um asset do jogo em outro caminho, trocando nos nomes dele os caminhos dados, por extenso e só o nome.</summary>
    private async Task<string> CopyRenamedAsync(string gamePath, string target, string root, IReadOnlyDictionary<string, string> renames)
    {
        var asset = game.Loader.Load((await game.Vanilla.GetAsync(gamePath, Cancellation))!).Asset;
        var names = renames.SelectMany(r => new[] { (r.Key, r.Value), (GamePath.ShortName(r.Key), GamePath.ShortName(r.Value)) }).ToDictionary(StringComparer.Ordinal);
        for (var i = 0; i < asset.GetNameMapIndexList().Count; i++)
        {
            if (names.TryGetValue(asset.GetNameReference(i).Value, out var renamed)) asset.SetNameReference(i, new FString(renamed));
        }
        asset.FolderName = new FString(target);
        var file = Path.Combine(root, "legacy", GamePath.ToFilePath(target).Replace('/', Path.DirectorySeparatorChar));
        game.Loader.Save(asset, file);
        return file;
    }

    private async Task<string> PackAsync(string root, string name)
    {
        var utoc = Path.Combine(root, "trio", name + ".utoc");
        await game.Retoc.ToZenAsync(Path.Combine(root, "legacy"), utoc, Cancellation);
        return utoc;
    }
}

using SbModKit.Core;
using SbModKit.Diff;
using SbModKit.Edit;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;
using UAssetAPI.UnrealTypes;

namespace SbModKit.Tests.Toolchain;

/// <summary>
/// Um mod cuja malha cita a física que o autor não incluiu e que nenhum mod tem: a extração descobre o nome dela pelos nomes
/// automáticos da Unreal (docs/tasks/F9_TRAJES.md). A malha é uma pequena do jogo, gravada num caminho novo.
/// </summary>
[Collection(GameCollection.Name)]
[Trait("Categoria", "Integração")]
public sealed class DiscoveredNameTests(GameFixture game) : IDisposable
{
    /// <summary>Uma malha de 5 KB que cita a física dela e um objeto de dentro da física, o <c>SkeletalBodySetup_0</c>.</summary>
    private const string Mesh = "/Game/Art/Character/Monster/CH_M_Dummy/BOX20";

    private const string Physics = "/Game/Art/Character/Monster/CH_M_Dummy/BOX20_PhysicsAsset";

    /// <summary>
    /// Um blueprint do jogo que cita a física <c>CH_W_Sword_01_PhysicsAsset</c>, da pasta dele, e o <c>SkeletalBodySetup_8</c>
    /// de dentro dela.
    /// </summary>
    private const string Blueprint = "/Game/Art/Character/Weapon/Sword/CH_W_Sword_01/BP_CH_W_Sword_seq";

    private const string BlueprintMesh = "/Game/Art/Character/Weapon/Sword/CH_W_Sword_01/CH_W_Sword_seq";

    private const string Folder = "/Game/SBModKitTeste/Nomes";

    private const string ModMesh = Folder + "/Caixa";

    private readonly TempDirectory _work = new(game.WorkDirectory, "nomes");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose() => _work.Dispose();

    [Theory]
    [InlineData(ModMesh, ModMesh + "_PhysicsAsset")]
    [InlineData(ModMesh, ModMesh + "_Physics")]
    [InlineData(ModMesh + "_NoAcc", Folder + "/Nomes_PhysicsAsset")]
    public async Task O_nome_da_fisica_e_descoberto_e_a_malha_sai_inteira(string mesh, string physics)
    {
        var (mod, original) = await CreateModAsync(mesh, physics);

        var asset = Assert.Single(await ExtractAsync(mod)).UassetPath;

        Assert.Empty(game.Loader.Load(asset).UnresolvedImports);
        Assert.Null(AssetCopy.FindLoss(original, asset));
    }

    [Fact]
    public async Task Fisica_com_nome_fora_do_padrao_continua_sem_nome()
    {
        var (mod, _) = await CreateModAsync(ModMesh, Folder + "/Outra");

        var asset = Assert.Single(await ExtractAsync(mod)).UassetPath;

        Assert.NotEmpty(game.Loader.Load(asset).UnresolvedImports);
    }

    [Fact]
    public async Task Nome_tentado_que_e_de_um_pacote_do_jogo_nao_toma_o_lugar_dele()
    {
        // O blueprint cita a física do jogo, e um objeto de dentro dela que o molde não tem. Aqui ele também cita uma malha que
        // ninguém tem, e isso faz a extração tentar nomes; um deles, pela pasta, é o da física do jogo.
        // Com o retoc de hoje, a física do jogo vence mesmo que a cópia do molde vá para a pasta: este teste confere o
        // resultado, e não a precaução de só pôr na pasta os nomes que valem.
        var root = _work.Combine("mod");
        await CopyRenamedAsync(Blueprint, root, new Dictionary<string, string> { [Blueprint] = Blueprint, [BlueprintMesh] = Folder + "/Outra" });
        var mod = await PackAsync(root, "Espada_P");

        var asset = game.Loader.Load(Assert.Single(await ExtractAsync(mod)).UassetPath);

        // Fica sem nome só o que é da malha que ninguém tem; o objeto de dentro da física continua com o nome do jogo.
        Assert.NotEmpty(asset.UnresolvedImports);
        var bodySetup = asset.Asset.Imports.FindIndex(i => i.ObjectName.ToString() == "SkeletalBodySetup_8");
        Assert.NotEqual(-1, bodySetup);
        Assert.DoesNotContain(bodySetup, asset.UnresolvedImports);
    }

    [Fact]
    public async Task O_pacote_novo_e_conferido_sem_levar_a_fisica_descoberta()
    {
        var (mod, _) = await CreateModAsync(ModMesh, ModMesh + "_PhysicsAsset");
        var asset = Assert.Single(await ExtractAsync(mod)).UassetPath;
        var imports = (await game.Retoc.ListAsync(mod, includeImports: true, Cancellation)).Single(c => c.IsPackage).ImportedPackages;
        var builder = new PackageBuilder(game.Loader, game.Vanilla, game.Packager, game.Retoc, game.Repak, new AssetDiffer(Trees.Rules), _work.Combine("tmp"));
        var content = new PackageContent { Name = "TesteNomes_P", Copies = [new AssetCopySource(ModMesh, asset, imports)] };

        // A releitura também descobre o nome; sem isso, a conferência recusaria o pacote.
        var files = await builder.BuildAsync(content, _work.Combine("pacote"), Cancellation);

        var utoc = files.Single(f => f.EndsWith(".utoc", StringComparison.Ordinal));
        var packaged = (await game.Retoc.ListAsync(utoc, cancellation: Cancellation)).Where(c => c.IsPackage).Select(c => c.GamePath);
        Assert.Equal([ModMesh], packaged);
    }

    private async Task<IReadOnlyList<ExtractedAsset>> ExtractAsync(string utoc)
    {
        var output = _work.Combine("extraido", Guid.NewGuid().ToString("N"));
        var extraction = await game.Extractor.ExtractAsync(utoc, output, cancellation: Cancellation);
        Assert.Empty(extraction.Errors);
        return extraction.Assets;
    }

    /// <summary>A malha em <paramref name="mesh"/>, citando a física em <paramref name="physics"/>, num mod sem a física.</summary>
    /// <returns>O <c>.utoc</c> do mod e a malha antes de empacotar.</returns>
    private async Task<(string Mod, string Original)> CreateModAsync(string mesh, string physics)
    {
        game.RequireGame();
        var root = _work.Combine("mod");
        var original = await CopyRenamedAsync(Mesh, root, new Dictionary<string, string> { [Mesh] = mesh, [Physics] = physics });
        return (await PackAsync(root, "Caixa_P"), original);
    }

    /// <summary>
    /// Grava um asset do jogo em outro caminho, trocando nos nomes dele os caminhos dados, por extenso e só o nome. O
    /// primeiro caminho dado é o do asset.
    /// </summary>
    private async Task<string> CopyRenamedAsync(string gamePath, string root, IReadOnlyDictionary<string, string> renames)
    {
        game.RequireGame();
        var asset = game.Loader.Load((await game.Vanilla.GetAsync(gamePath, Cancellation))!).Asset;
        var names = renames.SelectMany(r => new[] { (r.Key, r.Value), (GamePath.ShortName(r.Key), GamePath.ShortName(r.Value)) }).ToDictionary(StringComparer.Ordinal);
        for (var i = 0; i < asset.GetNameMapIndexList().Count; i++)
        {
            if (names.TryGetValue(asset.GetNameReference(i).Value, out var renamed)) asset.SetNameReference(i, new FString(renamed));
        }
        var target = renames[gamePath];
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

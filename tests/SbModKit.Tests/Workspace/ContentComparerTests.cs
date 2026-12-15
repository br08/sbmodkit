using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Core.Values;
using SbModKit.Toolchain;
using SbModKit.Workspace;

namespace SbModKit.Tests.Workspace;

/// <summary>Os arquivos que um mod não mesclável traz, como os de LogicMods, só são comparados pelo conteúdo.</summary>
public class ContentComparerTests
{
    private const string Actor = "/Game/Mods/QuickSprintAnywhere/ModActor";
    private const string Herald = "Herald of Goddess/Herald_of_Goddess_P";
    private const string Sprint = "LogicMods/Quick Sprint - 2.5 seconds/QuickSprintAnywhere";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public void Mesmo_conteudo_em_todos_e_um_arquivo_identico()
    {
        var shared = Shared((Herald, "a"), (Sprint, "a"));

        Assert.Equal(ContentMatch.Identical, shared.Content);
        Assert.Equal([Herald, Sprint], Assert.Single(shared.Outcome.Accepted).Mods);
        Assert.Empty(shared.Outcome.Conflicts);
    }

    [Fact]
    public void Conteudos_diferentes_viram_um_lado_por_versao()
    {
        var shared = Shared(("A", "a"), ("B", "b"), ("C", "a"));

        Assert.Equal(ContentMatch.Different, shared.Content);
        var conflict = Assert.Single(shared.Outcome.Conflicts);
        Assert.Equal(["A+C", "B"], conflict.Sides.Select(s => string.Join('+', s.Mods)));
        // O jogo não tem este arquivo: não há versão dele para manter.
        Assert.False(conflict.CanKeepVanilla);
    }

    [Fact]
    public void Sem_o_conteudo_de_um_deles_nao_da_para_saber() =>
        Assert.Equal(ContentMatch.Unknown, Shared(("A", "a"), ("B", null)).Content);

    [Fact]
    public async Task Sem_hash_em_algum_mod_compara_os_bytes_extraidos_de_todos()
    {
        using var directory = new TempDirectory(Path.GetTempPath(), "sbmodkit-conteudo");
        // O hash do container do Herald não se compara com bytes: os dois são extraídos.
        var outcome = await CompareAsync(directory, Mod(Herald, ModKind.Zen, "ExportBundleData:abc"), Mod(Sprint, ModKind.LogicMod, null), _ => [1, 2, 3]);

        Assert.Equal(ContentMatch.Identical, new SharedAsset(Actor, [Herald, Sprint], outcome).Content);
        Assert.StartsWith("bytes:.uasset:", ((ScalarNode)Assert.Single(outcome.Accepted).Change.Value!).Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Bytes_diferentes_sao_versoes_diferentes()
    {
        using var directory = new TempDirectory(Path.GetTempPath(), "sbmodkit-conteudo");
        var outcome = await CompareAsync(directory, Mod(Herald, ModKind.Zen, null), Mod(Sprint, ModKind.LogicMod, null), mod => mod.Id == Herald ? [1] : [2]);

        Assert.Equal(ContentMatch.Different, new SharedAsset(Actor, [Herald, Sprint], outcome).Content);
    }

    [Fact]
    public async Task Extracao_que_falha_deixa_o_conteudo_desconhecido()
    {
        using var directory = new TempDirectory(Path.GetTempPath(), "sbmodkit-conteudo");
        var outcome = await CompareAsync(directory, Mod(Herald, ModKind.Zen, null), Mod(Sprint, ModKind.LogicMod, null), mod => mod.Id == Sprint ? throw new ToolchainException("O retoc não abriu o container.") : [1]);

        Assert.Equal(ContentMatch.Unknown, new SharedAsset(Actor, [Herald, Sprint], outcome).Content);
    }

    private static SharedAsset Shared(params (string Mod, string? Content)[] versions) =>
        new(Actor, [.. versions.Select(v => v.Mod)], ContentComparer.OutcomeOf(Actor, inGame: false, versions));

    /// <param name="bytes">O que a extração de cada mod devolve no .uasset; o .uexp é igual em todos.</param>
    private static async Task<SbModKit.Merge.MergeOutcome> CompareAsync(TempDirectory directory, ModPackage first, ModPackage second, Func<ModPackage, byte[]> bytes)
    {
        var comparer = new ContentComparer(
            (mod, assets, _) =>
            {
                var file = directory.Combine(mod.Id.Replace('/', '_') + ".uasset");
                File.WriteAllBytes(file, bytes(mod));
                File.WriteAllBytes(Path.ChangeExtension(file, ".uexp"), [9, 9]);
                return Task.FromResult<IReadOnlyDictionary<string, string>>(assets.ToDictionary(a => a.GamePath, _ => file));
            },
            FileHasher.Instance);
        var entry = new AssetEntry(Actor, "Blueprint", false, [first, second]);
        return (await comparer.CompareAsync([entry], _ => false, Cancellation))[Actor];
    }

    private static ModPackage Mod(string id, ModKind kind, string? hash) => new()
    {
        Id = id,
        Name = id[(id.LastIndexOf('/') + 1)..],
        Folder = "/jogo/" + id,
        Kind = kind,
        Files = [],
        Fingerprint = "f-" + id,
        Assets = [new ProvidedAsset(Actor, "SB/Content/Mods/QuickSprintAnywhere/ModActor.uasset", 1, "Blueprint", false, 100, false, hash)],
    };
}

using SbModKit.Core.Domain;
using SbModKit.Merge;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;
using SbModKit.Workspace;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;

namespace SbModKit.Tests.Workspace;

/// <summary>
/// Aceite da F7: uma atualização do jogo simulada com uma tabela real. O jogo instalado faz o papel da versão
/// nova; a antiga é uma cópia da tabela com dois valores trocados e uma linha a menos.
/// </summary>
[Collection(GameCollection.Name)]
[Trait("Categoria", "Integração")]
public sealed class RebaseTests(GameFixture fixture) : IDisposable
{
    private const string LevelTable = "/Game/Local/Data/CharacterLevelTable";

    private readonly TempDirectory _root = new(fixture.WorkDirectory, "atualizacao");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose() => _root.Dispose();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Merge_feito_na_versao_antiga_e_refeito_sem_desfazer_a_atualizacao(bool hasSnapshot)
    {
        var (workspace, old) = await SimulateUpdateAsync(hasSnapshot);
        var stale = await AddModAsync(workspace, "ModVelho_P", fromOldVersion: true, rows => Set(rows, 20, "StatValue1", 9999));
        var fresh = await AddModAsync(workspace, "ModNovo_P", fromOldVersion: false, rows => Set(rows, 10, "StatValue1", 500));

        // O diff já separa o que é do autor do que é só a tabela antiga.
        var diff = await workspace.GroupAsync(stale, cancellation: Cancellation);
        Assert.Equal(4, diff.Diff.Changes.Count());
        Assert.Equal(hasSnapshot ? 3 : 1, diff.Groups.Single(g => g.Title == "CharacterLevelTable: provável tabela velha").Changes.Count);

        // Um merge em que, na época, o conflito foi decidido a favor do mod antigo.
        var plan = await workspace.PlanMergeAsync(new MergeRequest { Mods = [stale, fresh] }, Cancellation);
        var conflict = Assert.Single(plan.Outcome.Conflicts);
        Assert.Equal(hasSnapshot, conflict.IsSuspect);
        var built = await workspace.BuildMergeAsync(await workspace.FinishMergeAsync(plan, new Dictionary<string, Choice> { [conflict.Id] = Choice.Of(stale.Id) }, Cancellation), "Simulado_P", cancellation: Cancellation);
        (built.Manifest with { Game = old }).Save(Path.Combine(built.Directory, BuildManifest.FileName));
        Assert.False(Assert.Single(workspace.FindPackages(), p => p.Manifest.Package == "Simulado_P").IsCurrent);

        var rebase = await workspace.PlanRebaseAsync("Simulado", cancellation: Cancellation);

        if (hasSnapshot)
        {
            // Os dois valores antigos e a linha que faltava saem; o conflito deixa de existir.
            Assert.Equal(3, rebase.Reverted.Count);
            Assert.Empty(rebase.Merge!.Outcome.Conflicts);
            Assert.Equal(conflict.Id, Assert.Single(rebase.Unused).Path.Id);
        }
        else
        {
            // Sem a versão antiga, só dá para saber que a linha falta; a decisão sobre o conflito continua valendo.
            Assert.Equal(ChangeKind.Removed, Assert.Single(rebase.Reverted).Kind);
            Assert.Equal(Choice.Of(stale.Id), Assert.Single(rebase.Choices).Value);
        }
        var result = await ChangesOfAsync(workspace, await workspace.BuildMergeAsync(await workspace.FinishMergeAsync(rebase.Merge!, rebase.Choices, Cancellation), "Simulado_P", cancellation: Cancellation));

        Assert.DoesNotContain(result, c => c.Kind == ChangeKind.Removed);
        Assert.Contains(result, c => c.Value!.ToDisplay() == "9999");
        if (hasSnapshot) Assert.Equal(["500", "9999"], result.Select(c => c.Value!.ToDisplay()).Order());
        Assert.True(Assert.Single(workspace.FindPackages(), p => p.Manifest.Package == "Simulado_P").IsCurrent);
    }

    [Fact]
    public async Task Edicao_e_refeita_com_o_que_estava_desligado_e_os_valores_digitados()
    {
        var (workspace, old) = await SimulateUpdateAsync(hasSnapshot: true);
        var mod = await AddModAsync(workspace, "ModVelho_P", fromOldVersion: true, rows =>
        {
            Set(rows, 20, "StatValue1", 9999);
            Set(rows, 21, "StatValue1", 8888);
        });
        var changes = (await workspace.Differ.DiffAsync(mod, cancellation: Cancellation)).Changes.ToList();
        Change Of(string value) => changes.Single(c => c.Value?.ToDisplay() == value);
        var edit = await workspace.PlanEditAsync(mod, new EditRequest { Off = [Of("8888").Id], Set = [$"{Of("9999").Id}=7777"] }, Cancellation);
        var built = await workspace.BuildEditAsync(edit, "Edicao_P", cancellation: Cancellation);
        (built.Manifest with { Game = old }).Save(Path.Combine(built.Directory, BuildManifest.FileName));

        var rebase = await workspace.PlanRebaseAsync("Edicao_P", cancellation: Cancellation);
        var result = await ChangesOfAsync(workspace, await workspace.BuildEditAsync(rebase.Edit!, "Edicao_P", cancellation: Cancellation));

        Assert.Equal("7777", Assert.Single(result).Value!.ToDisplay());
        Assert.Equal(3, rebase.Reverted.Count);
        // Com a opção de manter, o pacote volta a trazer o que era da versão antiga.
        Assert.Equal(4, (await workspace.PlanRebaseAsync("Edicao_P", keepReversions: true, Cancellation)).Edit!.Accepted.Count);
    }

    [Fact]
    public async Task Mod_que_veio_num_7z_com_outros_e_achado_pelo_conteudo()
    {
        var (workspace, _) = await SimulateUpdateAsync(hasSnapshot: false);
        await AddModAsync(workspace, "ModA_P", fromOldVersion: false, rows => Set(rows, 20, "StatValue1", 9999));
        await AddModAsync(workspace, "ModB_P", fromOldVersion: false, rows => Set(rows, 21, "StatValue1", 8888));
        // Nos downloads, só resta um 7z com os dois.
        foreach (var zip in Directory.GetFiles(_root.Combine("mods"))) File.Delete(zip);
        var files = Directory.GetFiles(_root.Combine("soltos"), "*", SearchOption.AllDirectories).Select(f => (Path.GetRelativePath(_root.Combine("soltos"), f).Replace('\\', '/'), File.ReadAllBytes(f))).ToArray();
        var pack = Archives.Write(_root.Combine("mods", "Pacote-12-1-0-1755820800.7z"), "7z", files);
        var mod = await workspace.FindModAsync(Path.Combine(pack, "ModB_P"), Cancellation);
        var built = await workspace.BuildEditAsync(await workspace.PlanEditAsync(mod, new EditRequest(), Cancellation), "DoPacote_P", cancellation: Cancellation);
        Assert.Equal(("ModB_P/ModB_P", "Pacote-12-1-0-1755820800.7z"), (built.Manifest.Inputs[0].Mod, built.Manifest.Inputs[0].Archive));

        var rebase = await workspace.PlanRebaseAsync("DoPacote_P", cancellation: Cancellation);

        Assert.Equal(mod.Fingerprint, rebase.Edit!.Mod.Fingerprint);
        Assert.Equal("8888", Assert.Single(rebase.Edit.Accepted).Value!.ToDisplay());
    }

    [Fact]
    public async Task Mod_que_sumiu_e_citado_pelo_nome()
    {
        var (workspace, _) = await SimulateUpdateAsync(hasSnapshot: false);
        var mod = await AddModAsync(workspace, "ModSumido_P", fromOldVersion: false, rows => Set(rows, 20, "StatValue1", 9999));
        await workspace.BuildEditAsync(await workspace.PlanEditAsync(mod, new EditRequest(), Cancellation), "Orfao_P", cancellation: Cancellation);

        Assert.Contains("Não achei ModSumido_P", (await Assert.ThrowsAsync<WorkspaceException>(() => workspace.PlanRebaseAsync("Orfao_P", cancellation: Cancellation))).Message);
    }

    /// <summary>Um workspace próprio, com o índice do jogo copiado do que os outros testes já montaram.</summary>
    private async Task<(SbWorkspace Workspace, GameBuild Old)> SimulateUpdateAsync(bool hasSnapshot)
    {
        var shared = await fixture.OpenWorkspaceAsync();
        await shared.References.EnsureAsync(Cancellation);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        Directory.CreateDirectory(_root.Combine("cache"));
        foreach (var file in Directory.GetFiles(shared.CacheDirectory, "cache.db*")) File.Copy(file, Path.Combine(_root.Combine("cache"), Path.GetFileName(file)));

        var old = new GameBuild(new string('0', 60) + "0f17", shared.Build.CompiledAt.AddDays(-60));
        if (hasSnapshot)
        {
            var store = new SnapshotStore(Path.Combine(_root.Combine("cache"), "builds"));
            store.Register(old);
            await SaveOldTableAsync(Path.Combine(store.DirectoryOf(old), "legacy", "SB", "Content", "Local", "Data", "CharacterLevelTable.uasset"));
        }
        // Os mods ficam na pasta de downloads do workspace, que é onde o rebase os procura se não estiverem instalados.
        var workspace = await SbWorkspace.OpenAsync(new WorkspaceOptions { Game = fixture.GameRoot, Tools = Path.Combine(fixture.RepositoryRoot, "tools"), Cache = _root.Combine("cache"), Output = _root.Combine("saida"), Downloads = _root.Combine("mods"), Nexus = false }, cancellation: Cancellation);
        return (workspace, old);
    }

    private async Task SaveOldTableAsync(string path)
    {
        var asset = fixture.Loader.Load(await fixture.RequireVanillaAsync(LevelTable)).Asset;
        var rows = ((DataTableExport)asset.Exports[0]).Table.Data;
        Set(rows, 10, "StatValue1", 111);
        Set(rows, 11, "StatValue2", 222);
        rows.RemoveAt(rows.Count - 1);
        fixture.Loader.Save(asset, path);
    }

    private async Task<ModPackage> AddModAsync(SbWorkspace workspace, string name, bool fromOldVersion, Action<List<StructPropertyData>> change)
    {
        var source = _root.Combine("antiga", "CharacterLevelTable.uasset");
        if (fromOldVersion) await SaveOldTableAsync(source);
        var asset = fixture.Loader.Load(fromOldVersion ? source : await fixture.RequireVanillaAsync(LevelTable)).Asset;
        change(((DataTableExport)asset.Exports[0]).Table.Data);
        fixture.Loader.Save(asset, _root.Combine(name, "SB", "Content", "Local", "Data", "CharacterLevelTable.uasset"));
        using var staged = await fixture.Packager.StageAsync(_root.Combine(name), name, cancellation: Cancellation);
        staged.Publish(_root.Combine("soltos", name));
        Directory.CreateDirectory(_root.Combine("mods"));
        System.IO.Compression.ZipFile.CreateFromDirectory(_root.Combine("soltos", name), _root.Combine("mods", name + ".zip"));
        var mod = await workspace.FindModAsync(_root.Combine("mods", name + ".zip"), Cancellation);
        // No teste do mod que some, o zip não pode ser achado depois.
        if (name == "ModSumido_P") File.Move(_root.Combine("mods", name + ".zip"), _root.Combine("sumiu.zip"));
        return mod;
    }

    private static void Set(List<StructPropertyData> rows, int row, string column, int value) => ((IntPropertyData)rows[row][column]).Value = value;

    private static async Task<IReadOnlyList<Change>> ChangesOfAsync(SbWorkspace workspace, BuiltPackage built) =>
        [.. (await workspace.Differ.DiffAsync(await workspace.FindModAsync(built.Directory, Cancellation), cancellation: Cancellation)).Changes];
}

using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Edit;
using SbModKit.Tests.Support;
using SbModKit.Workspace;

namespace SbModKit.Tests.Workspace;

/// <summary>Critérios de aceite da F4 que não dependem do jogo aberto, com os mods reais.</summary>
[Collection(GameCollection.Name)]
[Trait("Categoria", "Integração")]
public class EditTests(GameFixture fixture)
{
    private const string AllInOne = "Modified Execution Damage/Eve-All-in-One-Mod_P";
    private const string Uncapped = "Uncapped Weapon Scaling/uncapped_weapon_scaling_P";
    private const string Intro = "Fast-Intro/Fast-Intro_P";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task All_in_One_sem_a_troca_de_traje_e_com_o_dano_de_execucao()
    {
        var mod = await fixture.RequireModAsync(AllInOne);
        var original = DiskMods.Snapshot(mod.Folder);
        var workspace = await fixture.OpenWorkspaceAsync();

        var plan = await workspace.PlanEditAsync(mod, new EditRequest { Off = ["Troca de traje quando o escudo quebra"] }, Cancellation);
        var suit = plan.Groups.Single(g => g.Title == "Troca de traje quando o escudo quebra").Changes;
        Assert.Equal(suit, plan.Off);
        Assert.Contains(plan.Warnings, w => w.Contains("provável tabela velha"));

        var built = await workspace.BuildEditAsync(plan, "TesteSemTraje", cancellation: Cancellation);
        // O pacote pronto é lido do zero, como se fosse um mod qualquer.
        var changes = await ChangesOfAsync(workspace, built);

        Assert.Equal("TesteSemTraje_P", built.Manifest.Package);
        Assert.DoesNotContain(changes, c => suit.Any(s => s.Path.Equals(c.Path) || s.Path.Contains(c.Path)));
        Assert.DoesNotContain(changes, c => c.Path.Row == "BlockShieldRegenWhenShieldZero_PC");
        var executions = plan.Groups.Single(g => g.Title == "Dano das execuções").Changes;
        Assert.All(executions, e => Assert.Contains(changes, e.HasSameEffect));
        Assert.Equal(plan.Diff.Changes.Count() - suit.Count, changes.Count);
        // Nada do que ficou cita uma linha que só o grupo desligado criava.
        var gone = suit.Where(c => c.Kind == ChangeKind.Added && c.Path.Field.IsEmpty).Select(c => new RowId("EffectTable", c.Path.Row!)).ToHashSet();
        Assert.Equal(9, gone.Count);
        Assert.DoesNotContain(changes.SelectMany(c => workspace.Knowledge.References.In(GamePath.ShortName(c.Path.Asset), c.Path.Field, c.Value)).SelectMany(r => r.Targets), gone.Contains);
        // Editar gera um pacote novo; o mod de que ele veio continua como estava.
        Assert.Equal(original, DiskMods.Snapshot(mod.Folder));
    }

    [Fact]
    public async Task Valores_trocados_vao_para_o_pacote_e_o_manifesto_registra_tudo()
    {
        var mod = await fixture.RequireModAsync(Uncapped);
        var workspace = await fixture.OpenWorkspaceAsync();
        var mine = (await workspace.Differ.DiffAsync(mod, cancellation: Cancellation)).Changes.First(c => c.Path.Field.ToString() == "StatValue1");

        var plan = await workspace.PlanEditAsync(
            mod,
            // Pelo código da mudança, pelo valor do jogo (que a desfaz) e numa tabela em que o mod não mexe.
            new EditRequest { Set = [$"{mine.Id}=999", $"CharacterLevelTable/{mine.Path.Row}/StatValue2=610", "SoundEquipmentSetTable/BS_Nier_01/SoundEventAlias=Teste"] },
            Cancellation);
        var built = await workspace.BuildEditAsync(plan, "TesteValores_P", cancellation: Cancellation);
        var changes = await ChangesOfAsync(workspace, built);

        Assert.Equal("999", changes.Single(c => c.Path.Equals(mine.Path)).Value!.ToDisplay());
        Assert.DoesNotContain(changes, c => c.Path.Row == mine.Path.Row && c.Path.Field.ToString() == "StatValue2");
        Assert.Equal("Teste", changes.Single(c => c.Path.Asset.EndsWith("SoundEquipmentSetTable", StringComparison.Ordinal)).Value!.ToDisplay());

        var manifest = BuildManifest.Load(Path.Combine(built.Directory, BuildManifest.FileName));
        Assert.Equal(workspace.Build.Id, manifest.Game.Id);
        Assert.Equal(mod.Files.Count, Assert.Single(manifest.Inputs).Files.Count);
        Assert.Equal(["999", "610", "Teste"], manifest.Decisions.Select(d => d.Value));
        Assert.All(manifest.Decisions, d => Assert.Equal(DecisionKind.Custom, d.Kind));
        foreach (var output in manifest.Outputs) Assert.Equal(output.Sha256, await FileHasher.Instance.Sha256Async(Path.Combine(built.Directory, output.Name), Cancellation));
    }

    [Fact]
    public async Task Nome_de_outro_pacote_e_recusado_sem_pedir_para_substituir()
    {
        var mod = await fixture.RequireModAsync(Uncapped);
        var workspace = await fixture.OpenWorkspaceAsync();
        var row = (await workspace.Differ.DiffAsync(mod, cancellation: Cancellation)).Changes.First().Path.Row;
        var plan = await workspace.PlanEditAsync(mod, new EditRequest { Set = [$"CharacterLevelTable/{row}/StatValue1=2"] }, Cancellation);
        // Um merge de outros mods já tem este nome na pasta de saída.
        var folder = Directory.CreateDirectory(Path.Combine(workspace.OutputDirectory, "TesteNomeOcupado_P")).FullName;
        new BuildManifest
        {
            Package = "TesteNomeOcupado_P", Kind = PackageKind.Merge, CreatedAt = DateTimeOffset.UtcNow, Game = workspace.Build, Rules = "1", Tools = new Dictionary<string, string>(),
            Inputs = [new ManifestInput("Outro/Outro_P", "x", null, []), new ManifestInput("Mais/Mais_P", "y", null, [])], Decisions = [], Assets = [], Outputs = [],
        }.Save(Path.Combine(folder, BuildManifest.FileName));

        Assert.Contains("que junta Outro_P, Mais_P", (await Assert.ThrowsAsync<WorkspaceException>(() => workspace.BuildEditAsync(plan, "TesteNomeOcupado", cancellation: Cancellation))).Message);
        var built = await workspace.BuildEditAsync(plan, "TesteNomeOcupado", replace: true, Cancellation);

        Assert.Equal(PackageKind.Edit, built.Manifest.Kind);
        Assert.Equal(mod.Id, Assert.Single(built.Manifest.Inputs).Mod);
    }

    [Fact]
    public async Task O_mesmo_pedido_gera_sempre_os_mesmos_bytes()
    {
        var mod = await fixture.RequireModAsync(Uncapped);
        var workspace = await fixture.OpenWorkspaceAsync();
        var row = (await workspace.Differ.DiffAsync(mod, cancellation: Cancellation)).Changes.First().Path.Row;

        async Task<IEnumerable<string>> BuildAsync() =>
            (await workspace.BuildEditAsync(await workspace.PlanEditAsync(mod, new EditRequest { Set = [$"CharacterLevelTable/{row}/StatValue1=1"] }, Cancellation), "TesteRepete_P", cancellation: Cancellation)).Manifest.Outputs.Select(o => o.Sha256);

        Assert.Equal(await BuildAsync(), await BuildAsync());
    }

    [Fact]
    public async Task Mod_de_arquivos_inteiros_pode_perder_um_deles()
    {
        var mod = await fixture.RequireModAsync(Intro);
        var workspace = await fixture.OpenWorkspaceAsync();
        var changes = (await workspace.Differ.DiffAsync(mod, cancellation: Cancellation)).Changes.ToList();
        var ini = changes.Single(c => c.Path.Asset.EndsWith(".ini", StringComparison.Ordinal));
        var widget = changes.Single(c => c != ini);

        var onlyWidget = await BuildWithoutAsync(ini);
        Assert.Equal([".pak", ".ucas", ".utoc"], onlyWidget.Files.Select(Path.GetExtension).Order());
        Assert.Equal([widget.Path.Asset], (await workspace.FindModAsync(onlyWidget.Directory, Cancellation)).Assets.Select(a => a.GamePath));

        // Com só o ini, o pacote é um .pak comum; o container da versão anterior não pode sobrar na pasta.
        var onlyIni = await BuildWithoutAsync(widget);
        Assert.Equal([".pak"], onlyIni.Files.Select(Path.GetExtension));
        var package = await workspace.FindModAsync(onlyIni.Directory, Cancellation);
        Assert.Equal(ModKind.LegacyPak, package.Kind);
        Assert.Equal([ini.Path.Asset], package.Assets.Select(a => a.GamePath));

        async Task<BuiltPackage> BuildWithoutAsync(Change off) =>
            await workspace.BuildEditAsync(await workspace.PlanEditAsync(mod, new EditRequest { Off = [off.Id] }, Cancellation), "TesteIntro_P", cancellation: Cancellation);
    }

    [Fact]
    public async Task Pedido_sem_sentido_e_recusado_com_explicacao()
    {
        var mod = await fixture.RequireModAsync(Uncapped);
        var workspace = await fixture.OpenWorkspaceAsync();

        async Task<string> ErrorAsync(params string[] set) =>
            (await Assert.ThrowsAsync<EditException>(() => workspace.PlanEditAsync(mod, new EditRequest { Set = set }, Cancellation))).Message;

        Assert.Contains("não tem a tabela", await ErrorAsync("TabelaInventada/X/Y=1"));
        Assert.Contains("não tem a linha", await ErrorAsync("CharacterLevelTable/LinhaInventada/StatValue1=1"));
        Assert.Contains("não tem a coluna \"StatValue\". Parecidas: StatValue1", await ErrorAsync("CharacterLevelTable/BaseGrowth_Weapon_16/StatValue=1"));
        Assert.Contains("falta o valor", await ErrorAsync("CharacterLevelTable/BaseGrowth_Weapon_16/StatValue1"));
        var nothing = await workspace.PlanEditAsync(mod, new EditRequest { Off = ["1"] }, Cancellation);
        Assert.Contains("Não sobrou nenhuma mudança", (await Assert.ThrowsAsync<EditException>(() => workspace.BuildEditAsync(nothing, cancellation: Cancellation))).Message);
    }

    private static async Task<IReadOnlyList<Change>> ChangesOfAsync(SbWorkspace workspace, BuiltPackage built) =>
        [.. (await workspace.Differ.DiffAsync(await workspace.FindModAsync(built.Directory, Cancellation), cancellation: Cancellation)).Changes];
}

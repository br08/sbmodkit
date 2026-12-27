using SbModKit.Core.Domain;
using SbModKit.Edit;
using SbModKit.Install;
using SbModKit.Merge;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;
using SbModKit.Workspace;

namespace SbModKit.Tests.Workspace;

/// <summary>Critérios de aceite da F5 que não dependem do jogo aberto, com os mods reais.</summary>
[Collection(GameCollection.Name)]
[Trait("Categoria", "Integração")]
public class MergeTests(GameFixture fixture)
{
    private const string SlowMotion = "Better Gunplay - Remove only the slow motion effect/RemoveSlowMotion_P";
    private const string DeadEnemy = "Smooth Combat - No Slow Motion/DeadEnemy_NoSlowMo_P";
    private const string Intro = "Fast-Intro/Fast-Intro_P";
    private const string Uncapped = "Uncapped Weapon Scaling/uncapped_weapon_scaling_P";

    private static readonly IReadOnlyDictionary<string, Choice> NoChoices = new Dictionary<string, Choice>();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Dois_mods_da_CharacterDeadTable_se_juntam_sem_nenhum_conflito()
    {
        var workspace = await fixture.OpenWorkspaceAsync();
        ModPackage[] mods = [await fixture.RequireModAsync(SlowMotion), await fixture.RequireModAsync(DeadEnemy)];

        var plan = await workspace.PlanMergeAsync(new MergeRequest { Mods = mods }, Cancellation);
        Assert.Empty(plan.Outcome.Conflicts);
        Assert.Equal((1088, 69), (plan.Outcome.Automatic, plan.Outcome.Identical));

        var built = await workspace.BuildMergeAsync(await workspace.FinishMergeAsync(plan, NoChoices, Cancellation), "TesteMerge_P", cancellation: Cancellation);
        var result = (await workspace.Differ.DiffAsync(await workspace.FindModAsync(built.Directory, Cancellation), cancellation: Cancellation)).Changes.ToList();

        // Tudo o que cada mod faz está no pacote, e nada além disso.
        Assert.All(plan.Diffs.SelectMany(d => d.Changes), c => Assert.Contains(result, c.HasSameEffect));
        Assert.Equal(plan.Outcome.Accepted.Count, result.Count);
        Assert.Equal(PackageKind.Merge, built.Manifest.Kind);
        Assert.Equal(mods.Select(m => m.Id), built.Manifest.Inputs.Select(i => i.Mod));
        Assert.Equal(mods.Select(m => m.Id).Order(), Assert.Single(built.Manifest.Assets).Mods.Order());
    }

    /// <summary>Até o usuário confirmar a instalação, a pasta de saída fica como estava; descartar o pacote não deixa nada.</summary>
    [Fact]
    public async Task Preparar_um_merge_nao_grava_nada_na_pasta_de_saida()
    {
        var workspace = await fixture.OpenWorkspaceAsync();
        ModPackage[] mods = [await fixture.RequireModAsync(SlowMotion), await fixture.RequireModAsync(DeadEnemy)];
        var merge = await workspace.FinishMergeAsync(await workspace.PlanMergeAsync(new MergeRequest { Mods = mods }, Cancellation), NoChoices, Cancellation);
        var destination = Path.Combine(workspace.OutputDirectory, "TestePreparado_P");
        Assert.False(Directory.Exists(destination));

        string prepared;
        using (var pending = await workspace.PrepareMergeAsync(merge, "TestePreparado", cancellation: Cancellation))
        {
            prepared = pending.Built.Directory;
            Assert.Equal(destination, pending.Destination);
            Assert.All(pending.Manifest.Outputs, o => Assert.True(File.Exists(Path.Combine(prepared, o.Name))));
            var plan = (await workspace.PlanInstallAsync(pending, [], cancellation: Cancellation)).Plan;
            // O plano, e o registro da instalação, já citam o lugar em que o pacote vai ficar.
            Assert.All(plan.Steps.Where(s => s.Kind == StepKind.Copy), s => Assert.Equal(destination, Path.GetDirectoryName(s.Source)));
            Assert.False(Directory.Exists(destination));
        }

        Assert.False(Directory.Exists(prepared));
        Assert.False(Directory.Exists(destination));
    }

    /// <summary>
    /// Instalar um merge manda os mods dele para ~mods_disabled; gerá-lo de novo sem comparar outra vez, com outra escolha,
    /// tem de achá-los lá. Aqui, o mod comparado é uma cópia que some, e o instalado é achado pelo conteúdo.
    /// </summary>
    [Fact]
    public async Task Gera_de_novo_com_os_mods_que_mudaram_de_lugar_depois_de_comparados()
    {
        fixture.RequireInstalled(DeadEnemy);
        var workspace = await fixture.OpenWorkspaceAsync();
        using var folder = new TempDirectory(fixture.WorkDirectory, "mudou-de-lugar");
        var installed = await fixture.RequireModAsync(DeadEnemy);
        var copy = await workspace.FindModAsync(CopyTo(installed, folder.Combine("antes")), Cancellation);
        Assert.Equal(installed.Fingerprint, copy.Fingerprint);
        var other = await fixture.RequireModAsync(SlowMotion);
        var merge = await workspace.FinishMergeAsync(await workspace.PlanMergeAsync(new MergeRequest { Mods = [copy, other] }, Cancellation), NoChoices, Cancellation);
        var before = await workspace.BuildMergeAsync(merge, "TesteMudou_P", cancellation: Cancellation);
        Directory.Delete(folder.Combine("antes"), recursive: true);

        var after = await workspace.BuildMergeAsync(merge, "TesteMudou_P", cancellation: Cancellation);

        Assert.Equal(before.Manifest.Outputs, after.Manifest.Outputs);
        Assert.Equal(before.Manifest.Inputs.Select(i => i.Mod), after.Manifest.Inputs.Select(i => i.Mod));
        Assert.Equal(before.Manifest.Inputs.SelectMany(i => i.Files), after.Manifest.Inputs.SelectMany(i => i.Files));
    }

    [Fact]
    public async Task Com_um_mod_que_sumiu_o_pacote_que_ja_existe_fica_inteiro()
    {
        var workspace = await fixture.OpenWorkspaceAsync();
        using var folder = new TempDirectory(fixture.WorkDirectory, "sumiu");
        var mod = await fixture.RequireModAsync(Uncapped);
        // Uma variante que não está instalada: sem os arquivos dela, não há onde achá-la.
        var change = (await workspace.Differ.DiffAsync(mod, cancellation: Cancellation)).Changes.First();
        var built = await workspace.BuildEditAsync(await workspace.PlanEditAsync(mod, new EditRequest { Set = [$"{change.Id}=778"] }, Cancellation), "TesteSumiu_P", cancellation: Cancellation);
        var variant = await workspace.FindModAsync(CopyTo(await workspace.FindModAsync(built.Directory, Cancellation), folder.Combine("variante")), Cancellation);
        var edit = await workspace.PlanEditAsync(variant, new EditRequest(), Cancellation);
        var package = await workspace.BuildEditAsync(edit, "TesteSumiuEdit_P", cancellation: Cancellation);
        var files = Directory.GetFiles(package.Directory).ToDictionary(f => f, File.ReadAllBytes);
        Directory.Delete(folder.Combine("variante"), recursive: true);

        var error = await Assert.ThrowsAsync<WorkspaceException>(() => workspace.BuildEditAsync(edit, "TesteSumiuEdit_P", cancellation: Cancellation));

        Assert.Contains("não está mais onde estava", error.Message);
        Assert.Equal(files.Keys.Order(), Directory.GetFiles(package.Directory).Order());
        Assert.All(files, f => Assert.Equal(f.Value, File.ReadAllBytes(f.Key)));
    }

    /// <returns>O .utoc da cópia.</returns>
    private static string CopyTo(ModPackage mod, string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (var file in mod.Files) File.Copy(file, Path.Combine(folder, Path.GetFileName(file)));
        return Path.Combine(folder, Path.GetFileName(mod.Utoc!));
    }

    [Fact]
    public async Task O_que_so_um_mod_traz_passa_inteiro_para_o_pacote()
    {
        var workspace = await fixture.OpenWorkspaceAsync();
        ModPackage[] mods = [await fixture.RequireModAsync(Uncapped), await fixture.RequireModAsync(Intro)];

        var plan = await workspace.PlanMergeAsync(new MergeRequest { Mods = mods }, Cancellation);
        var built = await workspace.BuildMergeAsync(await workspace.FinishMergeAsync(plan, NoChoices, Cancellation), "TestePassagem_P", cancellation: Cancellation);

        var package = await workspace.FindModAsync(built.Directory, Cancellation);
        Assert.Equal(mods.SelectMany(m => m.Assets).Select(a => a.GamePath).Order(), package.Assets.Select(a => a.GamePath).Order());
        Assert.Equal([AssetOrigin.Patched, AssetOrigin.Copied, AssetOrigin.LooseFile], built.Manifest.Assets.Select(a => a.Origin));
    }

    [Fact]
    public async Task Conflito_e_decidido_por_arquivo_por_mod_ou_por_valor()
    {
        var workspace = await fixture.OpenWorkspaceAsync();
        var mod = await fixture.RequireModAsync(Uncapped);
        var changes = (await workspace.Differ.DiffAsync(mod, cancellation: Cancellation)).Changes.Take(3).ToList();
        // Uma variante do mesmo mod, gerada aqui, com três valores diferentes.
        var edit = await workspace.PlanEditAsync(mod, new EditRequest { Set = [.. changes.Select(c => $"{c.Id}=777")] }, Cancellation);
        var variant = await workspace.FindModAsync((await workspace.BuildEditAsync(edit, "TesteVariante_P", cancellation: Cancellation)).Directory, Cancellation);

        var plan = await workspace.PlanMergeAsync(new MergeRequest { Mods = [mod, variant] }, Cancellation);
        Assert.Equal(changes.Select(c => c.Id).Order(), plan.Outcome.Conflicts.Select(c => c.Id).Order());
        Assert.Contains("Falta decidir", (await Assert.ThrowsAsync<EditException>(() => workspace.FinishMergeAsync(plan, NoChoices, Cancellation))).Message);

        var choices = new Dictionary<string, Choice> { [changes[0].Id] = Choice.Of(variant.Id), [changes[1].Id] = Choice.Vanilla, [changes[2].Id] = Choice.Typed("555") };
        var built = await workspace.BuildMergeAsync(await workspace.FinishMergeAsync(plan, choices, Cancellation), "TesteConflito_P", cancellation: Cancellation);
        var result = (await workspace.Differ.DiffAsync(await workspace.FindModAsync(built.Directory, Cancellation), cancellation: Cancellation)).Changes.ToDictionary(c => c.Id);

        Assert.Equal("777", result[changes[0].Id].Value!.ToDisplay());
        Assert.DoesNotContain(changes[1].Id, result.Keys);
        Assert.Equal("555", result[changes[2].Id].Value!.ToDisplay());
        Assert.Equal([DecisionKind.Mod, DecisionKind.Vanilla, DecisionKind.Custom], changes.Select(c => built.Manifest.Decisions.Single(d => d.Path.Id == c.Id).Kind));
    }

    [Fact]
    public async Task Relatorio_de_conflitos_separa_o_que_se_junta_do_que_nao()
    {
        var workspace = await fixture.OpenWorkspaceAsync();
        ModPackage[] mods = [await fixture.RequireModAsync(SlowMotion), await fixture.RequireModAsync(DeadEnemy), await fixture.RequireModAsync(Uncapped)];

        var shared = Assert.Single((await workspace.FindConflictsAsync(mods, Cancellation)).Assets);

        Assert.Equal("/Game/Local/Data/CharacterDeadTable", shared.GamePath);
        Assert.Equal(2, shared.Mods.Count);
        Assert.Empty(shared.Outcome.Conflicts);
    }

    [Fact]
    public async Task Arquivos_em_comum_incluem_LogicMods_comparados_pelo_conteudo()
    {
        var workspace = await fixture.OpenWorkspaceAsync();
        var inventory = await workspace.ScanAsync(cancellation: Cancellation);
        var herald = inventory.Mods.FirstOrDefault(m => m is { Name: "Herald_of_Goddess_P", Enabled: true });
        var sprint = inventory.Mods.FirstOrDefault(m => m is { Id: "LogicMods/Quick Sprint - 2.5 seconds/QuickSprintAnywhere", Enabled: true });
        Assert.SkipWhen(herald is null || sprint is null, "O Herald of Goddess e o Quick Sprint de LogicMods precisam estar instalados.");

        var report = await workspace.FindConflictsAsync(cancellation: Cancellation);

        // A mesma regra da contagem de arquivos em comum na lista de mods.
        Assert.Equal(inventory.Overlaps().Select(o => $"{o.GamePath}: {string.Join(" × ", o.ProvidedBy.Select(m => m.Id))}"), report.Assets.Select(a => $"{a.GamePath}: {string.Join(" × ", a.Mods)}"));
        var pair = report.Assets.Where(a => a.Mods.Contains(sprint.Id)).ToList();
        Assert.Equal(3, pair.Count);
        Assert.All(pair, a => Assert.Equal((ContentMatch?)ContentMatch.Identical, a.Content));

        // Sem o hash do container, os bytes extraídos dizem o mesmo.
        static ModPackage WithoutHashes(ModPackage mod) => mod with { Assets = [.. mod.Assets.Select(a => a with { ContentHash = null })] };
        var extracted = await workspace.FindConflictsAsync([WithoutHashes(herald), WithoutHashes(sprint)], Cancellation);
        Assert.Equal(pair.Select(a => a.GamePath), extracted.Assets.Select(a => a.GamePath));
        Assert.All(extracted.Assets, a => Assert.Equal((ContentMatch?)ContentMatch.Identical, a.Content));
    }

    [Fact]
    public async Task Mudancas_suspeitas_de_um_mod_podem_ser_ignoradas()
    {
        var workspace = await fixture.OpenWorkspaceAsync();
        var music = await fixture.RequireModAsync("NierNanoSuitMusicDisabler/NierNanoSuitMusicDisabler_P");
        var request = new MergeRequest { Mods = [music, await fixture.RequireModAsync(Uncapped)], IgnoreSuspect = [music.Id] };

        var plan = await workspace.PlanMergeAsync(request, Cancellation);
        var merge = await workspace.FinishMergeAsync(plan, NoChoices, Cancellation);

        // O jogo ganhou a linha BS_18 depois que o mod foi feito.
        Assert.Equal("BS_18", Assert.Single(plan.Ignored).Change.Path.Row);
        Assert.DoesNotContain(merge.Accepted, a => a.Change.Kind == ChangeKind.Removed);
        Assert.Equal(DecisionKind.Stale, Assert.Single(merge.Decisions).Kind);
    }
}

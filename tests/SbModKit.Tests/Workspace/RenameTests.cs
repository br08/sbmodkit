using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Merge;
using SbModKit.Tests.Interface;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;
using SbModKit.Workspace;

namespace SbModKit.Tests.Workspace;

/// <summary>Dar nome a um mod instalado e a um pacote gerado, com o jogo de verdade. Nada é escrito na pasta dele.</summary>
[Collection(GameCollection.Name)]
[Trait("Categoria", "Integração")]
public sealed class RenameTests(GameFixture fixture) : IDisposable
{
    private readonly TempDirectory _root = new(Path.GetTempPath(), "sbmodkit-renomear");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose() => _root.Dispose();

    [Fact]
    public async Task O_nome_dado_aparece_na_hora_continua_na_proxima_leitura_e_pode_ser_tirado()
    {
        fixture.RequireGame();
        var workspace = await OpenAsync();
        var before = (await workspace.ScanAsync(cancellation: Cancellation)).Mods;
        var mod = before.First(m => m.IsMergeable && m.Enabled);

        Assert.Equal("Meu mod preferido", workspace.Rename(mod.Name, "  Meu mod   preferido "));

        var now = (await workspace.ScanAsync(cancellation: Cancellation)).Mods;
        Assert.Equal("Meu mod preferido", now.First(m => m.Id == mod.Id).Label);
        Assert.Equal("Meu mod preferido", workspace.Names.Of(mod.Id));
        Assert.Equal(before.Select(m => (m.Id, m.Name, m.Fingerprint)), now.Select(m => (m.Id, m.Name, m.Fingerprint)));
        Assert.Equal(before.Where(m => m.Name != mod.Name).Select(m => m.Title), now.Where(m => m.Name != mod.Name).Select(m => m.Title));
        Assert.Equal(mod.Name, await workspace.FindFileToRenameAsync("mod preferido", Cancellation));

        // Outra execução lê o que ficou guardado.
        var other = await OpenAsync();
        Assert.Equal("Meu mod preferido", (await other.ScanAsync(cancellation: Cancellation)).Mods.First(m => m.Id == mod.Id).Title);
        Assert.Equal(mod.Title, other.Rename(mod.Name, null));
        Assert.Equal(mod.Label, (await other.ScanAsync(refresh: true, Cancellation)).Mods.First(m => m.Id == mod.Id).Label);

        // Escolher o nome que ele já teria é o mesmo que não dar nenhum.
        other.Rename(mod.Name, mod.Title);
        Assert.Null((await other.ScanAsync(cancellation: Cancellation)).Mods.First(m => m.Id == mod.Id).CustomName);
    }

    [Fact]
    public async Task Um_pacote_que_ainda_nao_foi_instalado_tambem_pode_ter_nome()
    {
        fixture.RequireGame();
        var folder = Directory.CreateDirectory(_root.Combine("saida", "Zz_Pacote_de_teste_P")).FullName;
        Samples.Manifest("Zz_Pacote_de_teste_P", PackageKind.Merge, Samples.Build, "A_P", "B_P").Save(Path.Combine(folder, BuildManifest.FileName));
        var workspace = await OpenAsync();

        Assert.Equal("Zz_Pacote_de_teste_P", await workspace.FindFileToRenameAsync("zz_pacote_de_teste_p", Cancellation));
        workspace.Rename("Zz_Pacote_de_teste_P", "Combate do meu jeito");

        Assert.Equal("Combate do meu jeito", workspace.Names.OfPackage("Zz_Pacote_de_teste_P"));
        Assert.Equal("Zz_Pacote_de_teste_P", await workspace.FindFileToRenameAsync("combate do meu jeito", Cancellation));
        Assert.Equal("Zz_Pacote_de_teste_P", Assert.Single(workspace.FindPackages(), p => !p.IsInstalled).Manifest.Package);
        await Assert.ThrowsAsync<WorkspaceException>(() => workspace.FindFileToRenameAsync("não existe nenhum assim", Cancellation));
    }

    /// <summary>O final _P é só dos arquivos, que precisam dele. O pacote aparece com o nome digitado, até o usuário dar outro.</summary>
    [Fact]
    public async Task Um_merge_aparece_com_o_nome_digitado_e_os_arquivos_levam_o_final()
    {
        const string file = "Zz Combate do meu jeito_P", title = "Zz Combate do meu jeito";
        ModPackage[] mods =
        [
            await fixture.RequireModAsync("Better Gunplay - Remove only the slow motion effect/RemoveSlowMotion_P"),
            await fixture.RequireModAsync("Smooth Combat - No Slow Motion/DeadEnemy_NoSlowMo_P"),
        ];
        var workspace = await OpenAsync();
        var merge = await workspace.FinishMergeAsync(await workspace.PlanMergeAsync(new MergeRequest { Mods = mods }, Cancellation), new Dictionary<string, Choice>(), Cancellation);

        // Antes de instalar, a pasta do plano já é a do nome digitado, e nada fica guardado.
        using (var pending = await workspace.PrepareMergeAsync(merge, title, cancellation: Cancellation))
        {
            var preview = await workspace.PlanInstallAsync(pending, [], cancellation: Cancellation);
            Assert.Equal((file, title), (preview.Manifest.Package, preview.NewName));
            Assert.All(preview.Plan.Steps.Where(s => s.Kind == StepKind.Copy), s => Assert.Equal(Path.Combine(workspace.Game.Mods, title), Path.GetDirectoryName(s.Target)));
        }
        Assert.Equal(file, workspace.Names.OfPackage(file));

        var built = await workspace.BuildMergeAsync(merge, title, cancellation: Cancellation);
        Assert.All(built.Files, f => Assert.Equal(file, Path.GetFileNameWithoutExtension(f)));
        Assert.Equal(title, workspace.Names.OfPackage(file));

        // O nome que o usuário deu depois continua valendo quando o pacote é gerado de novo, também em outra execução.
        workspace.Rename(file, "Outro nome");
        var other = await OpenAsync();
        await other.BuildMergeAsync(merge, title, cancellation: Cancellation);
        Assert.Equal("Outro nome", other.Names.OfPackage(file));

        // Quem digita o final quer o nome dos arquivos.
        await other.BuildMergeAsync(merge, "Zz_Com_final_P", cancellation: Cancellation);
        Assert.Null(other.Names.GivenTo("Zz_Com_final_P"));
    }

    [Fact]
    public async Task Um_arquivo_de_nomes_estragado_avisa_e_nao_impede_de_ler_os_mods()
    {
        fixture.RequireGame();
        await File.WriteAllTextAsync(_root.Combine("nomes.json"), "{", Cancellation);
        var notices = new List<string>();
        var workspace = await OpenAsync(notices.Add);

        Assert.NotEmpty((await workspace.ScanAsync(cancellation: Cancellation)).Mods);
        Assert.Contains(notices, n => n.Contains("não é um JSON válido", StringComparison.Ordinal));
        Assert.Throws<WorkspaceException>(() => workspace.Rename("A_P", "Outro"));
        Assert.Equal("{", await File.ReadAllTextAsync(_root.Combine("nomes.json"), Cancellation));
    }

    private Task<SbWorkspace> OpenAsync(Action<string>? notify = null) => SbWorkspace.OpenAsync(
        new WorkspaceOptions
        {
            Game = fixture.GameRoot,
            Tools = Path.Combine(fixture.RepositoryRoot, "tools"),
            Cache = Path.Combine(fixture.WorkDirectory, "workspace"),
            Output = _root.Combine("saida"),
            Nexus = false,
            NamesFile = _root.Combine("nomes.json"),
        },
        notify,
        Cancellation);
}

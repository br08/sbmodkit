using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;

namespace SbModKit.Tests.Workspace;

/// <summary>
/// Os planos de apagar sobre a instalação de verdade: se a cópia que o plano diz que continua é mesmo igual. Só lê: nenhum
/// plano é executado. Vale qualquer mod instalado, ligado ou desligado.
/// </summary>
[Collection(GameCollection.Name)]
[Trait("Categoria", "Integração")]
public class RealDeleteTests(GameFixture fixture)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task O_plano_acha_o_mod_no_arquivo_baixado_e_nao_acha_sem_ele()
    {
        fixture.RequireGame();
        var workspace = await fixture.OpenWorkspaceAsync();
        Assert.SkipWhen(workspace.DownloadsDirectory is null, "Não há uma pasta de downloads de mods.");
        var downloads = workspace.DownloadsDirectory;
        // O de arquivo menor, para não extrair centenas de MB.
        var mod = (await workspace.ScanAsync(cancellation: Cancellation)).Mods
            .Where(m => m is { CanDelete: true, IsMergeable: true, Utoc: not null, Archive: not null } && File.Exists(Path.Combine(downloads, m.Archive.FileName)))
            .MinBy(m => new FileInfo(Path.Combine(downloads, m.Archive!.FileName)).Length);
        Assert.SkipWhen(mod is null, "Nenhum mod instalado veio de um arquivo que ainda está nos downloads.");
        var file = Path.Combine(downloads, mod.Archive!.FileName);
        var before = Files(mod);

        var preview = await workspace.Deleter.PlanAsync(mod, cancellation: Cancellation);

        Assert.Equal((file, false), (preview.Plan.Copy, preview.Plan.IsLost));
        Assert.NotNull(await workspace.FindInArchiveAsync(file, mod.Fingerprint, Cancellation));
        using var empty = new TempDirectory(fixture.WorkDirectory, "downloads");
        try
        {
            workspace.ChangeDownloadsDirectory(empty.Path);
            Assert.True((await workspace.Deleter.PlanAsync(mod, cancellation: Cancellation)).Plan.IsLost);
        }
        finally
        {
            workspace.ChangeDownloadsDirectory(downloads);
        }
        Assert.Equal(before, Files(mod));
    }

    /// <summary>A pasta do pacote só vale como cópia se cada arquivo é igual ao instalado.</summary>
    [Fact]
    public async Task O_plano_acha_o_pacote_na_pasta_de_saida_so_se_ele_for_igual()
    {
        fixture.RequireGame();
        var workspace = await fixture.OpenWorkspaceAsync();
        var mod = (await workspace.ScanAsync(cancellation: Cancellation)).Mods.Where(m => m is { CanDelete: true, GeneratedAs: not null }).MinBy(m => m.Files.Sum(f => new FileInfo(f).Length));
        Assert.SkipWhen(mod is null, "Nenhum pacote do SBModKit está instalado.");
        var before = Files(mod);
        var folder = Directory.CreateDirectory(Path.Combine(workspace.OutputDirectory, "apagar-" + mod.Name)).FullName;
        try
        {
            foreach (var file in mod.Files) File.Copy(file, Path.Combine(folder, GameLayout.ActiveName(Path.GetFileName(file))), overwrite: true);
            var manifest = new[] { "", GameLayout.DisabledSuffix }.Select(s => Path.Combine(mod.Folder, BuildManifest.FileName + s)).First(File.Exists);
            File.Copy(manifest, Path.Combine(folder, BuildManifest.FileName), overwrite: true);

            Assert.Equal(folder, (await workspace.Deleter.PlanAsync(mod, cancellation: Cancellation)).Plan.Copy);

            File.AppendAllText(Path.Combine(folder, GameLayout.ActiveName(Path.GetFileName(mod.Files[0]))), "x");
            Assert.NotEqual(folder, (await workspace.Deleter.PlanAsync(mod, cancellation: Cancellation)).Plan.Copy);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
        Assert.Equal(before, Files(mod));
    }

    private static List<(string, long, DateTime)> Files(ModPackage mod) =>
        [.. Directory.EnumerateFiles(mod.Folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Select(f => (f, new FileInfo(f).Length, File.GetLastWriteTimeUtc(f)))];
}

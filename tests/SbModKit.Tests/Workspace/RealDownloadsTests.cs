using SbModKit.Core.Domain;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;
using SbModKit.Workspace;

namespace SbModKit.Tests.Workspace;

/// <summary>Aceite da inspeção dos downloads (F9), sobre a pasta de verdade, que só é lida.</summary>
[Collection(GameCollection.Name)]
[Trait("Categoria", "Integração")]
public class RealDownloadsTests(GameFixture fixture)
{
    [Fact]
    public async Task Lista_tudo_o_que_ha_na_pasta_sem_mudar_nada_e_com_um_motivo_para_o_que_nao_leu()
    {
        var workspace = await fixture.OpenWorkspaceAsync();
        Assert.SkipWhen(workspace.DownloadsDirectory is null, "Não há uma pasta de downloads de mods.");
        var folder = new DirectoryInfo(workspace.DownloadsDirectory);
        var before = Snapshot();

        var report = await workspace.ScanDownloadsAsync(cancellation: TestContext.Current.CancellationToken);

        // Cada arquivo e cada pasta aparece uma vez, e só uma.
        Assert.Equal(
            folder.EnumerateFileSystemInfos("*", new EnumerationOptions()).Select(f => f.Name).Order(StringComparer.Ordinal),
            report.Downloads.Select(d => Path.GetFileName(d.Download.File)).Concat(report.Ignored.Select(i => i.TrimEnd('/'))).Order(StringComparer.Ordinal));
        // De cada um se sabe o que há dentro: mods, o que ele é ou por que não deu para ler.
        Assert.All(report.Downloads, d => Assert.True(d.Mods.Count > 0 || d.Download.Note is not null || d.Download.Problem is not null, d.Download.Title));
        // Um mod em pak sem assets seria uma falha silenciosa das ferramentas.
        Assert.Empty(report.Downloads.SelectMany(d => d.Mods).Where(m => m.Mod is { Kind: ModKind.Zen or ModKind.LegacyPak or ModKind.LogicMod, Assets.Count: 0, Detail: null }).Select(m => m.Mod.Id));
        Assert.Equal(before, Snapshot());

        List<(string, long, DateTime)> Snapshot() => [.. folder.EnumerateFileSystemInfos("*", SearchOption.AllDirectories).Select(f => (f.FullName, f is FileInfo file ? file.Length : 0, f.LastWriteTimeUtc)).Order()];
    }

    [Fact]
    public async Task O_que_nao_e_zip_7z_nem_rar_aparece_como_nao_olhado()
    {
        var cancellation = TestContext.Current.CancellationToken;
        var workspace = await fixture.OpenWorkspaceAsync();
        var original = workspace.DownloadsDirectory;
        using var root = new TempDirectory(fixture.WorkDirectory, "downloads");
        Directory.CreateDirectory(root.Combine("Extraído"));
        File.WriteAllText(root.Combine("baixando.zip.crdownload"), "x");
        File.WriteAllText(root.Combine(".oculto"), "x");
        File.SetAttributes(root.Combine(".oculto"), FileAttributes.Hidden);
        Archives.Write(root.Combine("Nota.zip"), "zip", ("leia.txt", [1]));
        try
        {
            workspace.ChangeDownloadsDirectory(root.Path);
            var report = await workspace.ScanDownloadsAsync(cancellation: cancellation);
            Assert.Equal(["baixando.zip.crdownload", "Extraído/"], report.Ignored);
            Assert.Equal("só há um arquivo de texto ou imagem (leia.txt).", Assert.Single(report.Downloads).Download.Note);

            // O usuário pode apagar um download depois de vê-lo na lista.
            var gone = new ModPackage { Id = "Mod_P", Name = "Mod_P", Folder = root.Combine("apagado.7z"), Kind = ModKind.Zen, Files = ["Mod_P.utoc"], Fingerprint = "x", Enabled = false };
            Assert.Contains("não está mais na pasta", (await Assert.ThrowsAsync<WorkspaceException>(() => workspace.OpenAsync(gone, cancellation))).Message);

            workspace.ChangeDownloadsDirectory(root.Combine("não existe"));
            Assert.Contains("não existe", (await Assert.ThrowsAsync<WorkspaceException>(() => workspace.ScanDownloadsAsync(cancellation: cancellation))).Message);
        }
        finally
        {
            if (original is not null) workspace.ChangeDownloadsDirectory(original);
        }
    }

    [Fact]
    public async Task Um_mod_do_inventario_de_downloads_abre_como_os_outros()
    {
        var cancellation = TestContext.Current.CancellationToken;
        var workspace = await fixture.OpenWorkspaceAsync();
        Assert.SkipWhen(workspace.DownloadsDirectory is null, "Não há uma pasta de downloads de mods.");
        var report = await workspace.ScanDownloadsAsync(cancellation: cancellation);
        var mod = report.Downloads.SelectMany(d => d.Mods).Select(m => m.Mod).FirstOrDefault(m => m.Name == "DeadEnemy_NoSlowMo_P");
        Assert.SkipWhen(mod is null, "O Smooth Combat - No Slow Motion não está entre os downloads.");

        var opened = await workspace.OpenAsync(mod, cancellation);

        Assert.Equal((mod.Id, mod.Fingerprint), (opened.Id, opened.Fingerprint));
        Assert.Equal(mod.Assets, opened.Assets);
        Assert.Equal(1156, (await workspace.Differ.DiffAsync(opened, cancellation: cancellation)).Changes.Count());
    }
}

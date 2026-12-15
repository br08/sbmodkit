using SbModKit.App.ViewModels;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Workspace;

namespace SbModKit.Tests.Interface;

public class InstallScreenTests
{
    private static async Task<(ShellViewModel Shell, FakeKit Kit)> OpenAsync()
    {
        var kit = new FakeKit();
        kit.Mods.AddRange([Samples.Mod("A_P", Samples.Effects), Samples.Mod("B_P", Samples.Effects), Samples.Mod("C_P", Samples.Effects)]);
        kit.Leaving.AddRange([kit.Mods[0], kit.Mods[1]]);
        kit.Overlapping.Add(kit.Mods[2]);
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        await shell.StartAsync();
        return (shell, kit);
    }

    [Fact]
    public async Task So_instala_depois_de_dizer_que_o_jogo_esta_fechado_e_confirmar()
    {
        var (shell, kit) = await OpenAsync();
        await shell.InstallAsync("/saida/ZZ_Merged_P", ["2 mudanças ficaram de fora."]);
        var dialog = shell.Dialog!;
        Assert.False(shell.IsFree);
        Assert.Equal(["A_P sai de ~mods e vai para ~mods_disabled", "B_P sai de ~mods e vai para ~mods_disabled", "ZZ_Merged_P entra em ~mods"], dialog.Lines.Select(l => $"{l.Mod} {l.Text}"));
        Assert.Equal("move SB/Content/Paks/~mods/A_P.pak  →  SB/Content/Paks/~mods_disabled/A_P.pak.disabled", dialog.FilesText.Split('\n')[0]);
        Assert.Equal("Ver cada arquivo (7)", dialog.FilesHeader);
        Assert.Equal(["2 mudanças ficaram de fora."], dialog.Notes);
        Assert.False(dialog.ConfirmCommand.CanExecute(null));

        dialog.IsGameClosed = true;
        Assert.True(dialog.ConfirmCommand.CanExecute(null));
        var shown = dialog.Plan;
        await dialog.ConfirmCommand.ExecuteAsync(null);

        Assert.Same(shown, Assert.Single(kit.Installed));
        Assert.Null(shell.Dialog);
        Assert.Contains("ZZ_Merged_P foi instalado", shell.Notice!.Text);
        Assert.True(kit.Scans >= 2);
    }

    [Fact]
    public async Task Agora_nao_fecha_sem_tocar_em_nada()
    {
        var (shell, kit) = await OpenAsync();
        await shell.InstallAsync("/saida/ZZ_Merged_P");

        shell.Dialog!.CancelCommand.Execute(null);

        Assert.Null(shell.Dialog);
        Assert.Empty(kit.Installed);
    }

    [Fact]
    public async Task Marcar_um_mod_que_disputa_arquivos_refaz_o_plano()
    {
        var (shell, kit) = await OpenAsync();
        await shell.InstallAsync("/saida/ZZ_Merged_P");
        var dialog = shell.Dialog!;
        var rival = Assert.Single(dialog.Rivals);
        Assert.Equal("C_P", rival.Name);

        rival.IsLeaving = true;
        await Task.Yield();

        Assert.Equal(["C_P"], kit.InstallPlans[^1].Select(m => m.Id));
        Assert.Contains(dialog.Lines, l => l.Mod == "C_P" && !l.IsEntering);
        Assert.Same(dialog, shell.Dialog);
        Assert.True(rival.IsLeaving);
    }

    [Fact]
    public async Task Desfazer_mostra_o_plano_e_so_executa_ao_confirmar()
    {
        var (shell, kit) = await OpenAsync();
        var plan = Samples.InstallPlan("ZZ_Merged_P", kit.Mods[0]);
        kit.Installations.Add(("/registro.sbmodkit.json", new InstallRecord { Package = "ZZ_Merged_P", StartedAt = DateTimeOffset.Now, FinishedAt = DateTimeOffset.Now, Disabled = ["A_P"], Steps = plan.Steps }));
        var packages = shell.Pages.OfType<PackagesViewModel>().Single();
        shell.Page = packages;
        await packages.ShowAsync();
        var installation = Assert.Single(packages.Installations);
        Assert.Equal("Feita", installation.State);

        await installation.UndoCommand.ExecuteAsync(null);
        var dialog = shell.Dialog!;
        Assert.Equal("Desfazer a instalação", dialog.Title);
        Assert.Contains(dialog.Lines, l => l.Mod == "A_P" && l.IsEntering);
        Assert.Empty(kit.RolledBack);

        dialog.IsGameClosed = true;
        await dialog.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal(["/registro.sbmodkit.json"], kit.RolledBack);
        Assert.Null(shell.Dialog);
    }

    [Fact]
    public async Task Pacote_instalado_com_versao_nova_pronta_pode_ser_instalado_de_novo()
    {
        var (shell, kit) = await OpenAsync();
        var installed = Samples.Manifest("ZZ_Merged_P", PackageKind.Merge, Samples.Build, "A_P", "B_P");
        var ready = installed with { CreatedAt = installed.CreatedAt.AddDays(1), Outputs = [new FileRecord("ZZ_Merged_P.utoc", 10, "outro")] };
        kit.Packages.AddRange([new GeneratedPackage("/saida/ZZ_Merged_P", ready, true, false), new GeneratedPackage("/jogo/~mods/ZZ_Merged_P", installed, true, true)]);
        kit.Packages.Add(new GeneratedPackage("/saida/AiO_edited_P", Samples.Manifest("AiO_edited_P", PackageKind.Edit, Samples.Build, "AiO/Eve-All-in-One-Mod_P"), true, false));
        var packages = shell.Pages.OfType<PackagesViewModel>().Single();
        shell.Page = packages;
        await packages.ShowAsync();

        Assert.Equal(2, packages.Packages.Count);
        var merged = packages.Packages[0];
        Assert.Equal("Instalado, e há uma versão mais nova para instalar", merged.State);
        Assert.True(merged.CanInstall);
        Assert.Equal("Junta A_P, B_P", merged.Contents);
        var edited = packages.Packages[1];
        Assert.Equal("Não instalado", edited.State);
        Assert.Equal("Versão editada de Eve-All-in-One-Mod_P", edited.Contents);
    }
}

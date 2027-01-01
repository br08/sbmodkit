using SbModKit.App.ViewModels;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Workspace;

namespace SbModKit.Tests.Interface;

public class InstallScreenTests
{
    /// <param name="saved">Como desativar os mods, segundo a escolha guardada.</param>
    private static async Task<(ShellViewModel Shell, FakeKit Kit, FakePlatform Platform)> OpenAsync(DisableMethod saved = DisableMethod.Move)
    {
        var kit = new FakeKit();
        kit.Mods.AddRange([Samples.Mod("A_P", Samples.Effects), Samples.Mod("B_P", Samples.Effects), Samples.Mod("C_P", Samples.Effects)]);
        kit.Leaving.AddRange([kit.Mods[0], kit.Mods[1]]);
        kit.Overlapping.Add(kit.Mods[2]);
        var platform = new FakePlatform(_ => kit) { DisableMethod = saved };
        var shell = new ShellViewModel(platform);
        await shell.StartAsync();
        return (shell, kit, platform);
    }

    [Fact]
    public async Task So_instala_depois_de_confirmar()
    {
        var (shell, kit, _) = await OpenAsync();
        await shell.InstallAsync("/saida/ZZ_Merged_P", ["2 mudanças ficaram de fora."]);
        var dialog = shell.Dialog!;
        Assert.False(shell.IsFree);
        Assert.Equal(["A_P sai de ~mods e vai para ~mods_disabled", "B_P sai de ~mods e vai para ~mods_disabled", "ZZ_Merged_P entra em ~mods"], dialog.Lines.Select(l => $"{l.Mod} {l.Text}"));
        Assert.Equal("move SB/Content/Paks/~mods/A_P.pak  →  SB/Content/Paks/~mods_disabled/A_P.pak.disabled", dialog.FilesText.Split('\n')[0]);
        Assert.Equal("Ver cada arquivo (7)", dialog.FilesHeader);
        Assert.Equal(["2 mudanças ficaram de fora."], dialog.Notes);
        Assert.Empty(kit.Installed);

        Assert.True(dialog.ConfirmCommand.CanExecute(null));
        var shown = dialog.Plan;
        await dialog.ConfirmCommand.ExecuteAsync(null);

        Assert.Same(shown, Assert.Single(kit.Installed));
        Assert.Null(shell.Dialog);
        Assert.Contains("ZZ_Merged_P foi instalado", shell.Notice!.Text);
        Assert.True(kit.Scans >= 2);
    }

    [Fact]
    public async Task Escolher_compactar_refaz_o_plano_e_a_escolha_fica_guardada()
    {
        var (shell, kit, platform) = await OpenAsync();
        await shell.InstallAsync("/saida/ZZ_Merged_P");
        var dialog = shell.Dialog!;
        Assert.True(dialog.ShowsMethods);
        Assert.True(dialog.IsMove);
        Assert.Equal([DisableMethod.Move], kit.InstallMethods);
        Assert.StartsWith("Nada é apagado: o que sai de ~mods vai para ~mods_disabled", dialog.Promise);

        dialog.IsZip = true;
        await Task.Yield();

        Assert.Equal([DisableMethod.Move, DisableMethod.Zip], kit.InstallMethods);
        Assert.Equal(DisableMethod.Zip, platform.DisableMethod);
        Assert.Equal(DisableMethod.Zip, dialog.Plan!.Method);
        Assert.Equal(["A_P vira A_P.zip, na mesma pasta", "B_P vira B_P.zip, na mesma pasta", "ZZ_Merged_P entra em ~mods"], dialog.Lines.Select(l => $"{l.Mod} {l.Text}"));
        Assert.Equal("compacta SB/Content/Paks/~mods/A_P.pak  →  SB/Content/Paks/~mods/A_P.zip", dialog.FilesText.Split('\n')[0]);
        Assert.Contains("zip relido e conferido", dialog.Promise);
        await dialog.ConfirmCommand.ExecuteAsync(null);
        Assert.Equal(DisableMethod.Zip, Assert.Single(kit.Installed).Method);
    }

    [Fact]
    public async Task Com_o_jogo_aberto_avisa_e_nao_instala_nem_desfaz()
    {
        var (shell, kit, platform) = await OpenAsync();
        var early = new Notice("O Stellar Blade está aberto. Feche o jogo antes de confirmar.", IsError: true);
        var warning = new Notice("O Stellar Blade está aberto, e nada foi mudado. Feche o jogo e confirme de novo.", IsError: true);
        platform.IsGameRunning = true;
        await shell.InstallAsync("/saida/ZZ_Merged_P");
        var dialog = shell.Dialog!;
        // O aviso não espera por quem tenta instalar.
        Assert.Equal(early, dialog.GameNotice);

        await dialog.ConfirmCommand.ExecuteAsync(null);
        Assert.Empty(kit.Installed);
        Assert.Same(dialog, shell.Dialog);
        Assert.Equal(warning, dialog.GameNotice);
        Assert.True(shell.CanClose());

        // Refazer o plano não fecha o jogo: o aviso continua, e tentar de novo não instala nada.
        dialog.IsZip = true;
        await Task.Yield();
        Assert.Equal(warning, dialog.GameNotice);
        await dialog.ConfirmCommand.ExecuteAsync(null);
        Assert.Equal(warning, dialog.GameNotice);
        Assert.Empty(kit.Installed);

        platform.IsGameRunning = false;
        await dialog.ConfirmCommand.ExecuteAsync(null);
        Assert.Single(kit.Installed);
        Assert.Null(shell.Dialog);
        Assert.StartsWith("ZZ_Merged_P foi instalado.", shell.Notice?.Text);

        platform.IsGameRunning = true;
        kit.Installations.Add(("/registro.sbmodkit.json", new InstallRecord { Package = "ZZ_Merged_P", StartedAt = DateTimeOffset.Now, FinishedAt = DateTimeOffset.Now, Disabled = ["A_P"], Steps = Samples.InstallPlan("ZZ_Merged_P", kit.Mods[0]).Steps }));
        await shell.RollbackAsync("/registro.sbmodkit.json");
        await shell.Dialog!.ConfirmCommand.ExecuteAsync(null);
        Assert.Empty(kit.RolledBack);
        Assert.Equal(warning, shell.Dialog.GameNotice);
        // Desistir leva o aviso junto.
        shell.Dialog.CancelCommand.Execute(null);
        Assert.Null(shell.Notice);
    }

    [Fact]
    public async Task A_escolha_guardada_vale_na_proxima_instalacao()
    {
        var (shell, kit, _) = await OpenAsync(DisableMethod.Rename);
        await shell.InstallAsync("/saida/ZZ_Merged_P");
        var dialog = shell.Dialog!;

        Assert.True(dialog.IsRename);
        Assert.Equal([DisableMethod.Rename], kit.InstallMethods);
        Assert.Equal("A_P fica em ~mods, com .disabled no nome", $"{dialog.Lines[0].Mod} {dialog.Lines[0].Text}");
        Assert.StartsWith("renomeia ", dialog.FilesText);
        Assert.Contains("com .disabled no nome", dialog.Promise);
    }

    [Fact]
    public void Nao_confirma_o_plano_de_um_metodo_que_nao_esta_marcado()
    {
        var dialog = new InstallViewModel("Instalar no jogo", "Instalar", "Segure para instalar", "/jogo", _ => Task.CompletedTask, () => { }) { MethodChanged = () => Task.CompletedTask };
        dialog.Show(Samples.InstallPlan("ZZ_Merged_P", Samples.Mod("A_P")));
        Assert.True(dialog.ConfirmCommand.CanExecute(null));

        // Enquanto o plano novo não chega, o que está na tela é o do método anterior.
        dialog.IsZip = true;

        Assert.False(dialog.ConfirmCommand.CanExecute(null));
    }

    [Fact]
    public async Task Agora_nao_fecha_sem_tocar_em_nada()
    {
        var (shell, kit, _) = await OpenAsync();
        await shell.InstallAsync("/saida/ZZ_Merged_P");

        shell.Dialog!.CancelCommand.Execute(null);

        Assert.Null(shell.Dialog);
        Assert.Empty(kit.Installed);
    }

    [Fact]
    public async Task Com_00_no_nome_vale_o_pacote_e_nao_quem_fica()
    {
        var (shell, _, _) = await OpenAsync();
        await shell.InstallAsync("/saida/00_Merged_P");

        Assert.Equal("Se ficar ligado, vale o pacote nesses arquivos.", Assert.Single(shell.Dialog!.Rivals).Effect);
    }

    [Fact]
    public async Task Marcar_um_mod_que_disputa_arquivos_refaz_o_plano()
    {
        var (shell, kit, _) = await OpenAsync();
        await shell.InstallAsync("/saida/ZZ_Merged_P");
        var dialog = shell.Dialog!;
        var rival = Assert.Single(dialog.Rivals);
        Assert.Equal("C_P", rival.Name);
        // C_P vem antes de ZZ_Merged_P em ordem alfabética.
        Assert.Equal("Se ficar ligado, vale ele nesses arquivos, e não o pacote.", rival.Effect);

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
        var (shell, kit, _) = await OpenAsync();
        var plan = Samples.InstallPlan("ZZ_Merged_P", kit.Mods[0]);
        kit.Installations.Add(("/registro.sbmodkit.json", new InstallRecord { Package = "ZZ_Merged_P", StartedAt = DateTimeOffset.Now, FinishedAt = DateTimeOffset.Now, Disabled = ["A_P"], Steps = plan.Steps }));
        var packages = shell.Pages.OfType<PackagesViewModel>().Single();
        shell.Page = packages;
        await packages.ShowAsync();
        var installation = Assert.Single(packages.Packages);
        Assert.Equal(("ZZ_Merged_P", true), (installation.Name, installation.CanUndo));

        await installation.UndoCommand.ExecuteAsync(null);
        var dialog = shell.Dialog!;
        Assert.Equal("Desfazer a instalação", dialog.Title);
        Assert.Contains(dialog.Lines, l => l.Mod == "A_P" && l.IsEntering);
        Assert.Empty(kit.RolledBack);

        await dialog.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal(["/registro.sbmodkit.json"], kit.RolledBack);
        Assert.Null(shell.Dialog);
    }

    [Fact]
    public void Instalar_mostra_as_pastas_que_ficam_vazias()
    {
        var dialog = new InstallViewModel("Instalar no jogo", "Instalar", "Segure para instalar", "/jogo", _ => Task.CompletedTask, () => { }) { MethodChanged = () => Task.CompletedTask };
        var plan = Samples.InstallPlan("ZZ_Merged_P", Samples.Mod("A_P")) with { EmptyFolders = ["/jogo/SB/Content/Paks/~mods/Pasta do A"] };

        dialog.Show(plan);

        Assert.Equal($"Ver cada arquivo ({plan.Steps.Count}) e cada pasta (1)", dialog.FilesHeader);
        Assert.Equal("tira a pasta vazia SB/Content/Paks/~mods/Pasta do A", dialog.FilesText.Split('\n')[^1]);
        Assert.StartsWith("Nenhum arquivo é apagado: o que sai de ~mods vai para ~mods_disabled", dialog.Promise);
        Assert.EndsWith("Saem também as pastas que ficam vazias em ~mods; desfazer a instalação as cria de novo.", dialog.Promise);
    }

    [Fact]
    public async Task Desfazer_mostra_as_pastas_vazias_que_saem()
    {
        var (shell, kit, _) = await OpenAsync();
        var plan = Samples.InstallPlan("ZZ_Merged_P", kit.Mods[0]);
        kit.Installations.Add(("/registro.sbmodkit.json", new InstallRecord
        {
            Package = "ZZ_Merged_P", StartedAt = DateTimeOffset.Now, FinishedAt = DateTimeOffset.Now, Disabled = ["A_P"], Steps = plan.Steps,
            CreatedFolders = ["/jogo/SB/Content/Paks/~mods/ZZ_Merged_P"],
        }));
        var packages = shell.Pages.OfType<PackagesViewModel>().Single();
        shell.Page = packages;
        await packages.ShowAsync();

        await Assert.Single(packages.Packages).UndoCommand.ExecuteAsync(null);
        var dialog = shell.Dialog!;

        Assert.Equal($"Ver cada arquivo ({plan.Steps.Count}) e cada pasta (1)", dialog.FilesHeader);
        Assert.Equal("tira a pasta vazia SB/Content/Paks/~mods/ZZ_Merged_P", dialog.FilesText.Split('\n')[^1]);
        Assert.StartsWith("A cópia do pacote em ~mods é apagada, porque a pasta de saída guarda os mesmos arquivos. Nenhum outro arquivo é apagado.", dialog.Promise);
        Assert.EndsWith("Saem também as pastas vazias que a instalação criou.", dialog.Promise);
    }

    [Fact]
    public async Task Desfazer_uma_instalacao_com_zip_mostra_os_mods_saindo_do_zip_sem_escolha_de_metodo()
    {
        var (shell, kit, _) = await OpenAsync();
        var plan = Samples.InstallPlan("ZZ_Merged_P", DisableMethod.Zip, kit.Mods[0]);
        kit.Installations.Add(("/registro.sbmodkit.json", new InstallRecord { Package = "ZZ_Merged_P", StartedAt = DateTimeOffset.Now, FinishedAt = DateTimeOffset.Now, Disabled = ["A_P"], Steps = plan.Steps, Method = DisableMethod.Zip }));
        var packages = shell.Pages.OfType<PackagesViewModel>().Single();
        shell.Page = packages;
        await packages.ShowAsync();

        await Assert.Single(packages.Packages).UndoCommand.ExecuteAsync(null);
        var dialog = shell.Dialog!;

        Assert.False(dialog.ShowsMethods);
        Assert.Contains(dialog.Lines, l => l.Mod == "A_P" && l.IsEntering && l.Text == "sai de A_P.zip e volta a valer");
        Assert.Contains(dialog.Lines, l => l.Mod == "ZZ_Merged_P" && !l.IsEntering && l.Text == "é apagado de ~mods; a pasta de saída guarda os mesmos arquivos");
        Assert.Contains("um zip só sai depois que tudo o que está nele volta para o lugar, conferido", dialog.Promise);
        Assert.True(dialog.ConfirmCommand.CanExecute(null));
    }

    [Fact]
    public async Task Desfazer_pode_apagar_o_pacote_tambem_da_pasta_de_saida()
    {
        var (shell, kit, _) = await OpenAsync();
        kit.PackageFolder = "/saida/ZZ_Merged_P";
        var plan = Samples.InstallPlan("ZZ_Merged_P", kit.Mods[0]);
        kit.Installations.Add(("/registro.sbmodkit.json", new InstallRecord { Package = "ZZ_Merged_P", StartedAt = DateTimeOffset.Now, FinishedAt = DateTimeOffset.Now, Disabled = ["A_P"], Steps = plan.Steps }));
        var packages = shell.Pages.OfType<PackagesViewModel>().Single();
        shell.Page = packages;
        await packages.ShowAsync();
        await Assert.Single(packages.Packages).UndoCommand.ExecuteAsync(null);
        var dialog = shell.Dialog!;
        Assert.True(dialog.CanDeletePackage);
        Assert.Equal("Apagar também o pacote de /saida/ZZ_Merged_P", dialog.DeletePackageText);
        Assert.Empty(dialog.Plan!.PackageFiles);

        dialog.DeletesPackage = true;
        await Task.Yield();

        // O plano é refeito, e é ele que o botão confirma.
        Assert.Equal([false, true], kit.RollbackDeletes);
        Assert.Same(dialog, shell.Dialog);
        Assert.NotEmpty(dialog.Plan!.PackageFiles);
        Assert.Contains(dialog.Lines, l => l.Mod == "ZZ_Merged_P" && l.Text == "é apagado de ~mods e da pasta de saída");
        Assert.Equal("apaga /saida/ZZ_Merged_P/manifest.json", dialog.FilesText.Split('\n')[^1]);
        Assert.StartsWith("O pacote é apagado de ~mods e, como você pediu, da pasta de saída.", dialog.Promise);
        await dialog.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal(["/registro.sbmodkit.json"], kit.RolledBack);
        Assert.Equal("A instalação de ZZ_Merged_P foi desfeita. O pacote também foi apagado de /saida/ZZ_Merged_P.", shell.Notice?.Text);
    }

    [Fact]
    public async Task Sem_a_versao_instalada_na_pasta_de_saida_nao_ha_como_apagar_o_pacote()
    {
        var (shell, kit, _) = await OpenAsync();
        var plan = Samples.InstallPlan("ZZ_Merged_P", kit.Mods[0]);
        kit.Installations.Add(("/registro.sbmodkit.json", new InstallRecord { Package = "ZZ_Merged_P", StartedAt = DateTimeOffset.Now, FinishedAt = DateTimeOffset.Now, Disabled = ["A_P"], Steps = plan.Steps }));
        var packages = shell.Pages.OfType<PackagesViewModel>().Single();
        shell.Page = packages;
        await packages.ShowAsync();

        await Assert.Single(packages.Packages).UndoCommand.ExecuteAsync(null);

        Assert.False(shell.Dialog!.CanDeletePackage);
    }

    [Fact]
    public async Task Arquivos_do_pacote_que_ficaram_na_pasta_de_saida_sao_avisados()
    {
        var (shell, kit, _) = await OpenAsync();
        kit.PackageFolder = "/saida/ZZ_Merged_P";
        kit.RollbackResult = new RollbackResult([], ["/saida/ZZ_Merged_P/ZZ_Merged_P.utoc"]);
        var plan = Samples.InstallPlan("ZZ_Merged_P", kit.Mods[0]);
        kit.Installations.Add(("/registro.sbmodkit.json", new InstallRecord { Package = "ZZ_Merged_P", StartedAt = DateTimeOffset.Now, FinishedAt = DateTimeOffset.Now, Disabled = ["A_P"], Steps = plan.Steps }));
        var packages = shell.Pages.OfType<PackagesViewModel>().Single();
        shell.Page = packages;
        await packages.ShowAsync();
        await Assert.Single(packages.Packages).UndoCommand.ExecuteAsync(null);
        var dialog = shell.Dialog!;
        dialog.DeletesPackage = true;
        await Task.Yield();

        await dialog.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal("A instalação de ZZ_Merged_P foi desfeita. Não consegui apagar /saida/ZZ_Merged_P/ZZ_Merged_P.utoc, que mudou depois do plano ou está em uso. O jogo não o lê; apague-o à mão, se quiser.", shell.Notice?.Text);
    }

    private static async Task<InstallViewModel> UndoAsync(ShellViewModel shell, FakeKit kit)
    {
        var plan = Samples.InstallPlan("ZZ_Merged_P", kit.Mods[0]);
        kit.Installations.Add(("/registro.sbmodkit.json", new InstallRecord { Package = "ZZ_Merged_P", StartedAt = DateTimeOffset.Now, FinishedAt = DateTimeOffset.Now, Disabled = ["A_P"], Steps = plan.Steps }));
        var packages = shell.Pages.OfType<PackagesViewModel>().Single();
        shell.Page = packages;
        await packages.ShowAsync();
        await Assert.Single(packages.Packages).UndoCommand.ExecuteAsync(null);
        return shell.Dialog!;
    }

    [Fact]
    public async Task Desfazer_avisa_quando_a_versao_instalada_nao_existe_em_outro_lugar_e_pode_guardar_uma_copia()
    {
        var (shell, kit, platform) = await OpenAsync();
        kit.Unique.Add("/jogo/SB/Content/Paks/~mods/ZZ_Merged_P/ZZ_Merged_P.utoc");
        var dialog = await UndoAsync(shell, kit);
        Assert.True(dialog.WarnsLoss);
        Assert.False(dialog.HasBackup);
        Assert.Equal("A versão instalada de ZZ_Merged_P não existe em nenhum outro lugar, nem na pasta de saída. Desfeita a instalação, ela se perde.", dialog.BackupOffer);
        Assert.Contains(dialog.Lines, l => l.Mod == "ZZ_Merged_P" && l.Text == "é apagado de ~mods, e não fica outra cópia");
        Assert.StartsWith("A cópia do pacote em ~mods é apagada, e esta versão dele não existe em nenhum outro lugar.", dialog.Promise);

        platform.PickedFolder = "/copias";
        await dialog.ChooseBackupCommand.ExecuteAsync(null);

        Assert.Equal([null, "/copias"], kit.RollbackBackups);
        Assert.False(dialog.WarnsLoss);
        Assert.True(dialog.HasBackup);
        Assert.Equal("Ao desfazer, uma cópia da versão instalada vai para /copias/ZZ_Merged_P, antes de ela sair de ~mods.", dialog.BackupText);
        Assert.Contains(dialog.Lines, l => l.Mod == "ZZ_Merged_P" && l.Text == "é apagado de ~mods; antes, uma cópia vai para /copias/ZZ_Merged_P");
        await dialog.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal("A instalação de ZZ_Merged_P foi desfeita. A cópia da versão instalada ficou em /copias/ZZ_Merged_P.", shell.Notice?.Text);
    }

    [Fact]
    public async Task Nao_guardar_a_copia_volta_ao_aviso()
    {
        var (shell, kit, platform) = await OpenAsync();
        kit.Unique.Add("/jogo/SB/Content/Paks/~mods/ZZ_Merged_P/ZZ_Merged_P.utoc");
        var dialog = await UndoAsync(shell, kit);
        platform.PickedFolder = "/copias";
        await dialog.ChooseBackupCommand.ExecuteAsync(null);

        await dialog.ClearBackupCommand.ExecuteAsync(null);

        Assert.Equal([null, "/copias", null], kit.RollbackBackups);
        Assert.True(dialog.WarnsLoss);
        Assert.False(dialog.HasBackup);
    }

    [Fact]
    public async Task Pasta_da_copia_dentro_do_jogo_e_recusada_e_o_plano_continua_o_de_antes()
    {
        var (shell, kit, platform) = await OpenAsync();
        kit.Unique.Add("/jogo/SB/Content/Paks/~mods/ZZ_Merged_P/ZZ_Merged_P.utoc");
        var dialog = await UndoAsync(shell, kit);
        var shown = dialog.Plan;
        platform.PickedFolder = "/jogo/copias";

        await dialog.ChooseBackupCommand.ExecuteAsync(null);

        Assert.Same(dialog, shell.Dialog);
        Assert.Same(shown, dialog.Plan);
        Assert.True(dialog.WarnsLoss);
        Assert.True(shell.Notice?.IsError);
        Assert.Contains("fica dentro da pasta do jogo", shell.Notice?.Text);
        // Desistir da escolha também não muda nada.
        platform.PickedFolder = null;
        await dialog.ChooseBackupCommand.ExecuteAsync(null);
        Assert.Equal([null], kit.RollbackBackups);
    }

    [Fact]
    public async Task Sem_arquivo_unico_nao_ha_aviso()
    {
        var (shell, kit, _) = await OpenAsync();

        var dialog = await UndoAsync(shell, kit);

        Assert.False(dialog.OffersBackup);
        Assert.False(dialog.WarnsLoss);
        Assert.False(dialog.HasBackup);
        Assert.False(dialog.WarnsMissing);
    }

    [Fact]
    public async Task Desfazer_uma_reinstalacao_avisa_quando_a_versao_anterior_nao_volta()
    {
        var (shell, kit, _) = await OpenAsync();
        kit.Missing.Add("/jogo/SB/Content/Paks/~mods/ZZ_Merged_P/ZZ_Merged_P.utoc");

        var dialog = await UndoAsync(shell, kit);

        Assert.True(dialog.WarnsMissing);
        Assert.Equal("A versão anterior de ZZ_Merged_P não volta para ~mods, porque não ficou uma cópia dela, ou a que ficou mudou. Desfeita esta instalação, o pacote sai do jogo.", dialog.MissingText);
    }

    [Fact]
    public async Task Reinstalar_oferece_mandar_a_versao_anterior_para_uma_pasta()
    {
        var (shell, kit, platform) = await OpenAsync();
        kit.Previous = "";
        await shell.InstallAsync("/saida/ZZ_Merged_P");
        var dialog = shell.Dialog!;
        Assert.True(dialog.OffersBackup);
        Assert.True(dialog.WarnsLoss);
        Assert.Equal("A versão de ZZ_Merged_P instalada hoje não existe em nenhum outro lugar. Com a nova, ela é apagada de ~mods e se perde.", dialog.BackupOffer);
        Assert.Contains(dialog.Lines, l => l.Mod == "ZZ_Merged_P" && !l.IsEntering && l.Text == "a cópia atual é apagada de ~mods, e não fica outra cópia");
        Assert.StartsWith("A versão anterior do pacote é apagada de ~mods, e ela não existe em nenhum outro lugar. Fora ela, nada é apagado: o que sai de ~mods vai para ~mods_disabled", dialog.Promise);

        platform.PickedFolder = "/copias";
        await dialog.ChooseBackupCommand.ExecuteAsync(null);

        Assert.Equal([null, "/copias"], kit.InstallBackups);
        Assert.False(dialog.OffersBackup);
        Assert.True(dialog.HasBackup);
        Assert.Equal("Ao instalar, a versão anterior vai para /copias/ZZ_Merged_P, antes de a nova entrar.", dialog.BackupText);
        Assert.Contains(dialog.Lines, l => l.Mod == "ZZ_Merged_P" && !l.IsEntering && l.Text == "a cópia atual é apagada de ~mods; antes, uma cópia vai para /copias/ZZ_Merged_P");
        await dialog.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal("/copias/ZZ_Merged_P", Assert.Single(kit.Installed).BackupDirectory);
    }

    [Fact]
    public async Task Reinstalar_com_a_versao_anterior_em_outro_lugar_oferece_a_copia_sem_alarme()
    {
        var (shell, kit, _) = await OpenAsync();
        kit.Previous = "/saida antiga/ZZ_Merged_P/ZZ_Merged_P.utoc";

        await shell.InstallAsync("/saida/ZZ_Merged_P");
        var dialog = shell.Dialog!;

        Assert.True(dialog.OffersBackup);
        Assert.False(dialog.WarnsLoss);
        Assert.True(dialog.OffersQuietly);
        Assert.Equal($"A versão de ZZ_Merged_P instalada hoje é apagada de ~mods. Fica uma cópia igual em {Path.GetDirectoryName(kit.Previous)}.", dialog.BackupOffer);
    }

    [Fact]
    public async Task Reinstalar_sem_mods_saindo_nao_mostra_a_escolha_do_metodo()
    {
        var (shell, kit, _) = await OpenAsync();
        kit.Leaving.Clear();
        kit.Previous = "";

        await shell.InstallAsync("/saida/ZZ_Merged_P");

        // O método é para os mods que saem; a versão anterior do pacote sai apagada, qualquer que seja ele.
        Assert.False(shell.Dialog!.ShowsMethods);
        Assert.True(shell.Dialog.OffersBackup);
    }

    [Fact]
    public async Task Instalar_sem_versao_anterior_nao_oferece_copia()
    {
        var (shell, _, _) = await OpenAsync();

        await shell.InstallAsync("/saida/ZZ_Merged_P");

        Assert.False(shell.Dialog!.OffersBackup);
        Assert.False(shell.Dialog.HasBackup);
    }

    [Fact]
    public async Task Pacote_instalado_com_versao_nova_pronta_pode_ser_instalado_de_novo()
    {
        var (shell, kit, _) = await OpenAsync();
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
        Assert.Equal("Junção de A_P, B_P", merged.Contents);
        var edited = packages.Packages[1];
        Assert.Equal("Não instalado", edited.State);
        Assert.Equal("Versão editada de Eve-All-in-One-Mod_P", edited.Contents);
    }
}

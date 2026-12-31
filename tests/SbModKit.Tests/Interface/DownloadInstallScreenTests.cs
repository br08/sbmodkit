using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using SbModKit.App.ViewModels;
using SbModKit.App.Views;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Tests.Support;

namespace SbModKit.Tests.Interface;

/// <summary>Instalar mods pela tela Downloads, com zips e um jogo falso no disco: o que a janela confirma é o que muda.</summary>
public class DownloadInstallScreenTests
{
    private const string Hair = "/Game/Art/Cabelo";
    private const string Dress = "/Game/Art/Traje";

    private static async Task<(ShellViewModel Shell, DownloadsViewModel Downloads, Screen Screen)> OpenAsync(DiskKit kit)
    {
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        var screen = new Screen(shell);
        await shell.StartAsync();
        var downloads = shell.Pages.OfType<DownloadsViewModel>().Single();
        shell.Page = downloads;
        screen.Pump();
        return (shell, downloads, screen);
    }

    [AvaloniaFact]
    [Triggers("DownloadsView", "InstallCommand")]
    public async Task Um_download_de_um_mod_so_e_instalado_e_desfeito()
    {
        using var kit = new DiskKit();
        DiskMods.Add(kit.Game, "Fica/Fica_P", "fica");
        kit.AddDownload("Traje de Noite-12-1-0-1755820800.zip", 5, [("Traje_P", "traje")]);
        var before = DiskMods.Snapshot(kit.Game.Root);
        var (shell, downloads, screen) = await OpenAsync(kit);
        using var _ = screen;
        downloads.Selected = downloads.Items.Single();
        screen.Pump();

        screen.Click(screen.Button("Instalar…"));
        await screen.WaitAsync();

        var dialog = shell.Dialog!;
        Assert.Equal([("Traje_P", true, "entra em ~mods/Traje_P")], dialog.Lines.Select(l => (l.Mod, l.IsEntering, l.Text.Replace('\\', '/'))));
        Assert.Equal("Nenhum mod instalado muda: os arquivos do download só são copiados, e a tela Pacotes desfaz a instalação.", dialog.Promise);
        Assert.False(dialog.HasRivals);
        Assert.Empty(dialog.Notes);
        Assert.DoesNotContain("cache", dialog.FilesText);
        // Até aqui, só o plano.
        Assert.Equal(before, DiskMods.Snapshot(kit.Game.Root));
        screen.Save("10g-downloads-instalar-um");

        await dialog.ConfirmCommand.ExecuteAsync(null);
        screen.Pump();

        Assert.Null(shell.Dialog);
        Assert.Equal(new Notice("O Traje_P foi instalado. Para voltar atrás, use Desfazer em Traje de Noite, na tela Pacotes.", false), shell.Notice);
        Assert.Equal("traje.pak", File.ReadAllText(Path.Combine(kit.Game.Mods, "Traje_P", "Traje_P.pak")));
        // A tela já mostra a situação de agora, e não oferece instalar de novo.
        Assert.Equal((false, "instalado"), (downloads.Detail!.CanInstall, Assert.Single(downloads.Detail.Mods).State));

        var packages = shell.Pages.OfType<PackagesViewModel>().Single();
        shell.Page = packages;
        await packages.ShowAsync();
        var installation = Assert.Single(packages.Packages);
        Assert.Equal(("Traje de Noite", "Mod baixado: Traje_P", "Instalado"), (installation.Name, installation.Contents, installation.State));
        Assert.False(installation.HasFolder);
        await installation.UndoCommand.ExecuteAsync(null);
        Assert.Equal("é apagado de ~mods/Traje_P; o arquivo baixado continua na pasta de downloads", Assert.Single(shell.Dialog!.Lines).Text.Replace('\\', '/'));
        Assert.False(shell.Dialog.NeedsBackupChoice);
        screen.Save("10h-downloads-desfazer");
        await shell.Dialog.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal(before, DiskMods.Snapshot(kit.Game.Root));
        screen.AssertNoBindingErrors();
    }

    [AvaloniaFact]
    [Triggers("InstallView", "Classes.chosen")]
    public async Task Com_varios_mods_so_os_marcados_sao_instalados()
    {
        using var kit = new DiskKit();
        kit.Brings["azul"] = kit.Brings["rosa"] = kit.Brings["antigo"] = [(Hair, 1)];
        kit.Brings["luva"] = [(Dress, 2)];
        DiskMods.Add(kit.Game, "Seu cabelo/Outro_P", "antigo");
        DiskMods.Add(kit.Game, "Cabelos/Luva_P", "luva");
        kit.AddDownload("Cabelos-12-1-0-1755820800.zip", 5, [("Azul/Azul_P", "azul"), ("Rosa/Rosa_P", "rosa"), ("Luva_P", "luva")], "leia.txt");
        var (shell, downloads, screen) = await OpenAsync(kit);
        using var _ = screen;
        downloads.Selected = downloads.Items.Single();
        screen.Pump();
        var detail = downloads.Detail!;

        // Nada vem marcado: num download com versões do mesmo mod, só uma vale.
        Assert.Equal((true, "Instalar os marcados…", false), (detail.Chooses, detail.InstallText, detail.InstallCommand.CanExecute(null)));
        // O que já está instalado não pode ser marcado.
        Assert.Equal([("Azul_P", true), ("Luva_P", false), ("Rosa_P", true)], detail.Mods.Select(m => (m.Name, m.CanInstall)).Order());
        screen.Click(screen.Find<CheckBox>(c => c.Content is "Marcar todos os que faltam"));
        Assert.Equal(["Azul_P", "Rosa_P"], detail.Mods.Where(m => m.IsChosen).Select(m => m.Name).Order());
        Assert.Equal("Instalar 2 marcados…", detail.InstallText);
        detail.Mods.Single(m => m.Name == "Azul_P").IsChosen = false;
        Assert.Equal((false, "Instalar 1 marcado…"), (detail.ChoosesAll, detail.InstallText));
        screen.Save("10i-downloads-marcar");

        screen.Click(screen.Button("Instalar 1 marcado…"));
        await screen.WaitAsync();

        var dialog = shell.Dialog!;
        var rival = Assert.Single(dialog.Rivals);
        Assert.Equal(("Outro_P", false, "Se ficar ligado, vale o mod baixado nos arquivos em comum."), (rival.Name, rival.IsLeaving, rival.Effect));
        Assert.False(dialog.ShowsMethods);
        var box = screen.Find<CheckBox>(c => c.DataContext == rival);
        Assert.DoesNotContain("chosen", box.FindAncestorOfType<Border>()!.Classes);
        screen.Click(box);
        await screen.WaitAsync();
        Assert.True(rival.IsLeaving);
        Assert.Contains("chosen", box.FindAncestorOfType<Border>()!.Classes);
        Assert.Equal([("Outro_P", false), ("Rosa_P", true)], dialog.Lines.Select(l => (l.Mod, l.IsEntering)));
        Assert.Equal(["− laranja", "+ azul"], screen.All<Border>(b => b.Classes.Contains("row") && b.FindAncestorOfType<InstallView>() is not null).Select(screen.SignOf));
        Assert.True(dialog.ShowsMethods);
        screen.Save("10j-downloads-instalar-com-rival");
        await dialog.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal(["Cabelos/Luva_P", "Rosa_P/Rosa_P"], DiskMods.Scan(kit.Game).Where(m => m.Enabled).Select(m => m.Id));
        Assert.Equal(["Seu cabelo/Outro_P"], DiskMods.Scan(kit.Game).Where(m => !m.Enabled).Select(m => m.Id));
        screen.AssertNoBindingErrors();
    }

    [AvaloniaFact]
    public async Task Outra_versao_do_mod_aparece_desmarcada_e_so_sai_se_o_usuario_marcar()
    {
        using var kit = new DiskKit();
        DiskMods.Add(kit.Game, "Traje_P/Traje_P", "versão 1");
        kit.AddDownload("Traje-12-2-0-1755820800.zip", 5, [("Traje_P", "versão 2")]);
        var (shell, downloads, screen) = await OpenAsync(kit);
        using var _ = screen;
        downloads.Selected = downloads.Items.Single();
        await downloads.Detail!.InstallCommand.ExecuteAsync(null);

        var rival = Assert.Single(shell.Dialog!.Rivals);
        Assert.Equal((false, "É outra versão de um dos mods que entram. Se ficar ligado, valem os dois: eles não têm nenhum arquivo em comum."), (rival.IsLeaving, rival.Effect));
        // O lugar dela está ocupado: sem marcá-la, a nova iria para outra pasta.
        Assert.Equal("entra em ~mods/Traje_P (2)", Assert.Single(shell.Dialog.Lines).Text.Replace('\\', '/'));
        rival.IsLeaving = true;
        await screen.WaitAsync();
        Assert.Equal(["sai de ~mods e vai para ~mods_disabled", "entra em ~mods/Traje_P"], shell.Dialog.Lines.Select(l => l.Text.Replace('\\', '/')));
        await shell.Dialog.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal([("Traje_P/Traje_P", "versão 2", true), ("Traje_P/Traje_P", "versão 1", false)], DiskMods.Scan(kit.Game).OrderByDescending(m => m.Enabled).Select(m => (m.Id, m.Fingerprint, m.Enabled)));
    }

    [AvaloniaFact]
    [Triggers("DownloadsView", "TurnOnCommand")]
    public async Task Um_mod_desligado_e_ligado_em_vez_de_copiado_de_novo()
    {
        using var kit = new DiskKit();
        DiskMods.Add(kit.Game, "Traje/Traje_P", "traje", root: "~mods_disabled");
        kit.AddDownload("Traje-12-1-0-1755820800.zip", 5, [("Traje_P", "traje")]);
        var (shell, downloads, screen) = await OpenAsync(kit);
        using var _ = screen;
        downloads.Selected = downloads.Items.Single();
        screen.Pump();
        var mod = Assert.Single(downloads.Detail!.Mods);
        Assert.Equal((false, true, null), (mod.CanInstall, mod.CanTurnOn, mod.Obstacle));
        screen.Save("10k-downloads-ligar");

        screen.Click(screen.Button("Ligar…"));
        await screen.WaitAsync();

        // Sem nada a avisar, na hora.
        Assert.Equal((null, null), (shell.SwitchDialog, shell.Dialog));
        Assert.Equal("Traje/Traje_P", Assert.Single(DiskMods.Scan(kit.Game), m => m.Enabled).Id);
        Assert.StartsWith("O Traje_P foi ligado.", shell.Notice?.Text);
        screen.AssertNoBindingErrors();
    }

    [AvaloniaFact]
    public async Task Diz_por_que_nao_instala_um_carregador()
    {
        using var kit = new DiskKit();
        kit.AddDownload("UE4SS-3.zip", 5, [], "dwmapi.dll", "ue4ss/UE4SS.dll");
        var (_, downloads, screen) = await OpenAsync(kit);
        using var __ = screen;
        downloads.Selected = downloads.Items.Single();
        screen.Pump();

        Assert.Equal((false, null), (downloads.Detail!.CanInstall, downloads.Detail.Destinations));
        var mod = Assert.Single(downloads.Detail.Mods);
        Assert.Equal("O dwmapi.dll é um carregador de mods, como o do UE4SS e o do CPS, e não funciona sozinho. Instale à mão o arquivo inteiro de onde ele vem.", mod.Obstacle);
        screen.Find<TextBlock>(t => t.DataContext == mod && t.Text == mod.Obstacle);
        Assert.Empty(screen.All<Button>(b => b.Content is string text && text.StartsWith("Instalar", StringComparison.Ordinal)));
        screen.Save("10l-downloads-carregador");
    }

    [AvaloniaFact]
    public async Task Se_o_download_sumiu_a_tela_explica_e_nada_muda()
    {
        using var kit = new DiskKit();
        var download = kit.AddDownload("Traje-12-1-0-1755820800.zip", 5, [("Traje_P", "traje")]);
        var (shell, downloads, screen) = await OpenAsync(kit);
        using var _ = screen;
        downloads.Selected = downloads.Items.Single();
        File.Delete(download.File);

        await downloads.Detail!.InstallCommand.ExecuteAsync(null);

        Assert.Null(shell.Dialog);
        Assert.Equal(new Notice($"{download.File} não está mais na pasta. Olhe os downloads de novo.", true), shell.Notice);
    }

    [AvaloniaFact]
    public async Task Desfazer_sem_outra_copia_pede_uma_escolha()
    {
        using var kit = new DiskKit();
        var download = kit.AddDownload("Traje-12-1-0-1755820800.zip", 5, [("Traje_P", "traje")]);
        var (shell, downloads, screen) = await OpenAsync(kit);
        using var _ = screen;
        downloads.Selected = downloads.Items.Single();
        await downloads.Detail!.InstallCommand.ExecuteAsync(null);
        await shell.Dialog!.ConfirmCommand.ExecuteAsync(null);
        File.Delete(download.File);

        await shell.RollbackAsync(Assert.Single(await kit.FindInstallationsAsync(TestContext.Current.CancellationToken)).Path);

        var dialog = shell.Dialog!;
        Assert.StartsWith("3 arquivos não existem iguais em nenhum outro lugar (Traje_P.pak, Traje_P.ucas, Traje_P.utoc): mudaram depois da instalação, ou Traje-12-1-0-1755820800.zip não está mais", dialog.BackupOffer);
        Assert.Equal("é apagado de ~mods/Traje_P, e não fica outra cópia", Assert.Single(dialog.Lines).Text.Replace('\\', '/'));
        Assert.False(dialog.ConfirmCommand.CanExecute(null));
        screen.Save("10m-downloads-desfazer-sem-copia");
        dialog.AcceptsLoss = true;
        Assert.True(dialog.ConfirmCommand.CanExecute(null));
    }
}

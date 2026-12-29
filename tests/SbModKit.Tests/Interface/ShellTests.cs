using SbModKit.App.ViewModels;
using SbModKit.Core.Domain;
using SbModKit.Workspace;

namespace SbModKit.Tests.Interface;

public class ShellTests
{
    [Fact]
    public async Task Abre_o_jogo_na_tela_de_mods()
    {
        var kit = new FakeKit();
        kit.Mods.Add(Samples.Mod("A/A_P", Samples.Effects));
        var shell = new ShellViewModel(new FakePlatform(_ => kit));

        await shell.StartAsync();

        Assert.Null(shell.StartError);
        Assert.Equal(["Mods", "Downloads", "Arquivos em comum", "Juntar mods", "Pacotes", "Perfis"], shell.Pages.Select(p => p.Title));
        var mods = Assert.IsType<ModsViewModel>(shell.Page);
        Assert.True(mods.IsCurrent);
        Assert.Single(mods.Items);
        Assert.Equal("Jogo de 12/09/2025", shell.GameText);
        Assert.True(shell.IsFree);
    }

    [Fact]
    public async Task O_que_muda_fora_da_janela_aparece_quando_o_usuario_volta_para_ela()
    {
        var kit = new FakeKit();
        kit.Mods.Add(Samples.Mod("A/A_P", Samples.Effects));
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        // Antes de o jogo abrir, não há o que comparar.
        shell.Left();
        await shell.ReturnedAsync();
        await shell.StartAsync();
        var mods = (ModsViewModel)shell.Page!;
        var scans = kit.Scans;

        shell.Left();
        await shell.ReturnedAsync();
        Assert.Equal(scans, kit.Scans);

        shell.Left();
        kit.Mods.Add(Samples.Mod("B/B_P", Samples.Effects));
        kit.Mark = "instalou o B";
        await shell.ReturnedAsync();
        Assert.Equal(["A/A_P", "B/B_P"], mods.Items.Select(i => i.Mod.Id));

        // Com algo em andamento, a leitura fica para a próxima volta, sem esquecer que algo mudou.
        shell.Left();
        kit.Mods.RemoveAt(0);
        kit.Mark = "tirou o A";
        var gate = new TaskCompletionSource();
        var busy = shell.RunAsync("Demorando…", _ => gate.Task);
        await shell.ReturnedAsync();
        Assert.Equal(2, mods.Items.Count);
        gate.SetResult();
        await busy;
        shell.Left();
        await shell.ReturnedAsync();
        Assert.Equal(["B/B_P"], mods.Items.Select(i => i.Mod.Id));
    }

    [Fact]
    public async Task Sem_o_jogo_pede_a_pasta_e_guarda_a_escolhida()
    {
        var kit = new FakeKit();
        var platform = new FakePlatform(folder => folder is null ? throw new WorkspaceException("Não encontrei o Stellar Blade.") : kit) { PickedFolder = "/outro/jogo" };
        var shell = new ShellViewModel(platform);

        await shell.StartAsync();
        Assert.Equal("Não encontrei o Stellar Blade.", shell.StartError);
        Assert.False(shell.IsFree);
        Assert.Empty(shell.Pages);

        await shell.ChooseGameCommand.ExecuteAsync(null);
        Assert.Null(shell.StartError);
        Assert.Equal([null, "/outro/jogo"], platform.Opened);
        Assert.Equal(["/outro/jogo"], platform.Saved);
        Assert.Equal(6, shell.Pages.Count);
    }

    [Fact]
    public async Task Mudar_a_pasta_dos_pacotes_passa_a_usar_e_guarda_a_escolhida()
    {
        var kit = new FakeKit();
        var platform = new FakePlatform(_ => kit) { PickedFolder = "/meus/pacotes" };
        var shell = new ShellViewModel(platform);
        await shell.StartAsync();
        var packages = shell.Pages.OfType<PackagesViewModel>().Single();
        shell.Page = packages;
        await packages.ShowAsync();
        Assert.StartsWith("Os pacotes gerados ficam em /saida.", packages.FolderText);

        await packages.ChangeFolderCommand.ExecuteAsync(null);

        Assert.Equal("/meus/pacotes", kit.OutputFolder);
        Assert.Equal(["/meus/pacotes"], platform.SavedOutput);
        Assert.StartsWith("Os pacotes gerados ficam em /meus/pacotes.", packages.FolderText);
        Assert.Equal("Os pacotes novos vão para /meus/pacotes. Os que já estavam em /saida ficam lá, e a tela Pacotes só os mostra se estiverem instalados.", shell.Notice?.Text);
    }

    [Fact]
    public async Task Pasta_dos_pacotes_dentro_do_jogo_e_recusada_e_nada_e_guardado()
    {
        var kit = new FakeKit();
        var platform = new FakePlatform(_ => kit) { PickedFolder = "/jogo/SB/Content/Paks/~mods" };
        var shell = new ShellViewModel(platform);
        await shell.StartAsync();

        await shell.ChangeOutputFolderAsync();

        Assert.Equal("/saida", kit.OutputFolder);
        Assert.Empty(platform.SavedOutput);
        Assert.True(shell.Notice?.IsError);
        Assert.Contains("fica dentro da pasta do jogo", shell.Notice?.Text);
    }

    [Fact]
    public async Task Erro_inesperado_vira_recado_e_vai_para_o_registro()
    {
        var platform = new FakePlatform(_ => new FakeKit());
        var shell = new ShellViewModel(platform);
        await shell.StartAsync();

        var done = await shell.RunAsync("Fazendo algo…", _ => throw new NullReferenceException("faltou um objeto"));

        Assert.False(done);
        Assert.True(shell.Notice!.IsError);
        Assert.Contains("faltou um objeto", shell.Notice.Text);
        Assert.Contains("/registro/erros.log", shell.Notice.Text);
        Assert.IsType<NullReferenceException>(Assert.Single(platform.Logged));
        Assert.False(shell.IsBusy);
    }

    [Fact]
    public async Task Erro_explicado_vira_recado_sem_registro()
    {
        var platform = new FakePlatform(_ => new FakeKit());
        var shell = new ShellViewModel(platform);
        await shell.StartAsync();

        await shell.RunAsync("Fazendo algo…", _ => throw new WorkspaceException("Feche o jogo."));

        Assert.Equal(new Notice("Feche o jogo.", IsError: true), shell.Notice);
        Assert.Empty(platform.Logged);
    }

    [Fact]
    public async Task Operacoes_que_se_cruzam_mostram_a_mais_nova_e_liberam_a_janela_no_fim()
    {
        var shell = new ShellViewModel(new FakePlatform(_ => new FakeKit()));
        await shell.StartAsync();
        var first = new TaskCompletionSource();
        var second = new TaskCompletionSource();

        var a = shell.RunAsync("Primeira", _ => first.Task);
        var b = shell.RunAsync("Segunda", _ => second.Task, canCancel: false);
        Assert.Equal("Segunda", shell.BusyText);
        Assert.False(shell.CanCancel);

        // A primeira termina antes: a janela continua ocupada com a segunda.
        first.SetResult();
        await a;
        Assert.Equal("Segunda", shell.BusyText);

        second.SetResult();
        await b;
        Assert.False(shell.IsBusy);
        Assert.True(shell.IsFree);
    }

    [Fact]
    public async Task Cancelar_interrompe_e_avisa()
    {
        var shell = new ShellViewModel(new FakePlatform(_ => new FakeKit()));
        await shell.StartAsync();

        var running = shell.RunAsync("Demorando…", cancellation => Task.Delay(Timeout.Infinite, cancellation));
        Assert.True(shell.CanCancel);
        shell.CancelRunningCommand.Execute(null);

        Assert.False(await running);
        Assert.Equal(new Notice("Cancelado.", IsError: false), shell.Notice);
        Assert.False(shell.IsBusy);
    }

    [Fact]
    public async Task Avisa_ao_abrir_que_ha_pacotes_feitos_para_outra_versao_do_jogo()
    {
        var shell = new ShellViewModel(new FakePlatform(_ => WithOldPackage()));

        await shell.StartAsync();

        Assert.Contains("1 pacote foi feito para uma versão anterior", shell.Notice!.Text);
        Assert.False(shell.Notice.IsError);
    }

    /// <summary>O recado da abertura vem depois de a primeira tela ser lida, e não pode esconder o que deu errado nela.</summary>
    [Fact]
    public async Task O_recado_da_abertura_nao_cobre_o_erro_da_primeira_tela()
    {
        var kit = WithOldPackage();
        kit.Gate = new TaskCompletionSource();
        kit.Gate.SetException(new WorkspaceException("Falta a pasta dos mods."));
        var shell = new ShellViewModel(new FakePlatform(_ => kit));

        await shell.StartAsync();

        Assert.True(shell.Notice!.IsError);
        Assert.StartsWith("Falta a pasta dos mods.\nO jogo foi atualizado, e 1 pacote foi feito para uma versão anterior.", shell.Notice.Text);
    }

    private static FakeKit WithOldPackage()
    {
        var kit = new FakeKit();
        var old = new GameBuild(new string('b', 64), new DateTimeOffset(2025, 6, 1, 0, 0, 0, TimeSpan.Zero));
        kit.Packages.Add(new GeneratedPackage("/saida/ZZ_Merged_P", Samples.Manifest("ZZ_Merged_P", PackageKind.Merge, old, "A"), IsCurrent: false, IsInstalled: false));
        return kit;
    }
}

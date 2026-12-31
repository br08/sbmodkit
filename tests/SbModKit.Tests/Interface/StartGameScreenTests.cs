using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using SbModKit.App.ViewModels;
using SbModKit.Tests.Localization;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;

namespace SbModKit.Tests.Interface;

/// <summary>O botão que abre o jogo, no rodapé de todas as telas, e a escolha do arquivo que ele abre.</summary>
public sealed class StartGameScreenTests : AllScreens
{
    private string Default => Path.Combine(_kit.Game.Root, "SB.exe");

    private Button Start => Screen.Button("Iniciar o jogo");

    private Button Choose => Screen.Find<Button>(b => AutomationProperties.GetName(b) == "Escolher o arquivo que inicia o jogo");

    [AvaloniaFact(Timeout = 60000)]
    [Triggers("ShellView", "StartGameCommand")]
    public async Task O_botao_abre_o_jogo_em_qualquer_tela_sem_mudar_nada_nele()
    {
        await OpenAsync();
        Shell.GameCheckInterval = TimeSpan.FromMilliseconds(20);
        var before = DiskMods.Snapshot(_kit.Game.Root);
        Assert.Equal("Abre o SB.exe", ToolTip.GetTip(Start));
        Screen.Save("91-iniciar-o-jogo");

        foreach (var page in Shell.Pages)
        {
            _platform!.IsGameRunning = false;
            _platform.Started.Clear();
            await ShowAsync(page);
            Screen.Click(Start);
            await Screen.WaitAsync();

            Assert.Equal([Default], _platform.Started);
            Assert.Equal("O Stellar Blade está abrindo…", Shell.Notice?.Text);
            // Até ele aparecer, outro clique não abre um segundo jogo, e a janela continua livre.
            Assert.False(Start.IsEffectivelyEnabled);
            Assert.True(Shell.IsFree);
            Screen.Click(Start);
            Assert.Single(_platform.Started);

            _platform.IsGameRunning = true;
            while (!Start.IsEffectivelyEnabled) await Screen.WaitAsync();
            Assert.Null(Shell.Notice);
        }
        Assert.Equal(before, DiskMods.Snapshot(_kit.Game.Root));
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task Com_o_jogo_aberto_nao_abre_outro()
    {
        await OpenAsync();
        _platform!.IsGameRunning = true;

        Screen.Click(Start);
        await Screen.WaitAsync();

        Assert.Empty(_platform.Started);
        Assert.Equal(new Notice("O Stellar Blade já está aberto.", IsError: false), Shell.Notice);
        Assert.True(Start.IsEffectivelyEnabled);
    }

    /// <summary>O arquivo escolhido pode não abrir o jogo: a espera acaba, e dá para tentar de novo.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Se_o_jogo_nunca_aparece_o_botao_volta_a_valer()
    {
        await OpenAsync();
        Assert.Equal(TimeSpan.FromSeconds(30), Shell.StartLimit);
        Shell.StartLimit = TimeSpan.FromMilliseconds(300);
        Shell.GameCheckInterval = TimeSpan.FromMilliseconds(20);

        Screen.Click(Start);
        await Screen.WaitAsync();
        Assert.False(Start.IsEffectivelyEnabled);
        while (!Start.IsEffectivelyEnabled) await Screen.WaitAsync();

        Assert.Null(Shell.Notice);
        Screen.Click(Start);
        await Screen.WaitAsync();
        Assert.Equal([Default, Default], _platform!.Started);
    }

    [AvaloniaFact(Timeout = 60000)]
    [Triggers("ShellView", "ChooseLauncherCommand")]
    public async Task Da_para_escolher_outro_arquivo_e_voltar_ao_do_jogo()
    {
        await OpenAsync();
        var mine = _kit.Outside("sb.bat");
        Assert.Equal("Escolher o arquivo que inicia o jogo. Agora é o SB.exe.", ToolTip.GetTip(Choose));

        // Desistir não muda nada, nem o recado que estava no alto.
        var before = Shell.Notice;
        await ChooseAsync(null);
        Assert.Null(_platform!.Launcher);
        Assert.Same(before, Shell.Notice);

        await ChooseAsync(mine);
        Assert.Equal(mine, _platform.Launcher);
        Assert.Equal($"Iniciar o jogo agora abre {mine}.", Shell.Notice?.Text);
        Assert.Equal("Abre o sb.bat", ToolTip.GetTip(Start));
        Assert.Equal("Escolher o arquivo que inicia o jogo. Agora é o sb.bat.", ToolTip.GetTip(Choose));
        Screen.Click(Start);
        await Screen.WaitAsync();
        Assert.Equal([mine], _platform.Started);

        // Escolher o do jogo é voltar ao padrão: se a pasta do jogo mudar, vale o de lá.
        await ChooseAsync(Default);
        Assert.Null(_platform.Launcher);
        Assert.Equal("Abre o SB.exe", ToolTip.GetTip(Start));
        Screen.AssertNoBindingErrors();

        async Task ChooseAsync(string? file)
        {
            _platform!.PickedLauncher = file;
            Screen.Click(Choose);
            await Screen.WaitAsync();
        }
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task A_escolha_guardada_vale_ao_abrir_a_janela()
    {
        await FillAsync();
        await OpenAsync(LanguageCollection.All, "pt-BR", open: _ =>
        {
            _platform!.Launcher = "/outro/sb.bat";
            return _kit;
        });

        Screen.Click(Start);
        await Screen.WaitAsync();
        Assert.Equal(["/outro/sb.bat"], _platform!.Started);
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task Se_nao_abre_a_janela_diz_por_que_e_o_botao_volta()
    {
        await OpenAsync();
        _platform!.StartError = new ToolchainException("MOTIVO");

        Screen.Click(Start);
        await Screen.WaitAsync();

        Assert.Equal(new Notice("MOTIVO", IsError: true), Shell.Notice);
        Assert.True(Start.IsEffectivelyEnabled);
        Assert.Empty(_platform.Logged);
    }

    private async Task OpenAsync()
    {
        await FillAsync();
        await OpenAsync(LanguageCollection.All, "pt-BR");
    }
}

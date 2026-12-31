using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SbModKit.App.ViewModels;
using SbModKit.App.Views;

namespace SbModKit.Tests.Interface;

/// <summary>
/// Reinstalar um pacote pela janela, com o mouse e com o instalador de verdade num jogo falso: o que a janela diz da
/// versão anterior é o que acontece com ela.
/// </summary>
public sealed class ReinstallScreenTests : IDisposable
{
    private const string Package = "00_Merged_P";

    private readonly DiskKit _kit = new();
    private readonly FakePlatform _platform;
    private readonly ShellViewModel _shell;
    private Screen? _screen;

    public ReinstallScreenTests()
    {
        _platform = new FakePlatform(_ => _kit);
        _shell = new ShellViewModel(_platform);
    }

    private Screen Screen => _screen!;

    /// <summary>A pasta dos pacotes, que neste teste é também a das cópias, como no teste 5 no jogo.</summary>
    private string Output => _kit.Outside("Backup");

    private string Installed => Path.Combine(_kit.Game.Mods, Package);

    public void Dispose()
    {
        _screen?.Dispose();
        _kit.Dispose();
    }

    [AvaloniaFact(Timeout = 60000)]
    [Triggers("InstallView", "ChooseBackupCommand")]
    public async Task A_copia_pedida_na_janela_fica_na_pasta_escolhida()
    {
        await OpenWithAsync("v1");
        await _shell.InstallAsync(_kit.Generate(Output, Package, "v2"));
        _platform.PickedFolder = Output;

        await ClickAsync("Guardar uma cópia em…");
        var backup = Path.Combine(Output, Package + " (2)");
        Assert.Contains($"Ao instalar, a versão anterior vai para {backup}, antes de a nova entrar.", Texts());
        Screen.Save("10-reinstalar-com-copia");
        await Screen.HoldAsync("Segure para instalar");

        Assert.Equal("v1.ucas", File.ReadAllText(Path.Combine(backup, Package + ".ucas")));
        Assert.Equal(4, Directory.GetFiles(backup).Length);
        Assert.Equal("v2.ucas", File.ReadAllText(Path.Combine(Installed, Package + ".ucas")));
        Assert.Equal($"{Package} foi instalado. A versão anterior ficou guardada em {backup}. Para voltar atrás, use Desfazer na tela Pacotes.", _shell.Notice?.Text);
        Screen.AssertNoBindingErrors();
    }

    /// <summary>
    /// A recusa aparecia só na faixa do alto, apagada atrás da janela, e dava para instalar achando que a cópia seria feita.
    /// </summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Pasta_recusada_aparece_na_janela_e_nao_deixa_perder_a_versao_anterior()
    {
        await OpenWithAsync("v1");
        await _shell.InstallAsync(_kit.Generate(Output, Package, "v2"));
        _platform.PickedFolder = Path.Combine(_kit.Game.Root, "Backup");

        await ClickAsync("Guardar uma cópia em…");

        Assert.Contains(Texts(), t => t.Contains("fica dentro da pasta do jogo. Escolha uma pasta fora dela", StringComparison.Ordinal));
        Assert.False(Screen.Button("Segure para instalar").IsEffectivelyEnabled);
        Screen.Save("11-reinstalar-pasta-recusada");

        // Desistir da caixa de escolher também não vale como escolha.
        _platform.PickedFolder = null;
        await ClickAsync("Guardar uma cópia em…");
        Assert.Contains(Texts(), t => t.StartsWith("Nenhuma pasta foi escolhida", StringComparison.Ordinal));
        Assert.False(Screen.Button("Segure para instalar").IsEffectivelyEnabled);

        _platform.PickedFolder = _kit.Outside("cópias");
        await ClickAsync("Guardar uma cópia em…");
        Assert.DoesNotContain(Texts(), t => t.Contains("pasta do jogo. Escolha", StringComparison.Ordinal) || t.StartsWith("Nenhuma pasta", StringComparison.Ordinal));
        await Screen.HoldAsync("Segure para instalar");

        Assert.Equal("v1.ucas", File.ReadAllText(Path.Combine(_kit.Outside("cópias"), Package, Package + ".ucas")));
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task Instalar_sem_guardar_so_depois_de_marcar()
    {
        await OpenWithAsync("v1");
        await _shell.InstallAsync(_kit.Generate(Output, Package, "v2"));
        Assert.False(Screen.Button("Segure para instalar").IsEffectivelyEnabled);
        Assert.Contains("Escolha onde guardar uma cópia, ou marque \"Instalar sem guardar\".", Texts());
        Screen.Save("12-reinstalar-sem-escolha");

        Screen.Click(Screen.Find<CheckBox>(c => c.Content is TextBlock { Text: "Instalar sem guardar" }));
        Assert.DoesNotContain(Texts(), t => t.StartsWith("Escolha onde guardar", StringComparison.Ordinal));
        await Screen.HoldAsync("Segure para instalar");

        Assert.Equal("v2.ucas", File.ReadAllText(Path.Combine(Installed, Package + ".ucas")));
        Assert.Equal($"{Package} foi instalado. A versão anterior foi apagada, sem cópia. Para voltar atrás, use Desfazer na tela Pacotes.", _shell.Notice?.Text);
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact(Timeout = 60000)]
    [Triggers("InstallView", "ClearBackupCommand")]
    public async Task Trocar_a_copia_por_nao_guardar_pede_o_aceite_de_novo()
    {
        await OpenWithAsync("v1");
        await _shell.InstallAsync(_kit.Generate(Output, Package, "v2"));
        Screen.Pump();
        Screen.Click(Screen.Find<CheckBox>(c => c.Content is TextBlock { Text: "Instalar sem guardar" }));
        _platform.PickedFolder = Output;
        await ClickAsync("Guardar uma cópia em…");
        Assert.True(Screen.Button("Segure para instalar").IsEffectivelyEnabled);

        await ClickAsync("Não guardar");

        Assert.False(_shell.Dialog!.AcceptsLoss);
        Assert.False(Screen.Button("Segure para instalar").IsEffectivelyEnabled);
    }

    /// <summary>
    /// O caso do teste 5 no jogo: o merge gerado de novo com as mesmas escolhas. A janela dizia que a versão instalada se
    /// perderia, oferecia desativar o próprio pacote, e desfazer o tirava do jogo.
    /// </summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Reinstalar_e_desfazer_uma_versao_igual_nao_muda_nada_no_jogo()
    {
        await OpenWithAsync("v1");
        _kit.Overlapping.Add(Samples.Mod(Package, Samples.Effects) with { Files = [.. new[] { "pak", "ucas", "utoc" }.Select(e => Path.Combine(Installed, $"{Package}.{e}"))] });
        await _shell.InstallAsync(_kit.Generate(Output, Package, "v1"));
        var dialog = _shell.Dialog!;
        Assert.False(dialog.WarnsLoss);
        Assert.Empty(dialog.Rivals);
        Assert.Equal(["00_Merged_P já está em ~mods com os mesmos arquivos de jogo: para o jogo, nada muda"], dialog.Lines.Select(l => $"{l.Mod} {l.Text}"));
        // Nem entra nem sai: a linha não tem sinal.
        Screen.Pump();
        Assert.Equal([""], Screen.All<Border>(b => b.Classes.Contains("row")).Select(Screen.SignOf));
        Assert.Contains($"A versão de {Package} instalada hoje tem os mesmos arquivos de jogo que esta. Instalar de novo não muda nada no jogo.", Texts());
        Screen.Save("13-reinstalar-igual");
        await Screen.HoldAsync("Segure para instalar");

        var (path, _) = (await _kit.FindInstallationsAsync(TestContext.Current.CancellationToken))[0];
        await _shell.RollbackAsync(path);
        Assert.Equal(["00_Merged_P continua em ~mods: a versão anterior tem os mesmos arquivos de jogo"], _shell.Dialog!.Lines.Select(l => $"{l.Mod} {l.Text}"));
        Screen.Save("14-desfazer-igual");
        await Screen.HoldAsync("Segure para desfazer");

        Assert.Equal([$"{Package}.pak", $"{Package}.ucas", $"{Package}.utoc", "manifest.json"], Directory.GetFiles(Installed).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal($"A instalação de {Package} foi desfeita. O pacote continua no jogo, porque a versão anterior tem os mesmos arquivos de jogo.", _shell.Notice?.Text);
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task Desfazer_sem_copia_da_versao_anterior_diz_que_o_pacote_saiu()
    {
        await OpenWithAsync("v1");
        await _shell.InstallAsync(_kit.Generate(Output, Package, "v2"));
        Screen.Pump();
        Screen.Click(Screen.Find<CheckBox>(c => c.Content is TextBlock { Text: "Instalar sem guardar" }));
        await Screen.HoldAsync("Segure para instalar");

        var (path, _) = (await _kit.FindInstallationsAsync(TestContext.Current.CancellationToken))[0];
        await _shell.RollbackAsync(path);
        Assert.True(_shell.Dialog!.WarnsMissing);
        await Screen.HoldAsync("Segure para desfazer");

        Assert.False(Directory.Exists(Installed));
        Assert.Equal($"A instalação de {Package} foi desfeita. A versão anterior não voltou, porque não ficou uma cópia dela, e o pacote saiu do jogo.", _shell.Notice?.Text);
    }

    /// <summary>Abre a janela com esta versão do pacote já instalada.</summary>
    private async Task OpenWithAsync(string content)
    {
        _screen = new Screen(_shell);
        await _shell.StartAsync();
        await _shell.InstallAsync(_kit.Generate(Output, Package, content));
        await Screen.HoldAsync("Segure para instalar");
        Assert.Null(_shell.Dialog);
        Assert.Equal(4, Directory.GetFiles(Installed).Length);
    }

    /// <summary>Clica no botão e espera a operação terminar, o que inclui o que roda fora da interface.</summary>
    private async Task ClickAsync(string button)
    {
        Screen.Pump();
        Screen.Click(Screen.Button(button));
        do
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
        while (_shell.IsBusy);
        Screen.Pump();
    }

    /// <summary>Os textos que se leem na janela de confirmação, sem os da tela atrás dela.</summary>
    private List<string> Texts()
    {
        Screen.Pump();
        return [.. Screen.Find<InstallView>().GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "")];
    }
}

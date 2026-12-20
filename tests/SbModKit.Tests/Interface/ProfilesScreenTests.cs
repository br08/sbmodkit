using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using SbModKit.App.ViewModels;
using SbModKit.Install;
using SbModKit.Tests.Support;

namespace SbModKit.Tests.Interface;

/// <summary>Os perfis pela janela, com o mouse e o teclado, e com o instalador de verdade num jogo falso.</summary>
public sealed class ProfilesScreenTests : IDisposable
{
    private readonly DiskKit _kit = new();
    private readonly ShellViewModel _shell;
    private Screen? _screen;

    public ProfilesScreenTests() => _shell = new ShellViewModel(new FakePlatform(_ => _kit));

    private Screen Screen => _screen!;

    private ProfilesViewModel Page => _shell.Pages.OfType<ProfilesViewModel>().Single();

    public void Dispose()
    {
        _screen?.Dispose();
        _kit.Dispose();
    }

    /// <summary>O critério de aceite, pela tela: guardar, trocar e voltar deixa tudo como era.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Guardar_trocar_e_voltar_pela_janela_deixa_tudo_como_era()
    {
        Add("Cabelo/Azul_P", "a");
        Add("Trajes/Longo_P", "b");
        Add("Trajes/Curto_P", "c");
        await OpenAsync();
        Assert.Contains("3 mods ligados agora. Este conjunto não está guardado em nenhum perfil.", Texts());
        Assert.False(Screen.Button("Guardar o conjunto de agora").IsEffectivelyEnabled);
        Screen.Save("20-perfis-vazio");

        await SaveAsync("Combate");
        var fight = DiskMods.Snapshot(_kit.Game.Mods);
        Assert.Contains("3 mods ligados agora, como no perfil Combate.", Texts());
        Assert.Contains("Em uso", Texts());
        Assert.Equal("Os mods ligados agora estão guardados no perfil Combate.", _shell.Notice?.Text);

        // O usuário monta outro conjunto à mão.
        foreach (var file in Directory.GetFiles(Path.Combine(_kit.Game.Mods, "Trajes"))) File.Delete(file);
        Directory.Delete(Path.Combine(_kit.Game.Mods, "Trajes"));
        Add("Trajes/Longo_P", "b", "~mods_disabled");
        Add("Trajes/Curto_P", "c", "~mods_disabled");
        Add("Foto/Filtro_P", "d");
        await Page.ReloadCommand.ExecuteAsync(null);
        await SaveAsync("Fotos");
        var photos = DiskMods.Snapshot(_kit.Game.Mods);
        Assert.Contains("Trocar para ele: 2 entram, 1 sai.", Texts());

        await ClickAsync("Trocar…");
        Assert.Contains("Trocar para o perfil Combate", Texts());
        Assert.Contains("2 mods passam a valer", Texts());
        Assert.Contains("Curto_P, Longo_P", Texts());
        Assert.Contains("1 mod deixa de valer", Texts());
        // O de agora é o Fotos: não há o que oferecer guardar.
        Assert.False(_shell.SwitchDialog!.OffersSave);
        Assert.False(Screen.Button("Trocar").IsEffectivelyEnabled);
        Screen.Save("21-trocar-de-perfil");
        CloseGame();
        await ClickAsync("Trocar");

        Assert.Null(_shell.SwitchDialog);
        Assert.Equal(fight, DiskMods.Snapshot(_kit.Game.Mods));
        Assert.Equal("Os mods ligados agora são os do perfil Combate. Para voltar atrás, use Desfazer na tela Perfis.", _shell.Notice?.Text);
        Assert.Contains("3 mods ligados agora, como no perfil Combate.", Texts());
        Screen.Save("22-perfis-depois-da-troca");

        await ClickAsync("Trocar…");
        CloseGame();
        await ClickAsync("Trocar");
        Assert.Equal(photos, DiskMods.Snapshot(_kit.Game.Mods));
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task Sem_o_conjunto_guardado_a_janela_oferece_guardar_e_a_ultima_troca_se_desfaz()
    {
        Add("A_P", "a");
        await OpenAsync();
        await SaveAsync("Um");
        Add("B_P", "b");
        var before = DiskMods.Snapshot(_kit.Game.Paks);
        await Page.ReloadCommand.ExecuteAsync(null);

        await ClickAsync("Trocar…");
        Assert.True(_shell.SwitchDialog!.OffersSave);
        Screen.Save("23-trocar-sem-guardar");
        // O nome de outro perfil não passa por cima dele, e o motivo aparece na janela.
        Type("Nome para o conjunto de agora", "um");
        await ClickAsync("Guardar antes");
        Assert.True(_shell.SwitchDialog.OffersSave);
        Assert.Equal(2, Texts().Count(t => t == "Já existe um perfil chamado Um."));
        Type("Nome para o conjunto de agora", "Dois");
        await ClickAsync("Guardar antes");
        Assert.False(_shell.SwitchDialog.OffersSave);
        Assert.Equal(["Dois", "Um"], Page.Profiles.Select(p => p.Name));
        CloseGame();
        await ClickAsync("Trocar");
        Assert.False(File.Exists(Path.Combine(_kit.Game.Mods, "B_P.pak")));

        Screen.Button("Desfazer…");
        await ClickAsync("Desfazer…");
        Assert.Contains("Desfazer a troca de perfil", Texts());
        CloseGame();
        await ClickAsync("Desfazer");
        Assert.Equal(before, DiskMods.Snapshot(_kit.Game.Paks));
        Assert.Equal("A troca foi desfeita: os mods estão como antes dela.", _shell.Notice?.Text);
        Assert.False(Page.HasLastSwitch);
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task Esc_fecha_a_janela_sem_mexer_em_nada()
    {
        Add("A_P", "a");
        await OpenAsync();
        await SaveAsync("Um");
        Add("B_P", "b");
        await Page.ReloadCommand.ExecuteAsync(null);
        var before = DiskMods.Snapshot(_kit.Game.Paks);
        await ClickAsync("Trocar…");
        Assert.False(_shell.IsFree);

        Screen.Window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Screen.Pump();

        Assert.Null(_shell.SwitchDialog);
        Assert.True(_shell.IsFree);
        Assert.Equal(before, DiskMods.Snapshot(_kit.Game.Paks));
    }

    /// <summary>Um arquivo em uso no meio da troca: nada muda, e o motivo aparece na própria janela.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Troca_que_falha_devolve_tudo_e_diz_por_que_na_janela()
    {
        Add("A_P", "a");
        await OpenAsync();
        await SaveAsync("Um");
        Add("B_P", "b");
        await Page.ReloadCommand.ExecuteAsync(null);
        await ClickAsync("Trocar…");
        var target = _shell.SwitchDialog!.FilesText.Split('\n')[^1].Split("→")[1].Trim();
        Directory.CreateDirectory(_kit.Game.DisabledMods);
        File.WriteAllText(Path.Combine(_kit.Game.Paks, target), "outro");
        var before = DiskMods.Snapshot(_kit.Game.Paks);

        CloseGame();
        await ClickAsync("Trocar");

        Assert.NotNull(_shell.SwitchDialog);
        Assert.Contains("falhou e foi desfeita", _shell.SwitchDialog.Notice?.Text);
        Assert.Equal(before, DiskMods.Snapshot(_kit.Game.Paks));
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task Mudar_o_nome_guardar_por_cima_e_apagar()
    {
        Add("A_P", "a");
        await OpenAsync();
        await SaveAsync("Um");

        await ClickAsync("Mudar o nome");
        Type("Nome novo do perfil", "Básico");
        Screen.Save("24-mudar-o-nome");
        await ClickAsync("Guardar o nome");
        Assert.Equal(["Básico"], Page.Profiles.Select(p => p.Name));

        Add("B_P", "b");
        Type("Nome do perfil", "básico");
        Assert.Contains("Já existe um perfil chamado Básico.", Texts());
        Assert.False(Screen.Button("Guardar o conjunto de agora").IsEffectivelyEnabled);
        Screen.Click(Screen.Find<CheckBox>(c => c.Content is "Guardar por cima dele"));
        await ClickAsync("Guardar o conjunto de agora");
        Assert.Contains("2 mods ligados agora, como no perfil básico.", Texts());

        await ClickAsync("Apagar");
        Assert.Contains("Apagar este perfil? Os mods ficam onde estão.", Texts());
        await ClickAsync("Não apagar");
        Assert.Single(Page.Profiles);
        await ClickAsync("Apagar");
        await ClickAsync("Apagar o perfil");
        Assert.Empty(Page.Profiles);
        Assert.Equal(2, DiskMods.Scan(_kit.Game).Count);
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task Mods_que_faltam_ou_mudaram_aparecem_na_lista_e_na_troca()
    {
        Add("Cabelo/Azul_P", "a");
        Add("Traje_P", "b");
        Add("Dano_P", "c");
        await OpenAsync();
        await SaveAsync("Antigo");
        foreach (var file in Directory.GetFiles(_kit.Game.Mods, "*", SearchOption.AllDirectories)) File.Delete(file);
        File.WriteAllText(Path.Combine(_kit.Game.Mods, "Cabelo", "Azul_P.zip"), "zip");
        Add("Traje_P", "b2", "~mods_disabled");
        Add("Outro_P", "d");
        await Page.ReloadCommand.ExecuteAsync(null);

        Assert.Contains("Faltam 2 mods: Azul_P, Dano_P.", Texts());
        Assert.Contains("1 mod foi atualizado desde que ele foi guardado: Traje_P.", Texts());
        Screen.Save("25-perfil-com-diferencas");
        await ClickAsync("Trocar…");
        Assert.Contains($"Azul_P só aparece compactado, em {Path.Combine("~mods", "Cabelo", "Azul_P.zip")}. A troca não extrai arquivos: se quiser o mod, extraia-o antes.", Texts());
        Assert.Contains("Dano_P não está mais em ~mods nem em ~mods_disabled. A troca é feita sem ele.", Texts());
        Assert.Contains("1 mod foi atualizado depois que o perfil foi guardado, e vale a versão de agora: Traje_P.", Texts());
        Screen.Window.RequestedThemeVariant = ThemeVariant.Dark;
        Screen.Save("26-trocar-com-diferencas");
        CloseGame();
        await ClickAsync("Trocar");
        Assert.True(Assert.Single(Page.Profiles).IsInUse);
        Assert.False(Page.Profiles[0].CanUse);
        Screen.AssertNoBindingErrors();
    }

    /// <summary>Um perfil antigo, de que quase tudo sumiu: um aviso com todos, e não um para cada.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Muitos_mods_faltando_cabem_num_aviso_e_o_conjunto_de_agora_e_o_do_perfil_com_diferencas()
    {
        for (var i = 0; i < 4; i++) Add($"Trajes/T{i}_P", $"t{i}");
        Add("Fica_P", "f");
        await OpenAsync();
        await SaveAsync("Antigo");
        foreach (var file in Directory.GetFiles(Path.Combine(_kit.Game.Mods, "Trajes"))) File.Delete(file);
        await Page.ReloadCommand.ExecuteAsync(null);
        Assert.Contains("1 mod ligado agora, como no perfil Antigo, com as diferenças que aparecem nele.", Texts());

        File.WriteAllText(Path.Combine(_kit.Game.Mods, "Trajes", "T0_P.zip"), "");
        File.WriteAllText(Path.Combine(_kit.Game.Mods, "Trajes", "T1_P.zip"), "");
        Add("Outro_P", "o");
        await Page.ReloadCommand.ExecuteAsync(null);
        await ClickAsync("Trocar…");
        var zip = Path.Combine("~mods", "Trajes", "T");
        Assert.Equal(
            [
                $"2 mods só aparecem compactados: T0_P ({zip}0_P.zip), T1_P ({zip}1_P.zip). A troca não extrai arquivos: se quiser os mods, extraia-os antes.",
                "2 mods não estão mais em ~mods nem em ~mods_disabled, e a troca é feita sem eles: T2_P, T3_P.",
            ],
            _shell.SwitchDialog!.Notes);
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task Mod_arrastado_para_mods_disabled_sem_mudar_o_nome_vira_aviso()
    {
        Add("Cabelo/A_P", "a");
        Add("B_P", "b");
        await OpenAsync();
        Directory.CreateDirectory(_kit.Game.DisabledMods);
        Directory.Move(Path.Combine(_kit.Game.Mods, "Cabelo"), Path.Combine(_kit.Game.DisabledMods, "Cabelo"));
        await Page.ReloadCommand.ExecuteAsync(null);

        Assert.Contains("1 mod está em ~mods_disabled sem .disabled no fim do nome dos arquivos, e o jogo provavelmente ainda o carrega: A_P.", Texts());
        Screen.AssertNoBindingErrors();
    }

    private void Add(string id, string content, string root = "~mods") => DiskMods.Add(_kit.Game, id, content, root);

    private async Task OpenAsync()
    {
        _screen = new Screen(_shell);
        await _shell.StartAsync();
        _shell.Page = Page;
        await WaitAsync();
    }

    private async Task SaveAsync(string name)
    {
        Type("Nome do perfil", name);
        await ClickAsync("Guardar o conjunto de agora");
    }

    /// <summary>Troca o texto de um campo, pelo teclado.</summary>
    private void Type(string field, string text)
    {
        Screen.Pump();
        var box = Screen.Find<TextBox>(t => AutomationProperties.GetName(t) == field);
        Screen.Click(box);
        box.SelectAll();
        Screen.Window.KeyTextInput(text);
        Screen.Pump();
    }

    private void CloseGame()
    {
        Screen.Pump();
        Screen.Click(Screen.Find<CheckBox>(c => c.Content is "O jogo está fechado"));
    }

    private Task ClickAsync(string button)
    {
        Screen.Pump();
        Screen.Click(Screen.Button(button));
        return WaitAsync();
    }

    private async Task WaitAsync()
    {
        do
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
        while (_shell.IsBusy);
        Screen.Pump();
    }

    private List<string> Texts()
    {
        Screen.Pump();
        return [.. Screen.All<TextBlock>().Select(t => t.Text ?? "")];
    }
}

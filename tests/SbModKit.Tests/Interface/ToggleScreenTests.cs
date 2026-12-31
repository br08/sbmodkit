using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SbModKit.App.ViewModels;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Merge;
using SbModKit.Tests.Support;
using SbModKit.Workspace;

namespace SbModKit.Tests.Interface;

/// <summary>Ligar e desligar mods pela janela, com o mouse, e com o instalador de verdade num jogo falso.</summary>
public sealed class ToggleScreenTests : IDisposable
{
    private readonly DiskKit _kit = new();
    private readonly FakePlatform _platform;
    private readonly ShellViewModel _shell;
    private Screen? _screen;

    public ToggleScreenTests()
    {
        _platform = new FakePlatform(_ => _kit);
        _shell = new ShellViewModel(_platform);
    }

    private Screen Screen => _screen!;

    private ModsViewModel Page => _shell.Pages.OfType<ModsViewModel>().Single();

    public void Dispose()
    {
        _screen?.Dispose();
        _kit.Dispose();
    }

    /// <summary>O critério de aceite: desligar e religar pela tela deixa <c>~mods</c> igual, com plano e confirmação.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Desligar_e_religar_pela_janela_deixa_mods_igual_byte_a_byte()
    {
        Costumes();
        Directory.CreateDirectory(Path.Combine(_kit.Game.Mods, "Vazia"));
        File.WriteAllText(Path.Combine(_kit.Game.Mods, "Pele", "Leia-me.txt"), "oi");
        await OpenAsync();
        var before = DiskMods.Snapshot(_kit.Game.Mods);

        foreach (var name in (string[])["Pele_P", "Longo_P", "Solto_P"])
        {
            Select(name);
            await FlipAsync(isOn: false);
            // Só a pele, de que os trajes dependem, tem o que avisar.
            if (name == "Pele_P")
            {
                Assert.Contains($"Desligar o {name}", Texts());
                // Até aqui, só o plano: nada mudou.
                Assert.Equal(before, DiskMods.Snapshot(_kit.Game.Mods));
                await Screen.HoldAsync("Segure para desligar");
            }

            Assert.Null(_shell.SwitchDialog);
            Assert.Equal($"O {name} foi desligado. Para voltar atrás, ligue-o na tela Mods, ou use Desfazer na tela Perfis.", _shell.Notice?.Text);
            Assert.DoesNotContain(DiskMods.Scan(_kit.Game), m => m.Enabled && m.Name == name);
            // O mod continua aberto, agora como desligado.
            Assert.Equal((name, true), (Page.Detail!.Item.Name, Page.Detail.Item.IsOff));

            await FlipAsync(isOn: true);
            Assert.Equal($"O {name} foi ligado. Para voltar atrás, desligue-o na tela Mods, ou use Desfazer na tela Perfis.", _shell.Notice?.Text);
            Assert.Equal(before, DiskMods.Snapshot(_kit.Game.Mods));
        }
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task Com_o_jogo_aberto_a_janela_avisa_e_nada_muda_ate_ele_fechar()
    {
        const string Warning = "O Stellar Blade está aberto, e nada foi mudado. Feche o jogo e confirme de novo.";
        Costumes();
        await OpenAsync();
        var before = DiskMods.Snapshot(_kit.Game.Paks);
        Select("Pele_P");
        _platform.IsGameRunning = true;

        await FlipAsync(isOn: false);
        Assert.DoesNotContain(Warning, Texts());
        await Screen.HoldAsync("Segure para desligar");
        // Só na janela: a faixa do alto ficaria na tela depois de desistir.
        Assert.Single(Texts(), Warning);
        Assert.Equal(before, DiskMods.Snapshot(_kit.Game.Paks));
        Screen.Save("36-desligar-com-o-jogo-aberto");
        await ClickAsync("Agora não");
        Assert.DoesNotContain(Warning, Texts());

        await FlipAsync(isOn: false);
        await Screen.HoldAsync("Segure para desligar");
        Assert.Single(Texts(), Warning);
        _platform.IsGameRunning = false;
        await Screen.HoldAsync("Segure para desligar");
        Assert.Null(_shell.SwitchDialog);
        Assert.DoesNotContain(DiskMods.Scan(_kit.Game), m => m.Enabled && m.Name == "Pele_P");
        Screen.AssertNoBindingErrors();
    }
    /// <summary>Sem nada a avisar, a chave basta: nenhuma janela aparece, e a mudança se desfaz como as outras.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Sem_aviso_nem_conflito_a_chave_muda_o_mod_na_hora()
    {
        Costumes();
        await OpenAsync();
        var before = DiskMods.Snapshot(_kit.Game.Mods);
        var dialogs = 0;
        _shell.PropertyChanged += (_, e) => dialogs += e.PropertyName == nameof(ShellViewModel.SwitchDialog) && _shell.SwitchDialog is not null ? 1 : 0;
        Select("Solto_P");

        await FlipAsync(isOn: false);
        Assert.Equal(["Curto_P", "Longo_P", "Pele_P"], DiskMods.Scan(_kit.Game).Where(m => m.Enabled).Select(m => m.Name).Order());
        Assert.Equal((true, false), (_shell.IsFree, Power.IsChecked));
        Assert.Contains("O Solto_P foi desligado. Para voltar atrás, ligue-o na tela Mods, ou use Desfazer na tela Perfis.", Texts());
        Screen.Save("41-desligado-na-hora");
        await FlipAsync(isOn: true);
        Assert.Equal(before, DiskMods.Snapshot(_kit.Game.Mods));
        Assert.True(Power.IsChecked);
        Assert.Equal(0, dialogs);

        // Desfazer continua pedindo a confirmação.
        _shell.Page = _shell.Pages.OfType<ProfilesViewModel>().Single();
        await WaitAsync();
        await ClickAsync("Desfazer…");
        await Screen.HoldAsync("Segure para desfazer");
        Assert.DoesNotContain(DiskMods.Scan(_kit.Game), m => m.Enabled && m.Name == "Solto_P");
        Screen.AssertNoBindingErrors();
    }

    /// <summary>Ler os perfis leva mais de um segundo no Windows: a tela fica livre enquanto isso, também para outra chave.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task O_topo_e_lido_depois_da_mudanca_sem_segurar_a_tela()
    {
        Costumes();
        await OpenAsync();
        Assert.Equal(4, _shell.Status?.On);
        var reads = _kit.ProfileReads;
        var gate = new TaskCompletionSource();
        _kit.ProfilesGate = gate.Task;

        Select("Solto_P");
        await FlipAsync(isOn: false);
        Assert.Equal((true, false), (_shell.IsFree, _shell.StatusReading.IsCompleted));
        // A leitura dá a vez à outra mudança e recomeça depois dela.
        Select("Curto_P");
        await FlipAsync(isOn: false);
        Assert.True(_shell.IsFree);
        // Desistir numa confirmação não perde a leitura que ela interrompeu.
        Select("Pele_P");
        await FlipAsync(isOn: false);
        await ClickAsync("Agora não");
        Assert.False(_shell.StatusReading.IsCompleted);

        gate.SetResult();
        await _shell.StatusReading;
        Assert.Equal(2, _shell.Status?.On);
        // As interrompidas não continuam por trás: no kit de verdade, cada uma faria a mudança seguinte esperar.
        await Task.Delay(300, TestContext.Current.CancellationToken);
        Assert.Equal(reads + 1, _kit.ProfileReads);
        Assert.Equal((null, false), (_shell.BusyText, _shell.Notice?.IsError ?? false));
        Screen.AssertNoBindingErrors();
    }

    /// <summary>O cartão de andamento piscaria por uma fração de segundo. Ele só aparece se a mudança demora, e a tela fica presa desde o começo.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task O_andamento_so_aparece_se_a_mudanca_demora()
    {
        Costumes();
        await OpenAsync();
        Select("Solto_P");
        var gate = new TaskCompletionSource<bool>();
        _platform.Running = gate.Task;

        Screen.Click(Power);
        Screen.Pump();
        Assert.Equal((true, true), (_shell.IsBusy, _shell.IsQuick));
        Assert.Empty(Screen.All<ProgressBar>(b => b.IsIndeterminate && b.IsEffectivelyVisible));
        // Por baixo, nada recebe o clique.
        Screen.Click(Screen.Button("Apagar…"));
        Assert.Null(_shell.DeleteDialog);

        for (var i = 0; i < 200 && _shell.IsQuick; i++) await Task.Delay(20, TestContext.Current.CancellationToken);
        Screen.Pump();
        Assert.Contains("Desligando o mod…", Texts());
        Assert.Single(Screen.All<ProgressBar>(b => b.IsIndeterminate && b.IsEffectivelyVisible));

        gate.SetResult(false);
        await WaitAsync();
        Assert.Equal((false, false), (_shell.IsQuick, Power.IsChecked));
        Screen.AssertNoBindingErrors();
    }

    /// <summary>O outro parece desligado, mas o jogo ainda o carrega: a mudança não é só do mod da chave.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Ligar_contra_um_mod_que_o_jogo_ainda_carrega_pede_confirmacao()
    {
        Add("A/Entra_P", "a", ("/Game/X", 5));
        Add("B/Outro_P", "b", ("/Game/X", 5));
        Directory.CreateDirectory(_kit.Game.DisabledMods);
        foreach (var name in new[] { "A", "B" }) Directory.Move(Path.Combine(_kit.Game.Mods, name), Path.Combine(_kit.Game.DisabledMods, name));
        await OpenAsync();
        var before = DiskMods.Snapshot(_kit.Game.Paks);
        Select("Entra_P");
        await FlipAsync(isOn: true);
        Assert.NotNull(_shell.SwitchDialog);
        Assert.Equal(before, DiskMods.Snapshot(_kit.Game.Paks));
        await Screen.HoldAsync("Segure para ligar");
        Assert.Contains(DiskMods.Scan(_kit.Game), m => m.Enabled && m.Name == "Entra_P");
        Screen.AssertNoBindingErrors();
    }

    /// <summary>Não há janela de confirmação para dizer por quê: o aviso fica no alto, e a chave volta.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Sem_confirmacao_o_jogo_aberto_tambem_impede_a_mudanca()
    {
        const string Warning = "O Stellar Blade está aberto, e nada foi mudado. Feche o jogo e tente de novo.";
        Costumes();
        await OpenAsync();
        var before = DiskMods.Snapshot(_kit.Game.Paks);
        Select("Solto_P");
        _platform.IsGameRunning = true;

        await FlipAsync(isOn: false);
        Assert.Single(Texts(), Warning);
        Assert.True(_shell.Notice?.IsError);
        Assert.Equal((true, true), (_shell.IsFree, Power.IsChecked));
        Assert.Equal(before, DiskMods.Snapshot(_kit.Game.Paks));

        _platform.IsGameRunning = false;
        await FlipAsync(isOn: false);
        Assert.DoesNotContain(Warning, Texts());
        Assert.False(Power.IsChecked);
        Assert.DoesNotContain(DiskMods.Scan(_kit.Game), m => m.Enabled && m.Name == "Solto_P");
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task Sem_confirmacao_uma_falha_no_meio_devolve_tudo_e_a_chave()
    {
        Costumes();
        await OpenAsync();
        Select("Solto_P");
        // Alguém põe um arquivo no lugar entre o plano e a mudança.
        _platform.WhenAsked = () => DiskMods.Add(_kit.Game, "Solto_P", "outro", "~mods_disabled");

        await FlipAsync(isOn: false);

        Assert.Null(_shell.SwitchDialog);
        Assert.Contains("falhou e foi desfeita", _shell.Notice?.Text);
        Assert.True(Power.IsChecked);
        Assert.Contains(DiskMods.Scan(_kit.Game), m => m.Enabled && m.Name == "Solto_P" && m.Fingerprint == "solto");
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task Os_avisos_aparecem_antes_de_confirmar_e_desfazer_fica_na_tela_de_perfis()
    {
        Costumes();
        await OpenAsync();
        var before = DiskMods.Snapshot(_kit.Game.Paks);

        Select("Pele_P");
        Screen.Save("30-mod-ligado");
        await FlipAsync(isOn: false);
        Assert.Contains("2 mods que continuam ligados usam arquivos do Pele_P que o jogo não tem: Curto_P e Longo_P. Sem eles, podem aparecer com defeito.", Texts());
        Assert.False(_shell.SwitchDialog!.OffersSave);
        Assert.Empty(_shell.SwitchDialog.Groups);
        Assert.Contains(Texts(), t => t.StartsWith("Nenhum arquivo é apagado: o mod desligado vai para ~mods_disabled", StringComparison.Ordinal));
        Screen.Save("31-desligar-com-aviso");
        await Screen.HoldAsync("Segure para desligar");
        Assert.Single(Texts(), t => t.StartsWith("desligado · ", StringComparison.Ordinal));
        Screen.Save("32-mod-desligado");

        // Sem a pele, ligar um traje diz do que ele precisa.
        Select("Curto_P");
        await FlipAsync(isOn: false);
        Assert.Null(_shell.SwitchDialog);
        await FlipAsync(isOn: true);
        Assert.Equal(["O Curto_P usa arquivos do Pele_P, que está desligado. Ligue também o Pele_P, ou o Curto_P pode aparecer com defeito."], _shell.SwitchDialog!.Notes);
        Screen.Save("33-ligar-com-aviso");
        Screen.AssertDark();
        Screen.Window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Screen.Pump();
        Assert.Null(_shell.SwitchDialog);

        // Na tela Perfis, a última mudança se desfaz como uma troca.
        _shell.Page = _shell.Pages.OfType<ProfilesViewModel>().Single();
        await WaitAsync();
        Assert.Contains("Última mudança", Texts());
        Assert.Contains(Texts(), t => t.StartsWith("O Curto_P foi desligado, em ", StringComparison.Ordinal));
        Screen.Save("34-ultima-mudanca");
        await ClickAsync("Desfazer…");
        Assert.Contains("Desfazer a última mudança", Texts());
        Assert.Contains("1 mod passa a valer", Texts());
        await Screen.HoldAsync("Segure para desfazer");
        Assert.Equal("A mudança foi desfeita: os mods estão como antes dela.", _shell.Notice?.Text);
        await ClickAsync("Desfazer…");
        await Screen.HoldAsync("Segure para desfazer");
        Assert.Equal(before, DiskMods.Snapshot(_kit.Game.Paks));
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task Falha_no_meio_devolve_tudo_e_o_plano_que_nao_da_vira_erro()
    {
        Costumes();
        await OpenAsync();
        Select("Pele_P");
        await FlipAsync(isOn: false);
        // Alguém põe um arquivo no lugar com a janela aberta.
        DiskMods.Add(_kit.Game, "Pele/Pele_P", "outro", "~mods_disabled");
        var before = DiskMods.Snapshot(_kit.Game.Paks);
        await Screen.HoldAsync("Segure para desligar");
        Assert.NotNull(_shell.SwitchDialog);
        Assert.Contains("falhou e foi desfeita", _shell.SwitchDialog.Notice?.Text);
        Assert.Equal(before, DiskMods.Snapshot(_kit.Game.Paks));
        await ClickAsync("Agora não");

        // Ligar a outra versão é recusado enquanto esta está no lugar dela.
        Page.Filter = 6;
        Screen.Pump();
        Assert.Equal(["Pele_P"], Page.Items.Select(i => i.Name));
        Select("Pele_P");
        Assert.True(Page.Detail!.Item.IsOff);
        await FlipAsync(isOn: true);
        Assert.Null(_shell.SwitchDialog);
        // Recusado: a chave volta para como o mod está.
        Assert.False(Power.IsChecked);
        Assert.StartsWith("Não dá para ligar o Pele_P: já existe outro arquivo em", _shell.Notice?.Text);

        // O mod saiu da pasta depois que a lista foi lida.
        Page.Filter = 0;
        Select("Longo_P");
        foreach (var file in Directory.GetFiles(Path.Combine(_kit.Game.Mods, "Trajes"), "Longo_P*")) File.Delete(file);
        await FlipAsync(isOn: false);
        Assert.Equal("O Longo_P não está mais onde estava. Leia os mods de novo.", _shell.Notice?.Text);
    }

    /// <summary>Um mod que o usuário arrastou para <c>~mods_disabled</c> sem mudar o nome: o jogo ainda o carrega.</summary>
    [AvaloniaFact(Timeout = 60000)]
    [Triggers("ModDetailView", "TurnOffForGoodCommand")]
    public async Task Mod_que_o_jogo_ainda_carrega_pode_ser_ligado_ou_desligado_de_vez()
    {
        Costumes();
        Directory.CreateDirectory(_kit.Game.DisabledMods);
        foreach (var file in Directory.GetFiles(_kit.Game.Mods, "Solto_P*")) File.Move(file, Path.Combine(_kit.Game.DisabledMods, Path.GetFileName(file)));
        await OpenAsync();
        Select("Solto_P");
        Assert.False(Power.IsChecked);
        await ClickAsync("Desligar de vez…");
        Assert.Equal(["Solto_P.pak.disabled", "Solto_P.ucas.disabled", "Solto_P.utoc.disabled"], Directory.GetFiles(_kit.Game.DisabledMods).Select(Path.GetFileName).Order());
        Assert.Empty(Buttons("Desligar de vez…"));

        await FlipAsync(isOn: true);
        Assert.Equal(["Solto_P.pak", "Solto_P.ucas", "Solto_P.utoc"], Directory.GetFiles(_kit.Game.Mods, "Solto_P*").Select(Path.GetFileName).Order());
        Assert.True(Power.IsChecked);
        Assert.Empty(Buttons("Desligar de vez…"));
    }

    /// <summary>A chave fica onde o usuário a pôs enquanto ele lê o plano, e volta sozinha se nada mudar.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Desistir_devolve_a_chave_ao_estado_do_mod()
    {
        Costumes();
        await OpenAsync();
        var before = DiskMods.Snapshot(_kit.Game.Paks);
        Select("Pele_P");

        // Mais de uma vez: a chave que voltou tem que funcionar de novo.
        for (var i = 0; i < 2; i++)
        {
            await FlipAsync(isOn: false);
            Assert.NotNull(_shell.SwitchDialog);
            Assert.False(Power.IsChecked);
            await ClickAsync("Agora não");
            Assert.True(Power.IsChecked);
        }

        // Pela bolinha, clicada e arrastada, que o controle trata à parte.
        var knob = Screen.Find<Control>(c => c.Name == "PART_MovingKnobs" && ReferenceEquals(c.TemplatedParent, Power));
        Screen.Click(knob);
        await WaitAsync();
        Assert.Equal((true, false), (_shell.SwitchDialog is not null, Power.IsChecked));
        await ClickAsync("Agora não");
        Assert.True(Power.IsChecked);
        var from = knob.TranslatePoint(new Point(knob.Bounds.Width / 2, knob.Bounds.Height / 2), Screen.Window)!.Value;
        Screen.Window.MouseMove(from);
        Screen.Window.MouseDown(from, MouseButton.Left);
        Screen.Window.MouseMove(from - new Point(10, 0));
        Screen.Window.MouseMove(from - new Point(40, 0));
        Screen.Window.MouseUp(from - new Point(40, 0), MouseButton.Left);
        await WaitAsync();
        Assert.Equal((true, false), (_shell.SwitchDialog is not null, Power.IsChecked));
        await ClickAsync("Agora não");
        Assert.True(Power.IsChecked);

        // Pelo teclado, com Esc para desistir.
        Power.Focus();
        Screen.Window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
        Screen.Window.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
        await WaitAsync();
        Assert.Equal((true, false), (_shell.SwitchDialog is not null, Power.IsChecked));
        Screen.Window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        await WaitAsync();
        Assert.Equal((true, true), (_shell.SwitchDialog is null, Power.IsChecked));

        // Passar para outro mod não mexe em nenhum dos dois.
        Select("Longo_P");
        Assert.True(Power.IsChecked);
        Assert.Null(_shell.SwitchDialog);
        Assert.Equal(before, DiskMods.Snapshot(_kit.Game.Paks));
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact]
    public async Task So_os_paks_de_mods_tem_a_chave_e_os_avisos_acompanham_o_mod()
    {
        using var kit = new DiskKit();
        var on = Samples.Mod("Um_P");
        kit.Mods.AddRange([on, Samples.Script("UE4SS/Teleport"), on with { Id = "LogicMods/Sprint", Name = "Sprint", Fingerprint = "l", Kind = ModKind.LogicMod },
            on with { Id = "Meio_P", Name = "Meio_P", Fingerprint = "m", Enabled = false, EnabledSource = Message.Raw("trio incompleto"), Files = [on.Files[0], on.Files[1]] }]);
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        await shell.StartAsync();
        var mods = (ModsViewModel)shell.Page!;
        Assert.Equal(["Um_P"], mods.Items.Where(i => i.CanToggle).Select(i => i.Name));
        foreach (var (tab, name) in new[] { (1, "Sprint"), (2, "Teleport") })
        {
            mods.Tab = tab;
            Assert.Equal((name, false), (Assert.Single(mods.Items).Name, mods.Items[0].CanToggle));
        }
        var loose = new ModItem(on with { Enabled = false, EnabledSource = ModPackage.NotInstalled });
        Assert.Equal((false, false), (loose.CanToggle, loose.IsTurnedOff));

        var detail = new ModDetailViewModel(shell, kit, new ModItem(on, 0, ["o jogo ainda o carrega", "outro"]));
        detail.Warnings.Add("uma célula malformada");
        detail.Item = new ModItem(on, 0, ["novo"]);
        Assert.Equal(["novo", "uma célula malformada"], detail.Warnings);
    }

    /// <summary>A pasta muda quando o mod é desligado, e o botão acompanha.</summary>
    [AvaloniaFact(Timeout = 60000)]
    [Triggers("ModDetailView", "ShowFolderCommand")]
    public async Task Abrir_a_pasta_mostra_onde_o_mod_esta_agora()
    {
        Costumes();
        await OpenAsync();
        Select("Curto_P");
        await ClickAsync("Abrir a pasta");
        Assert.Equal([Path.Combine(_kit.Game.Mods, "Trajes")], _platform.Shown);

        await FlipAsync(isOn: false);
        await ClickAsync("Abrir a pasta");

        Assert.Equal(Path.GetDirectoryName(Assert.Single(Directory.GetFiles(_kit.Game.DisabledMods, "Curto_P.pak*", SearchOption.AllDirectories))), _platform.Shown[^1]);
        Assert.Equal(2, _platform.Shown.Count);
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact]
    public async Task Um_mod_aberto_de_um_zip_nao_tem_pasta_para_abrir()
    {
        using var kit = new DiskKit();
        var installed = Samples.Mod("Um_P");
        var loose = installed with { Enabled = false, EnabledSource = ModPackage.NotInstalled };
        kit.Mods.AddRange([installed, Samples.Script("UE4SS/Teleport")]);
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        using var screen = new Screen(shell);
        await shell.StartAsync();

        foreach (var (mod, hasFolder) in new[] { (installed, true), (kit.Mods[1], true), (loose with { Id = "Zip_P" }, false), (loose with { Id = "Solto_P", Folder = "/pacotes/Solto_P", Archive = null }, true) })
        {
            await shell.ShowModAsync(mod);
            await screen.WaitAsync();
            Assert.Equal(mod.Id, ((ModsViewModel)shell.Page!).Detail!.Item.Mod.Id);
            Assert.Equal((mod.Id, hasFolder), (mod.Id, screen.All<Button>(b => b.Content is "Abrir a pasta").Any()));
        }
        screen.AssertNoBindingErrors();
    }

    /// <summary>Na janela mais estreita, com todos os botões, eles vão para baixo do nome, e nada sai da tela.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Os_botoes_do_mod_cabem_na_janela_mais_estreita()
    {
        const string Long = "Traje_de_Noite_com_Asas_e_Sem_Jaqueta_P";
        Add(Long, "traje", ("/Game/Art/Traje", 14));
        Directory.CreateDirectory(_kit.Game.DisabledMods);
        foreach (var file in Directory.GetFiles(_kit.Game.Mods)) File.Move(file, Path.Combine(_kit.Game.DisabledMods, Path.GetFileName(file)));
        _screen = new Screen(_shell, width: 960, height: 600);
        await _shell.StartAsync();
        await WaitAsync();
        Select(Long);
        Screen.Save("37-mod-na-janela-estreita");

        foreach (var control in new Control[] { Screen.Button("Abrir a pasta"), Screen.Button("Desligar de vez…"), Power })
        {
            var right = control.TranslatePoint(new Point(control.Bounds.Width, 0), Screen.Window)!.Value.X;
            Assert.True(right <= Screen.Window.Width, $"{control} termina em {right}, fora da janela.");
        }
        Assert.True(Screen.Find<SelectableTextBlock>(t => t.Text == Long && t.Classes.Contains("title")).Bounds.Width >= 200);

        Screen.Window.Width = 1280;
        Screen.Save("38-mod-na-janela-normal");
        Assert.True(TopOf(Screen.Button("Abrir a pasta")) < TopOf(Screen.Find<TextBlock>(t => t.Text == Page.Detail!.Item.Subtitle && t.FindAncestorOfType<ListBox>() is null)));
        Assert.Equal(TopOf(Screen.Button("Abrir a pasta")), TopOf(Screen.Button("Desligar de vez…")));

        // Nem o nome do arquivo nem um mais comprido, como o de algumas páginas do Nexus, passam por cima da chave.
        foreach (var name in new[] { Long, "Traje de Noite com Asas, sem Jaqueta e em Alta Resolução, para a Eve e para a Kaya" })
        {
            _kit.Given[Long] = name;
            await Page.ReloadCommand.ExecuteAsync(null);
            await WaitAsync();
            Select(name);
            foreach (var width in new[] { 1280, 960 })
            {
                Screen.Window.Width = width;
                Screen.Save($"39-nome-{(name == Long ? "do-arquivo" : "comprido")}-{width}");
                var title = Screen.Find<SelectableTextBlock>(t => t.Text == name && t.Classes.Contains("title"));
                var pencil = Screen.Find<Button>(b => AutomationProperties.GetName(b) == "Mudar o nome" && b.Classes.Contains("icon"));
                Screen.AssertApart(Screen.Find<ListBox>(l => l.DataContext == Page), title, pencil, Power, Screen.Button("Abrir a pasta"), Screen.Button("Apagar…"), Screen.Button("Desligar de vez…"));
                Screen.AssertBesideList(Page, title);
                Screen.AssertPencilBeside(title, pencil);
                // Só o nome do arquivo cabe numa linha, e só na janela larga.
                Assert.Equal((name, width, name != Long || width == 960), (name, width, title.TextLayout.TextLines.Count > 1));
            }
        }
        Screen.AssertNoBindingErrors();

        double TopOf(Control control) => control.TranslatePoint(default, Screen.Window)!.Value.Y;
    }

    [AvaloniaFact(Timeout = 60000)]
    [Triggers("SharedView", "TurnOffCommand")]
    public async Task Arquivos_em_comum_desliga_o_mod_que_vale()
    {
        Add("A/Vale_P", "a", ("/Game/X", 5));
        Add("B/Perde_P", "b", ("/Game/X", 5));
        await OpenAsync();
        var mods = (await _kit.ScanAsync(false, TestContext.Current.CancellationToken)).Mods;
        _kit.Shared = new ConflictReport(mods, [new SharedAsset("/Game/X", ["A/Vale_P", "B/Perde_P"], ContentComparer.OutcomeOf("/Game/X", inGame: true, [("A/Vale_P", "a"), ("B/Perde_P", "b")]))]);
        _shell.Page = _shell.Pages.OfType<SharedViewModel>().Single();
        await WaitAsync();
        Assert.Contains("Hoje aparece a versão do Vale_P. Para usar a do Perde_P, desligue o Vale_P.", Texts());
        Screen.Save("35-em-comum-com-botao");

        Screen.Click(Screen.Find<Button>(b => b.Content is TextBlock { Text: "Desligar o Vale_P…" }));
        await WaitAsync();
        Assert.Contains("Desligar o Vale_P", Texts());
        await Screen.HoldAsync("Segure para desligar");
        Assert.Equal(["Perde_P"], DiskMods.Scan(_kit.Game).Where(m => m.Enabled).Select(m => m.Name));
        Screen.AssertNoBindingErrors();
    }

    /// <summary>Uma pele e dois trajes que a usam, e um mod solto que não depende de nada.</summary>
    private void Costumes()
    {
        Add("Pele/Pele_P", "pele", ("/Game/Mods/Pele", 10));
        Add("Trajes/Longo_P", "longo", ("/Game/Art/Longo", 11));
        Add("Trajes/Curto_P", "curto", ("/Game/Art/Curto", 12));
        Add("Solto_P", "solto", ("/Game/Art/Solto", 13));
        _kit.Uses["longo"] = [10];
        _kit.Uses["curto"] = [10];
    }

    private void Add(string id, string content, params (string GamePath, ulong Id)[] brings)
    {
        DiskMods.Add(_kit.Game, id, content);
        _kit.Brings[content] = brings;
    }

    private async Task OpenAsync()
    {
        _screen = new Screen(_shell);
        await _shell.StartAsync();
        await WaitAsync();
    }

    private void Select(string name)
    {
        Page.Selected = Page.Items.Single(i => i.Name == name);
        Screen.Pump();
    }

    private List<Button> Buttons(string text)
    {
        Screen.Pump();
        return [.. Screen.All<Button>(b => b.Content is string content && content == text)];
    }

    /// <summary>A chave do mod aberto. As dos grupos dele não têm nome.</summary>
    private ToggleSwitch Power => Screen.Find<ToggleSwitch>(t => t.Name == "Power");

    /// <summary>Clica na chave, que tem que estar na outra posição.</summary>
    private Task FlipAsync(bool isOn)
    {
        Screen.Pump();
        Assert.Equal(!isOn, Power.IsChecked);
        Screen.Click(Power);
        return WaitAsync();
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

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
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
            Assert.Empty(Buttons("Ligar…"));
            await ClickAsync("Desligar…");
            Assert.Contains($"Desligar o {name}", Texts());
            // Até aqui, só o plano: nada mudou.
            Assert.Equal(before, DiskMods.Snapshot(_kit.Game.Mods));
            await ClickAsync("Desligar");

            Assert.Null(_shell.SwitchDialog);
            Assert.Equal($"O {name} foi desligado. Para voltar atrás, use Ligar neste mod, ou Desfazer na tela Perfis.", _shell.Notice?.Text);
            Assert.DoesNotContain(DiskMods.Scan(_kit.Game), m => m.Enabled && m.Name == name);
            // O mod continua aberto, agora como desligado.
            Assert.Equal((name, true), (Page.Detail!.Item.Name, Page.Detail.Item.IsOff));
            Assert.Empty(Buttons("Desligar…"));

            await ClickAsync("Ligar…");
            Assert.Contains($"Ligar o {name}", Texts());
            await ClickAsync("Ligar");
            Assert.Equal($"O {name} foi ligado. Para voltar atrás, use Desligar neste mod, ou Desfazer na tela Perfis.", _shell.Notice?.Text);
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
        Select("Solto_P");
        _platform.IsGameRunning = true;

        await ClickAsync("Desligar…");
        Assert.DoesNotContain(Warning, Texts());
        await ClickAsync("Desligar");
        // Só na janela: a faixa do alto ficaria na tela depois de desistir.
        Assert.Single(Texts(), Warning);
        Assert.Equal(before, DiskMods.Snapshot(_kit.Game.Paks));
        Screen.Save("36-desligar-com-o-jogo-aberto");
        await ClickAsync("Agora não");
        Assert.DoesNotContain(Warning, Texts());

        await ClickAsync("Desligar…");
        await ClickAsync("Desligar");
        Assert.Single(Texts(), Warning);
        _platform.IsGameRunning = false;
        await ClickAsync("Desligar");
        Assert.Null(_shell.SwitchDialog);
        Assert.DoesNotContain(DiskMods.Scan(_kit.Game), m => m.Enabled && m.Name == "Solto_P");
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
        await ClickAsync("Desligar…");
        Assert.Contains("2 mods que continuam ligados usam arquivos do Pele_P que o jogo não tem: Curto_P e Longo_P. Sem eles, podem aparecer com defeito.", Texts());
        Assert.False(_shell.SwitchDialog!.OffersSave);
        Assert.Empty(_shell.SwitchDialog.Groups);
        Assert.Contains(Texts(), t => t.StartsWith("Nenhum arquivo é apagado: o mod desligado vai para ~mods_disabled", StringComparison.Ordinal));
        Screen.Save("31-desligar-com-aviso");
        await ClickAsync("Desligar");
        Assert.Single(Texts(), t => t == "desligado");
        Screen.Save("32-mod-desligado");

        // Sem a pele, ligar um traje diz do que ele precisa.
        Select("Curto_P");
        await ClickAsync("Desligar…");
        Assert.Empty(_shell.SwitchDialog!.Notes);
        await ClickAsync("Desligar");
        await ClickAsync("Ligar…");
        Assert.Equal(["O Curto_P usa arquivos do Pele_P, que está desligado. Ligue também o Pele_P, ou o Curto_P pode aparecer com defeito."], _shell.SwitchDialog!.Notes);
        Screen.Window.RequestedThemeVariant = ThemeVariant.Dark;
        Screen.Save("33-ligar-com-aviso");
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
        await ClickAsync("Desfazer");
        Assert.Equal("A mudança foi desfeita: os mods estão como antes dela.", _shell.Notice?.Text);
        await ClickAsync("Desfazer…");
        await ClickAsync("Desfazer");
        Assert.Equal(before, DiskMods.Snapshot(_kit.Game.Paks));
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task Falha_no_meio_devolve_tudo_e_o_plano_que_nao_da_vira_erro()
    {
        Costumes();
        await OpenAsync();
        Select("Solto_P");
        await ClickAsync("Desligar…");
        // Alguém põe um arquivo no lugar com a janela aberta.
        DiskMods.Add(_kit.Game, "Solto_P", "outro", "~mods_disabled");
        var before = DiskMods.Snapshot(_kit.Game.Paks);
        await ClickAsync("Desligar");
        Assert.NotNull(_shell.SwitchDialog);
        Assert.Contains("falhou e foi desfeita", _shell.SwitchDialog.Notice?.Text);
        Assert.Equal(before, DiskMods.Snapshot(_kit.Game.Paks));
        await ClickAsync("Agora não");

        // Ligar a outra versão é recusado enquanto esta está no lugar dela.
        Page.Filter = 5;
        Screen.Pump();
        Assert.Equal(["Solto_P"], Page.Items.Select(i => i.Name));
        Select("Solto_P");
        Assert.True(Page.Detail!.Item.IsOff);
        await ClickAsync("Ligar…");
        Assert.Null(_shell.SwitchDialog);
        Assert.StartsWith("Não dá para ligar o Solto_P: já existe outro arquivo em", _shell.Notice?.Text);

        // O mod saiu da pasta depois que a lista foi lida.
        Page.Filter = 0;
        Select("Longo_P");
        foreach (var file in Directory.GetFiles(Path.Combine(_kit.Game.Mods, "Trajes"), "Longo_P*")) File.Delete(file);
        await ClickAsync("Desligar…");
        Assert.Equal("O Longo_P não está mais onde estava. Leia os mods de novo.", _shell.Notice?.Text);
    }

    /// <summary>Um mod que o usuário arrastou para <c>~mods_disabled</c> sem mudar o nome: o jogo ainda o carrega.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Mod_que_o_jogo_ainda_carrega_pode_ser_ligado_ou_desligado_de_vez()
    {
        Costumes();
        Directory.CreateDirectory(_kit.Game.DisabledMods);
        foreach (var file in Directory.GetFiles(_kit.Game.Mods, "Solto_P*")) File.Move(file, Path.Combine(_kit.Game.DisabledMods, Path.GetFileName(file)));
        await OpenAsync();
        Select("Solto_P");
        Assert.Single(Buttons("Ligar…"));
        await ClickAsync("Desligar…");
        await ClickAsync("Desligar");
        Assert.Equal(["Solto_P.pak.disabled", "Solto_P.ucas.disabled", "Solto_P.utoc.disabled"], Directory.GetFiles(_kit.Game.DisabledMods).Select(Path.GetFileName).Order());
        Assert.Empty(Buttons("Desligar…"));
        Assert.Single(Buttons("Ligar…"));
    }

    [AvaloniaFact]
    public async Task So_os_paks_de_mods_tem_o_botao_e_os_avisos_acompanham_o_mod()
    {
        using var kit = new DiskKit();
        var on = Samples.Mod("Um_P");
        kit.Mods.AddRange([on, Samples.Script("UE4SS/Teleport"), on with { Id = "LogicMods/Sprint", Name = "Sprint", Fingerprint = "l", Kind = ModKind.LogicMod },
            on with { Id = "Meio_P", Name = "Meio_P", Fingerprint = "m", Enabled = false, EnabledSource = "trio incompleto", Files = [on.Files[0], on.Files[1]] }]);
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        await shell.StartAsync();
        var items = ((ModsViewModel)shell.Page!).Items;
        Assert.Equal(["Um_P"], items.Where(i => i.CanTurnOff).Select(i => i.Name));
        Assert.DoesNotContain(items, i => i.CanTurnOn);
        var loose = new ModItem(on with { Enabled = false, EnabledSource = ModPackage.NotInstalled });
        Assert.Equal((false, false, false), (loose.CanTurnOn, loose.CanTurnOff, loose.IsTurnedOff));

        var detail = new ModDetailViewModel(shell, kit, new ModItem(on, 0, ["o jogo ainda o carrega", "outro"]));
        detail.Warnings.Add("uma célula malformada");
        detail.Item = new ModItem(on, 0, ["novo"]);
        Assert.Equal(["novo", "uma célula malformada"], detail.Warnings);
    }

    [AvaloniaFact(Timeout = 60000)]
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
        await ClickAsync("Desligar");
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

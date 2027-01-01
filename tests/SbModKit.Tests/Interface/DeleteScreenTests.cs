using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using SbModKit.App.ViewModels;
using SbModKit.App.Views;
using SbModKit.Core.Domain;
using SbModKit.Tests.Support;

namespace SbModKit.Tests.Interface;

/// <summary>Apagar um mod pela tela Mods, com o instalador de verdade num jogo falso.</summary>
public sealed class DeleteScreenTests : IDisposable
{
    private readonly DiskKit _kit = new();
    private readonly FakePlatform _platform;
    private readonly ShellViewModel _shell;
    private Screen? _screen;

    public DeleteScreenTests()
    {
        _platform = new FakePlatform(_ => _kit);
        _shell = new ShellViewModel(_platform);
        DiskMods.Add(_kit.Game, "Golpes/Golpes_P", "golpes");
        DiskMods.Add(_kit.Game, "Outro/Outro_P", "outro");
    }

    private Screen Screen => _screen!;

    private ModsViewModel Page => _shell.Pages.OfType<ModsViewModel>().Single();

    private DeleteViewModel Dialog => _shell.DeleteDialog!;

    public void Dispose()
    {
        _screen?.Dispose();
        _kit.Dispose();
    }

    /// <summary>Ninguém mais tem o mod: só dá para confirmar depois de dizer o que fazer com ele.</summary>
    [AvaloniaFact(Timeout = 60000)]
    [Triggers("ConfirmationCard", "CancelCommand")]
    public async Task Sem_outra_copia_so_apaga_depois_de_aceitar_a_perda()
    {
        _kit.Given["Golpes_P"] = "Golpes mais fortes";
        await OpenAsync();
        var before = Snapshot();
        Select("Golpes mais fortes");
        Screen.Save("46-mod-com-o-botao-apagar");

        await ClickAsync("Apagar…");
        Assert.Contains("Apagar o Golpes mais fortes", Texts());
        Assert.Contains($"Os 3 arquivos dele saem de {Path.Combine("~mods", "Golpes")}. Isso não pode ser desfeito.", Texts());
        Assert.True(Dialog.WarnsLoss);
        Assert.False(Screen.Button("Segure para apagar").IsEffectivelyEnabled);
        Assert.Equal(
            [("Golpes_P.pak", "", "− laranja"), ("Golpes_P.ucas", "", "− laranja"), ("Golpes_P.utoc", "", "− laranja"), (Path.Combine("~mods", "Golpes"), "a pasta, que fica vazia", "− laranja")],
            Screen.All<ChangeRow>().Select(r => (r.GetVisualDescendants().OfType<TextBlock>().First().Text, string.Concat(r.GetVisualDescendants().OfType<TextBlock>().Skip(1).Where(t => t.IsEffectivelyVisible).Select(t => t.Text)), Screen.SignOf(r.GetVisualDescendants().OfType<Border>().First()))));
        Screen.Save("47-apagar-sem-outra-copia");
        Screen.Find<TextBlock>(t => t.Text == "Escolha onde guardar uma cópia, ou marque \"Apagar sem guardar\".");
        // Um clique no botão bloqueado não faz nada, e desistir também não.
        await ClickAsync("Segure para apagar");
        await ClickAsync("Agora não");
        Assert.Null(_shell.DeleteDialog);
        Assert.Equal(before, Snapshot());

        await ClickAsync("Apagar…");
        Screen.Click(Screen.Find<CheckBox>(c => c.Content is "Apagar sem guardar"));
        await Screen.HoldAsync("Segure para apagar");

        Assert.Null(_shell.DeleteDialog);
        Assert.Equal(("O Golpes mais fortes foi apagado.", false), (_shell.Notice?.Text, _shell.Notice?.IsError));
        Assert.False(Directory.Exists(Path.Combine(_kit.Game.Mods, "Golpes")));
        Assert.Equal(["Outro_P"], Page.Items.Select(i => i.Name));
        // O mod aberto era o que saiu.
        Assert.Null(Page.Selected);
        Assert.Null(Page.Detail);
        Screen.Save("48-mod-apagado");
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact(Timeout = 60000)]
    [Triggers("DeleteView", "ChooseBackupCommand", "ClearBackupCommand")]
    [Triggers("ConfirmationCard", "ConfirmCommand")]
    [Triggers("ModDetailView", "DeleteCommand")]
    public async Task Guardar_uma_copia_antes_de_apagar()
    {
        await OpenAsync(width: 960, height: 600);
        Select("Golpes_P");
        Screen.Save("49-mod-com-o-botao-apagar-escuro-estreito");
        Screen.AssertDark();
        await ClickAsync("Apagar…");
        Screen.Save("50-apagar-sem-outra-copia-escuro-estreito");
        Screen.AssertDark();

        // Sem escolher uma pasta, ou com uma dentro do jogo, a janela continua como estava e diz por quê.
        await ClickAsync("Guardar uma cópia em…");
        Assert.Contains("Nenhuma pasta foi escolhida", Dialog.Notice?.Text);
        _platform.PickedFolder = _kit.Game.DisabledMods;
        await ClickAsync("Guardar uma cópia em…");
        Assert.Contains("fica dentro da pasta do jogo", Dialog.Notice?.Text);
        Assert.True(Dialog.NeedsChoice);

        _platform.PickedFolder = _kit.Outside("Guardados");
        await ClickAsync("Guardar uma cópia em…");
        var copy = _kit.Outside("Guardados", "Golpes_P");
        Assert.Equal((false, true, $"Antes de o mod sair, uma cópia dele vai para {copy}."), (Dialog.WarnsLoss, Dialog.HasBackup, Dialog.CopyText));
        Assert.False(Directory.Exists(copy));
        Screen.Save("51-apagar-guardando-uma-copia");

        // Dá para voltar atrás na cópia.
        await ClickAsync("Não guardar");
        Assert.True(Dialog.NeedsChoice);
        await ClickAsync("Guardar uma cópia em…");
        await Screen.HoldAsync("Segure para apagar");

        Assert.Equal($"O Golpes_P foi apagado. A cópia ficou em {copy}.", _shell.Notice?.Text);
        Assert.Equal("golpes.utoc", File.ReadAllText(Path.Combine(copy, "Golpes_P.utoc")));
        Assert.Equal(["Outro_P"], DiskMods.Scan(_kit.Game).Select(m => m.Name));
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task Com_o_download_ainda_la_basta_confirmar()
    {
        _kit.Copies["golpes"] = _kit.Outside("baixados", "Golpes-12-1-0.zip");
        await OpenAsync();
        Select("Golpes_P");

        await ClickAsync("Apagar…");

        Assert.Equal((false, $"O mod continua em {_kit.Copies["golpes"]}, e dá para instalá-lo de novo na tela Downloads."), (Dialog.WarnsLoss, Dialog.CopyText));
        Assert.DoesNotContain(Screen.All<CheckBox>(), c => c.Content is "Apagar sem guardar");
        Assert.DoesNotContain(Screen.All<Button>(), b => b.Content is "Não guardar");
        Screen.Save("52-apagar-com-o-download");
        await Screen.HoldAsync("Segure para apagar");
        Assert.Equal("O Golpes_P foi apagado.", _shell.Notice?.Text);
        Screen.AssertNoBindingErrors();
    }

    /// <summary>O que deixa de funcionar sem o mod: a junção feita com ele, o perfil em que ele está e a última mudança.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task A_confirmacao_diz_o_que_mais_muda()
    {
        await _kit.SaveProfileAsync("Casa", replace: false, TestContext.Current.CancellationToken);
        DiskMods.AddMerge(_kit.Game, "Combate/00_Combate_P", "combate", [("Golpes/Golpes_P", "golpes", null), ("Outro/Outro_P", "outro", null)]);
        await ToggleOffAsync("Golpes_P");
        await OpenAsync();
        Select("Golpes_P");

        await ClickAsync("Apagar…");

        Assert.Equal(
        [
            "O 00_Combate_P foi feito com ele e continua funcionando, mas desfazer essa junção não o traz mais de volta.",
            "O perfil Casa tem este mod ligado. Ao trocar para esse perfil, ele vai faltar.",
            "Este mod faz parte da última mudança dos mods ligados. Sem ele, essa mudança não pode mais ser desfeita na tela Perfis.",
        ], Dialog.Notes);
        // Desligado, não há por que sugerir que ele seja desligado.
        Assert.DoesNotContain("Quer só tirá-lo do jogo?", Texts());
        Screen.Save("53-apagar-com-avisos");
        await ClickAsync("Agora não");

        // Com outra cópia igual na instalação, a junção e o perfil ainda o acham.
        DiskMods.Add(_kit.Game, "Copia/Golpes_P", "golpes", "~mods_disabled");
        await ClickAsync("Apagar…");
        Assert.StartsWith("Este mod faz parte da última mudança", Assert.Single(Dialog.Notes));
        Screen.AssertNoBindingErrors();
    }

    /// <summary>Um traje que usa a pele de outro mod fica sem ela, ligado ou não quem apaga.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Avisa_dos_mods_ligados_que_usam_arquivos_dele()
    {
        _kit.Brings["golpes"] = [("/Game/Pele/Pele", 7)];
        _kit.Uses["outro"] = [7];
        await OpenAsync();
        Select("Golpes_P");

        await ClickAsync("Apagar…");
        Assert.Contains("Outro_P", Assert.Single(Dialog.Notes));
        await ClickAsync("Agora não");

        await ToggleOffAsync("Golpes_P");
        await ClickAsync("Apagar…");
        // Desligado, o Outro_P já está sem ela.
        Assert.StartsWith("Este mod faz parte da última mudança", Assert.Single(Dialog.Notes));
        Screen.AssertNoBindingErrors();
    }

    /// <summary>Quem só queria tirá-lo do jogo usa a chave da dica. Só o mod que está ligado a tem.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task A_dica_leva_a_desligar()
    {
        await OpenAsync();
        var before = Snapshot();
        Select("Golpes_P");
        await ClickAsync("Apagar…");
        Assert.Contains("Quer só tirá-lo do jogo?", Texts());

        Screen.Click(Screen.Find<ToggleSwitch>(s => s.DataContext == Dialog));
        await Screen.WaitAsync();

        Assert.Null(_shell.DeleteDialog);
        Assert.Null(_shell.SwitchDialog);
        Assert.StartsWith("O Golpes_P foi desligado.", _shell.Notice?.Text);
        Assert.DoesNotContain(DiskMods.Scan(_kit.Game), m => m.Enabled && m.Name == "Golpes_P");
        // Nada foi apagado: só mudou de lugar.
        Assert.Equal(before.Values.Where(v => v != "pasta").Order(), Snapshot().Values.Where(v => v != "pasta").Order());

        await ClickAsync("Apagar…");
        Assert.DoesNotContain("Quer só tirá-lo do jogo?", Texts());
        Assert.DoesNotContain(Screen.All<ToggleSwitch>(), s => s.DataContext == Dialog);
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task Com_o_jogo_aberto_nada_sai_e_a_janela_diz_por_que()
    {
        _kit.Copies["golpes"] = _kit.Outside("Golpes.zip");
        await OpenAsync();
        var before = Snapshot();
        Select("Golpes_P");
        await ClickAsync("Apagar…");
        _platform.IsGameRunning = true;

        await Screen.HoldAsync("Segure para apagar");
        Assert.True(Dialog.GameNotice?.IsError);
        Assert.Equal(before, Snapshot());

        // Um arquivo que mudou depois do plano: tudo volta, e a janela continua com o motivo.
        _platform.IsGameRunning = false;
        File.WriteAllText(Path.Combine(_kit.Game.Mods, "Golpes", "Golpes_P.utoc"), "mudou.utoc");
        before = Snapshot();
        await Screen.HoldAsync("Segure para apagar");
        Assert.Contains("nada mudou", Dialog.Notice?.Text);
        Assert.Null(Dialog.GameNotice);
        Assert.Equal(before, Snapshot());
        Screen.Save("54-apagar-que-falhou");
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task O_que_o_programa_nao_apaga_nao_tem_o_botao()
    {
        var file = _kit.Outside("x");
        _kit.Mods.AddRange(
        [
            Samples.Mod("Golpes_P") with { Files = [file] },
            Samples.Script("UE4SS/Luz") with { Name = "Luz", Files = [file] },
            Samples.Script("UE4SS/BPModLoaderMod") with { Name = "BPModLoaderMod", Files = [file], IsPartOfLoader = true },
            Samples.Script("dwmapi") with { Name = "dwmapi.dll", Kind = ModKind.DllProxy, Files = [file] },
        ]);
        await OpenAsync();

        foreach (var (tab, name, canDelete) in new[] { (0, "Golpes_P", true), (2, "Luz", true), (2, "BPModLoaderMod", false), (2, "dwmapi.dll", false) })
        {
            Page.Tab = tab;
            Select(name);
            Assert.Equal((name, canDelete), (name, Screen.All<Button>(b => b.Content is "Apagar…").Any()));
        }
        Screen.AssertNoBindingErrors();
    }

    private async Task ToggleOffAsync(string name)
    {
        var preview = await _kit.PlanToggleAsync(DiskMods.Scan(_kit.Game).Single(m => m.Name == name), false, TestContext.Current.CancellationToken);
        await _kit.SwitchAsync(preview);
        if (_screen is null) return;
        _shell.Refresh();
        await Page.ShowAsync();
        await Screen.WaitAsync();
    }

    private async Task OpenAsync(int width = 1280, int height = 820)
    {
        _screen = new Screen(_shell, width, height);
        await _shell.StartAsync();
        await Screen.WaitAsync();
    }

    private void Select(string name)
    {
        Page.Selected = Page.Items.Single(i => i.Name == name);
        Screen.Pump();
    }

    private async Task ClickAsync(string text)
    {
        Screen.Click(Screen.Button(text));
        await Screen.WaitAsync();
    }

    private SortedDictionary<string, string> Snapshot() => DiskMods.Snapshot(_kit.Game.Root);

    private List<string> Texts()
    {
        Screen.Pump();
        return [.. Screen.All<TextBlock>().Select(t => t.Text).OfType<string>()];
    }
}

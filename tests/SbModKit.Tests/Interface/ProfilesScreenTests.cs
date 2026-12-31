using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SbModKit.App.ViewModels;
using SbModKit.App.Views;
using SbModKit.Install;
using SbModKit.Tests.Support;

namespace SbModKit.Tests.Interface;

/// <summary>Os perfis pela janela, com o mouse e o teclado, e com o instalador de verdade num jogo falso.</summary>
public sealed class ProfilesScreenTests : IDisposable
{
    private readonly DiskKit _kit = new();
    private readonly ShellViewModel _shell;
    private readonly FakePlatform _platform;
    private Screen? _screen;

    public ProfilesScreenTests()
    {
        _platform = new FakePlatform(_ => _kit);
        _shell = new ShellViewModel(_platform);
    }

    private Screen Screen => _screen!;

    private ProfilesViewModel Page => _shell.Pages.OfType<ProfilesViewModel>().Single();

    public void Dispose()
    {
        _screen?.Dispose();
        _kit.Dispose();
    }

    /// <summary>O critério de aceite, pela tela: guardar, trocar e voltar deixa tudo como era.</summary>
    [AvaloniaFact(Timeout = 60000)]
    [Triggers("ProfilesView", "UseCommand")]
    [Triggers("ConfirmationCard", "ConfirmCommand")]
    public async Task Guardar_trocar_e_voltar_pela_janela_deixa_tudo_como_era()
    {
        Add("Cabelo/Azul_P", "a");
        Add("Trajes/Longo_P", "b");
        Add("Trajes/Curto_P", "c");
        await OpenAsync();
        Assert.Contains("3 mods ligados agora. Este conjunto não está guardado em nenhum perfil.", Texts());
        Assert.False(Screen.Button("Guardar").IsEffectivelyEnabled);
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
        Assert.Contains("Curto_P", Texts());
        Assert.Contains("Longo_P", Texts());
        Assert.Equal(["+ azul", "+ azul", "− laranja"], Screen.All<Border>(b => b.Classes.Contains("row") && b.FindAncestorOfType<SwitchView>() is not null).Select(Screen.SignOf));
        Assert.Contains("1 mod deixa de valer", Texts());
        // O de agora é o Fotos: não há o que oferecer guardar.
        Assert.False(_shell.SwitchDialog!.OffersSave);
        Screen.Save("21-trocar-de-perfil");
        await Screen.HoldAsync("Segure para trocar");

        Assert.Null(_shell.SwitchDialog);
        Assert.Equal(fight, DiskMods.Snapshot(_kit.Game.Mods));
        Assert.Equal("Os mods ligados agora são os do perfil Combate. Para voltar atrás, use Desfazer na tela Perfis.", _shell.Notice?.Text);
        Assert.Contains("3 mods ligados agora, como no perfil Combate.", Texts());
        Screen.Save("22-perfis-depois-da-troca");

        Choose("Fotos");
        await ClickAsync("Trocar…");
        await Screen.HoldAsync("Segure para trocar");
        Assert.Equal(photos, DiskMods.Snapshot(_kit.Game.Mods));
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact(Timeout = 60000)]
    [Triggers("ProfilesView", "UndoCommand")]
    [Triggers("SwitchView", "SaveCommand")]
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
        await Screen.HoldAsync("Segure para trocar");
        Assert.False(File.Exists(Path.Combine(_kit.Game.Mods, "B_P.pak")));

        Screen.Button("Desfazer…");
        await ClickAsync("Desfazer…");
        Assert.Contains("Desfazer a troca de perfil", Texts());
        await Screen.HoldAsync("Segure para desfazer");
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

    /// <summary>Dois cliques num perfil da lista fazem o mesmo que o botão dele: a confirmação continua no caminho.</summary>
    [AvaloniaFact(Timeout = 60000)]
    [Triggers("ProfilesView", "OnItemDoubleTapped")]
    public async Task Dois_cliques_num_perfil_abrem_a_troca_para_ele()
    {
        Add("A_P", "a");
        await OpenAsync();
        await SaveAsync("Um");
        var one = DiskMods.Snapshot(_kit.Game.Mods);
        Add("B_P", "b");
        await Page.ReloadCommand.ExecuteAsync(null);
        await SaveAsync("Dois");
        var two = DiskMods.Snapshot(_kit.Game.Mods);

        // O que está em uso não tem o que trocar.
        Assert.Null(ToolTip.GetTip(Row("Dois")));
        await DoubleClickAsync("Dois");
        Assert.True(_shell.IsFree);

        Assert.Equal("Clique duas vezes para trocar para este perfil", ToolTip.GetTip(Row("Um")));
        Screen.Click(Row("Um"));
        await WaitAsync();
        Assert.True(_shell.IsFree);
        await DoubleClickAsync("Um");
        Assert.Contains("Trocar para o perfil Um", Texts());
        Assert.Equal(two, DiskMods.Snapshot(_kit.Game.Mods));

        await Screen.HoldAsync("Segure para trocar");
        Assert.Equal(one, DiskMods.Snapshot(_kit.Game.Mods));
        Screen.AssertNoBindingErrors();

        Grid Row(string name) => Screen.Find<Grid>(g => g.DataContext is ProfileItem profile && profile.Name == name && AutomationProperties.GetName(g) == name);

        Task DoubleClickAsync(string name)
        {
            Screen.DoubleClick(Row(name));
            return WaitAsync();
        }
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

        await Screen.HoldAsync("Segure para trocar");

        Assert.NotNull(_shell.SwitchDialog);
        Assert.Contains("falhou e foi desfeita", _shell.SwitchDialog.Notice?.Text);
        Assert.Equal(before, DiskMods.Snapshot(_kit.Game.Paks));
    }

    [AvaloniaFact(Timeout = 60000)]
    [Triggers("ProfilesView", "DeleteCommand", "GoBackCommand", "RenameCommand", "SaveCommand", "StartDeletingCommand", "StartRenamingCommand")]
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
        Assert.False(Screen.Button("Guardar").IsEffectivelyEnabled);
        Screen.Click(Screen.Find<CheckBox>(c => c.Content is "Guardar por cima dele"));
        await ClickAsync("Guardar");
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
    [Triggers("MissingView", "GoOnCommand")]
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
        Assert.Equal(["1 entra | Traje_P", "1 sai | Outro_P", "1 atualizado | Traje_P | Desde que o perfil foi guardado. Vale a versão de agora."], Columns());
        // Na lista, só quantos faltam.
        Assert.Contains("faltam 2 mods", Texts());
        Screen.Save("25-perfil-com-diferencas");
        await ClickAsync("Trocar…");
        Assert.Contains("Faltam 2 mods do perfil Antigo", Texts());
        await ClickAsync("Trocar sem eles");
        Assert.Contains($"Azul_P só aparece compactado, em {Path.Combine("~mods", "Cabelo", "Azul_P.zip")}. A troca não extrai arquivos: se quiser o mod, extraia-o antes.", Texts());
        Assert.Contains("Dano_P não está mais em ~mods nem em ~mods_disabled. A troca é feita sem ele.", Texts());
        Assert.Contains("1 mod foi atualizado depois que o perfil foi guardado, e vale a versão de agora: Traje_P.", Texts());
        Screen.Save("26-trocar-com-diferencas");
        Screen.AssertDark();
        await Screen.HoldAsync("Segure para trocar");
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
        await ClickAsync("Trocar sem eles");
        var zip = Path.Combine("~mods", "Trajes", "T");
        Assert.Equal(
            [
                $"2 mods só aparecem compactados: T0_P ({zip}0_P.zip), T1_P ({zip}1_P.zip). A troca não extrai arquivos: se quiser os mods, extraia-os antes.",
                "2 mods não estão mais em ~mods nem em ~mods_disabled, e a troca é feita sem eles: T2_P, T3_P.",
            ],
            _shell.SwitchDialog!.Notes);
    }

    /// <summary>A pergunta, a procura e a troca com o que foi achado, até desfazer.</summary>
    [AvaloniaFact(Timeout = 60000)]
    [Triggers("MissingView", "SearchCommand")]
    public async Task Faltando_mods_a_janela_pergunta_se_procura_nos_downloads_e_troca_com_os_achados()
    {
        Add("Cabelo/Azul_P", "a");
        Add("Traje_P", "b");
        Add("Dano_P", "c");
        await OpenAsync();
        await SaveAsync("Antigo");
        foreach (var file in Directory.GetFiles(_kit.Game.Mods, "*", SearchOption.AllDirectories)) File.Delete(file);
        Directory.Delete(Path.Combine(_kit.Game.Mods, "Cabelo"));
        Add("Outro_P", "d");
        _kit.AddDownload("Cabelos.zip", 1, [("Cores/Azul_P", "a"), ("Cores/Rosa_P", "r")]);
        _kit.AddDownload("Traje-2.zip", 2, [("Traje_P", "b2")]);
        await Page.ReloadCommand.ExecuteAsync(null);
        var before = DiskMods.Snapshot(_kit.Game.Paks);

        await ClickAsync("Trocar…");
        Assert.Null(_shell.SwitchDialog);
        Assert.False(_shell.IsFree);
        Assert.Contains("Faltam 3 mods do perfil Antigo", Texts());
        Assert.Contains($"Eles não estão em ~mods nem em ~mods_disabled. Quer que procure na pasta de downloads, {_kit.DownloadsFolder}?", Texts());
        Assert.Equal(["Azul_P", "Dano_P", "Traje_P"], _shell.MissingDialog!.Mods);
        Screen.Save("27-procurar-nos-downloads");
        await ClickAsync("Procurar nos downloads");

        Assert.Null(_shell.MissingDialog);
        Assert.Equal(before, DiskMods.Snapshot(_kit.Game.Paks));
        Assert.Contains("2 mods que faltavam vêm dos downloads", Texts());
        Assert.Contains("Azul_P, de Cabelos.zip", Texts());
        Assert.Contains("Traje_P, de Traje-2.zip", Texts());
        // O que entra e o que sai ficam lado a lado, ou um embaixo do outro se falta largura. O que vem dos downloads fica à direita.
        var (enters, leaves, downloads) = Places();
        Assert.True(leaves.X > enters.Right && Math.Abs(leaves.Y - enters.Y) < 1 && downloads.X > leaves.Right, $"{enters} {leaves} {downloads}");
        Screen.Window.Width = 960;
        Screen.Pump();
        (enters, leaves, downloads) = Places();
        Assert.True(leaves.Y > enters.Bottom && Math.Abs(leaves.X - enters.X) < 1 && downloads.X > enters.Right, $"{enters} {leaves} {downloads}");
        Screen.Save("28-trocar-com-os-achados-estreita");
        Screen.Window.Width = 1280;
        Screen.Pump();

        (Rect Enters, Rect Leaves, Rect Downloads) Places() => (PlaceOf("2 mods passam a valer"), PlaceOf("1 mod deixa de valer"), PlaceOf("2 mods que faltavam vêm dos downloads"));

        Rect PlaceOf(string title)
        {
            var text = Screen.Find<TextBlock>(t => t.Text == title);
            return new Rect(text.TranslatePoint(default, Screen.Window)!.Value, text.Bounds.Size);
        }

        Assert.Equal(
            [
                "A versão do Traje_P que o perfil guardou não está nos downloads. Entra a de Traje-2.zip, que tem o mesmo nome e outro conteúdo.",
                "Dano_P não está mais em ~mods nem em ~mods_disabled, e também não nos downloads. A troca é feita sem ele.",
            ],
            _shell.SwitchDialog!.Notes);
        Assert.Contains($"Cabelos.zip  →  {Path.Combine("~mods", "Cabelo", "Azul_P.pak")}", _shell.SwitchDialog.FilesText);
        Screen.Save("28-trocar-com-os-achados");
        await Screen.HoldAsync("Segure para trocar");

        Assert.Equal([("Cabelo/Azul_P", "a"), ("Traje_P", "b2")], DiskMods.Scan(_kit.Game).Where(m => m.Enabled).Select(m => (m.Id, m.Fingerprint)));
        Assert.True(Page.Profiles[0].IsInUse);

        await ClickAsync("Desfazer…");
        Assert.Contains("2 mods saem do jogo e continuam nos downloads", Texts());
        Assert.Contains("O que a troca copiou dos downloads sai do jogo e continua no arquivo baixado. Nenhum outro arquivo é apagado: cada mod volta para onde estava antes da mudança.", Texts());
        Screen.Save("29-desfazer-com-os-achados");
        await Screen.HoldAsync("Segure para desfazer");
        Assert.Equal(before, DiskMods.Snapshot(_kit.Game.Paks));
        Screen.AssertNoBindingErrors();
    }

    /// <summary>Quem trocou sem o mod e o baixou depois não tem mais o que trocar, mas ainda pode procurá-lo.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task No_perfil_em_uso_da_para_procurar_depois_o_que_ficou_faltando()
    {
        Add("Fica_P", "f");
        Add("Azul_P", "a");
        await OpenAsync();
        await SaveAsync("Um");
        foreach (var file in Directory.GetFiles(_kit.Game.Mods, "Azul_P.*")) File.Delete(file);
        _kit.AddDownload("Outra coisa.zip", 1, [("Rosa_P", "r")]);
        await Page.ReloadCommand.ExecuteAsync(null);
        Assert.False(Page.Profiles[0].CanUse);

        // Dois cliques fazem o mesmo que o botão, e a dica diz o que é.
        var row = Screen.Find<Grid>(g => g.DataContext is ProfileItem && AutomationProperties.GetName(g) == "Um");
        Assert.Equal("Clique duas vezes para procurar o que falta", ToolTip.GetTip(row));
        Screen.DoubleClick(row);
        await WaitAsync();
        Assert.NotNull(_shell.MissingDialog);
        await ClickAsync("Agora não");

        await ClickAsync("Procurar o que falta…");
        // Sem ele, não há o que trocar.
        Assert.False(_shell.MissingDialog!.CanGoOn);
        await ClickAsync("Procurar nos downloads");
        Assert.True(_shell.IsFree);
        Assert.Equal($"Não achei o que falta do perfil Um em {_kit.DownloadsFolder}, e nada mudou.", _shell.Notice?.Text);

        _kit.AddDownload("Azul.zip", 2, [("Azul_P", "a")]);
        await ClickAsync("Procurar o que falta…");
        await ClickAsync("Procurar nos downloads");
        await Screen.HoldAsync("Segure para trocar");
        Assert.True(DiskMods.Scan(_kit.Game).Single(m => m.Name == "Azul_P").Enabled);
        Assert.Contains("2 mods ligados agora, como no perfil Um.", Texts());
        Assert.False(Page.Profiles[0].CanSearch);
        Screen.AssertNoBindingErrors();
    }

    /// <summary>Sem saber onde ficam os downloads, a pergunta pede a pasta; desistir de escolher, ou Esc, não muda nada.</summary>
    [AvaloniaFact(Timeout = 60000)]
    [Triggers("MissingView", "CancelCommand")]
    public async Task Sem_a_pasta_de_downloads_a_janela_a_pede_antes_de_procurar()
    {
        Add("Azul_P", "a");
        await OpenAsync();
        await SaveAsync("Um");
        foreach (var file in Directory.GetFiles(_kit.Game.Mods)) File.Delete(file);
        Add("Outro_P", "o");
        _kit.AddDownload("Azul.zip", 1, [("Azul_P", "a")]);
        var folder = _kit.DownloadsFolder;
        _kit.DownloadsFolder = null;
        await Page.ReloadCommand.ExecuteAsync(null);
        var before = DiskMods.Snapshot(_kit.Game.Paks);

        await ClickAsync("Trocar…");
        Assert.Contains("Ele não está em ~mods nem em ~mods_disabled. Quer que procure na pasta de downloads?", Texts());
        await ClickAsync("Escolher a pasta e procurar…");
        Assert.NotNull(_shell.MissingDialog);
        Assert.Null(_shell.SwitchDialog);

        _platform.PickedFolder = folder;
        await ClickAsync("Escolher a pasta e procurar…");
        Assert.Equal([folder!], _platform.SavedDownloads);
        Assert.Contains("1 mod que faltava vem dos downloads", Texts());
        await ClickAsync("Agora não");

        await ClickAsync("Trocar…");
        Screen.Window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Screen.Pump();
        Assert.Null(_shell.MissingDialog);
        Assert.True(_shell.IsFree);
        Assert.Equal(before, DiskMods.Snapshot(_kit.Game.Paks));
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

    /// <summary>O perfil escolhido aparece ao lado, com os mods que entram, saem, mudam de lugar e foram atualizados.</summary>
    [AvaloniaFact(Timeout = 60000)]
    [Triggers("ProfilesView", "Classes.enters")]
    public async Task O_perfil_escolhido_diz_o_que_a_troca_faria()
    {
        for (var i = 1; i <= 9; i++) Add($"Trajes/T{i}_P", $"t{i}");
        Add("Fica_P", "f");
        Add("Muda_P", "m");
        await OpenAsync();
        await SaveAsync("Trajes");
        Directory.Delete(Path.Combine(_kit.Game.Mods, "Trajes"), recursive: true);
        foreach (var file in Directory.GetFiles(_kit.Game.Mods)) File.Delete(file);
        for (var i = 1; i <= 9; i++) Add($"Trajes/T{i}_P", $"t{i}", "~mods_disabled");
        Add("Fica_P", "f2");
        Add("Outra pasta/Muda_P", "m");
        Add("Sai_P", "s");
        await Page.ReloadCommand.ExecuteAsync(null);
        await SaveAsync("Agora");
        Screen.Save("31-perfil-escolhido");
        Assert.Contains("Perfis guardados", Texts());

        // Continua no que já estava escolhido, e não vai para o que acabou de ser guardado.
        Assert.Equal("Trajes", Page.Selected?.Name);
        Assert.Equal(["3", "11", "mods ligados depois da troca"], Totals());
        // Entre os dois números, a seta.
        var totals = ((Grid)Screen.Find<TextBlock>(t => t.DataContext is ProfileItem && t.Classes.Contains("count") && t.Text == "11").Parent!).Children.Where(c => c.IsEffectivelyVisible).OrderBy(c => Screen.AreaOf(c).X);
        Assert.Equal(["3", "seta", "11"], totals.Take(3).Select(c => c is TextBlock number ? number.Text : c is Avalonia.Controls.Shapes.Path ? "seta" : c.GetType().Name));
        Assert.Equal(
        [
            "9 entram | T1_P | T2_P | T3_P | T4_P | T5_P | T6_P | T7_P | e mais 2",
            "1 sai | Sai_P",
            "1 muda de lugar | Muda_P",
            "1 atualizado | Fica_P | Desde que o perfil foi guardado. Vale a versão de agora.",
        ], Columns());
        // Um mais nos que entram, um menos nos que saem, e nada nos que só mudam de lugar ou foram atualizados.
        Assert.Equal([.. Enumerable.Repeat("+ azul", 7), "− laranja", "", ""], Screen.All<Border>(b => b.Classes.Contains("row") && b.DataContext is string).Select(Screen.SignOf));
        Assert.All(["Trocar para ele: 9 entram, 1 sai, 1 muda de lugar.", "9 entram, 1 sai, 1 muda de lugar", "O conjunto de agora está guardado em Agora, e dá para voltar a ele quando quiser.", "Em uso"], t => Assert.Contains(t, Texts()));

        // O que está em uso não tem o que trocar.
        Choose("Agora");
        Assert.Equal(["3", "mods ligados agora, os deste perfil"], Totals());
        // Nem o número de antes, nem a seta.
        Assert.DoesNotContain(((Grid)Screen.Find<TextBlock>(t => t.DataContext is ProfileItem && t.Classes.Contains("count")).Parent!).Children, c => c.IsEffectivelyVisible && c is not TextBlock);
        Assert.Empty(Columns());
        Assert.Contains("É o conjunto que está ligado agora.", Texts());
        Assert.Empty(Screen.All<Button>(b => b.Content is "Trocar…"));
        await Page.ReloadCommand.ExecuteAsync(null);
        Assert.Equal("Agora", Page.Selected?.Name);

        // Sem o conjunto guardado, a tela diz isso antes da troca.
        await ClickAsync("Apagar");
        await ClickAsync("Apagar o perfil");
        Assert.Equal("Trajes", Page.Selected?.Name);
        Assert.Contains("O conjunto de agora não está guardado em nenhum perfil. Dá para guardá-lo antes de trocar.", Texts());

        // Numa janela estreita, tudo continua ao alcance.
        (Screen.Window.Width, Screen.Window.Height) = (960, 600);
        Screen.Pump();
        Screen.Save("32-perfil-escolhido-janela-estreita");
        var button = Screen.Button("Trocar…");
        Assert.InRange(button.TranslatePoint(new Point(button.Bounds.Width, button.Bounds.Height), Screen.Window)!.Value.Y, 0, 600);
        Screen.AssertNoBindingErrors();
    }

    /// <summary>A lista está em ordem alfabética, e o perfil em uso pode ser qualquer um dela.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task A_tela_abre_no_perfil_em_uso_onde_quer_que_ele_esteja_na_lista()
    {
        Add("A_P", "a");
        await _kit.SaveProfileAsync("Antes", false, TestContext.Current.CancellationToken);
        Add("B_P", "b");
        await _kit.SaveProfileAsync("Uso", false, TestContext.Current.CancellationToken);

        await OpenAsync();

        Assert.Equal([("Antes", false), ("Uso", true)], Page.Profiles.Select(p => (p.Name, p.IsInUse)));
        Assert.Equal("Uso", Page.Selected?.Name);
        Assert.Equal("Uso", Screen.Find<SelectableTextBlock>(t => t.DataContext is ProfileItem && t.Classes.Contains("title")).Text);
        Screen.AssertNoBindingErrors();
    }

    /// <summary>O perfil em uso não tem o que trocar, mas diz o que falta dele, até cinco nomes, e o que foi atualizado.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task O_perfil_em_uso_diz_o_que_falta_e_o_que_foi_atualizado()
    {
        for (var i = 1; i <= 6; i++) Add($"Some{i}_P", $"s{i}");
        Add("Fica_P", "f");
        Add("Novo_P", "n");
        await OpenAsync();
        await SaveAsync("Trajes");
        foreach (var file in Directory.GetFiles(_kit.Game.Mods).Where(f => !Path.GetFileName(f).StartsWith("Fica", StringComparison.Ordinal))) File.Delete(file);
        Add("Novo_P", "outro");
        await Page.ReloadCommand.ExecuteAsync(null);

        Screen.Save("36-perfil-em-uso-com-faltas");

        Assert.True(Page.Selected!.IsInUse);
        Assert.Equal(["2", "mods ligados agora, os deste perfil"], Totals());
        Assert.Equal(["1 atualizado | Novo_P | Desde que o perfil foi guardado. Vale a versão de agora."], Columns());
        Assert.Contains("Faltam 6 mods: Some1_P, Some2_P, Some3_P, Some4_P, Some5_P e mais 1.", Texts());
        Screen.AssertNoBindingErrors();
    }

    /// <summary>Em cada parte do que a troca faria, até sete nomes e a conta do resto.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Cada_parte_do_que_a_troca_faria_mostra_ate_sete_mods()
    {
        Each(i => { Add($"Entra{i}_P", $"e{i}"); Add($"Muda{i}_P", $"m{i}"); Add($"Novo{i}_P", $"n{i}"); });
        await OpenAsync();
        await SaveAsync("Trajes");
        foreach (var file in Directory.GetFiles(_kit.Game.Mods)) File.Delete(file);
        Each(i => { Add($"Entra{i}_P", $"e{i}", "~mods_disabled"); Add($"Outra pasta/Muda{i}_P", $"m{i}"); Add($"Novo{i}_P", $"outro{i}"); Add($"Sai{i}_P", $"s{i}"); });
        await Page.ReloadCommand.ExecuteAsync(null);
        Screen.Save("35-perfil-com-oito-de-cada");

        Assert.Equal(
        [
            $"8 entram | {Seven("Entra")}", $"8 saem | {Seven("Sai")}", $"8 mudam de lugar | {Seven("Muda")}",
            $"8 atualizados | {Seven("Novo")} | Desde que o perfil foi guardado. Vale a versão de agora.",
        ], Columns());
        Screen.AssertNoBindingErrors();

        static void Each(Action<int> add)
        {
            for (var i = 1; i <= 8; i++) add(i);
        }

        static string Seven(string name) => string.Join(" | ", Enumerable.Range(1, 7).Select(i => $"{name}{i}_P")) + " | e mais 1";
    }

    /// <summary>Um perfil que não dá para usar diz por quê, e não promete uma troca.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Um_perfil_que_nao_da_para_usar_diz_por_que()
    {
        Add("Traje_P", "t");
        await OpenAsync();
        await SaveAsync("Estragado");
        var file = Path.Combine(Path.GetDirectoryName(_kit.Game.Root)!, "perfis", "Estragado.json");
        var saved = File.ReadAllText(file);
        File.WriteAllText(file, saved.Replace("\"Traje_P.", "\"../Traje_P.", StringComparison.Ordinal));
        Assert.NotEqual(saved, File.ReadAllText(file));
        await Page.ReloadCommand.ExecuteAsync(null);
        Screen.Save("34-perfil-que-nao-da-para-usar");

        Assert.Equal(["1", "mod ligado neste perfil"], Totals());
        Assert.Empty(Columns());
        Assert.Contains("não dá para usar agora", Texts());
        Assert.Contains("Não dá para trocar para ele agora.", Texts());
        Assert.Contains(Texts(), t => t?.StartsWith("O perfil Estragado aponta para fora de ~mods: ../Traje_P.", StringComparison.Ordinal) == true);
        Assert.Empty(Screen.All<Button>(b => b.Content is "Trocar…" or "Procurar o que falta…"));
        Screen.AssertNoBindingErrors();
    }

    /// <summary>O nome quebra em linhas no espaço que há, e não passa por cima dos botões ao lado.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Um_nome_comprido_nao_passa_por_cima_dos_botoes()
    {
        // Perto do limite de 80 caracteres.
        const string Long = "Traje de Noite com Asas, sem Jaqueta e em Alta Resolução, para a Eve e a Kaya";
        Add("A_P", "a");
        await OpenAsync();
        await SaveAsync(Long);
        foreach (var width in new[] { 1280, 960 })
        {
            Screen.Window.Width = width;
            Screen.Save($"33-perfil-com-nome-comprido-{width}");
            var title = Screen.Find<SelectableTextBlock>(t => t.Text == Long && t.Classes.Contains("title"));
            Assert.True(title.TextLayout.TextLines.Count > 1, $"Com {width} px, o nome saiu numa linha só.");
            Screen.AssertApart(Screen.Find<ListBox>(l => l.DataContext == Page), title, Screen.Button("Mudar o nome"), Screen.Button("Apagar"));
            Screen.AssertBesideList(Page, title);
        }
    }

    [AvaloniaFact(Timeout = 60000)]
    [Triggers("ProfilesView", "GoBackCommand (Escape)", "OnNameBoxChanged", "RenameCommand (Return)")]
    public async Task F2_muda_o_nome_do_perfil_escolhido()
    {
        Add("A_P", "a");
        await OpenAsync();
        Assert.Equal(["F5"], Page.Shortcuts.Select(s => s.Key));
        await SaveAsync("Um");
        await SaveAsync("Dois");
        Choose("Dois");
        Assert.Equal(["F2", "F5"], Page.Shortcuts.Select(s => s.Key));

        // O nome de agora já vem selecionado, e o novo entra no lugar dele. Com Esc, o que foi escrito se perde.
        await PressAsync(PhysicalKey.F2);
        Assert.Equal("Dois", FieldText());
        Screen.Window.KeyTextInput("Quatro");
        Assert.Equal("Quatro", FieldText());
        await PressAsync(PhysicalKey.Escape);
        Assert.Equal(["Dois", "Um"], Page.Profiles.Select(p => p.Name));
        Assert.Equal(("Dois", false), (Page.Selected?.Name, Page.Selected?.IsRenaming));

        // O nome novo vai para o fim da lista, e o perfil continua escolhido.
        await PressAsync(PhysicalKey.F2);
        Assert.Equal("Dois", FieldText());
        Screen.Window.KeyTextInput("Viagem");
        await PressAsync(PhysicalKey.Enter);
        Assert.Equal(["Um", "Viagem"], Page.Profiles.Select(p => p.Name));
        Assert.Equal("Viagem", Page.Selected?.Name);
        Screen.AssertNoBindingErrors();

        string? FieldText() => Assert.IsType<TextBox>(Screen.Window.FocusManager!.GetFocusedElement()).Text;

        Task PressAsync(PhysicalKey key)
        {
            Screen.Window.KeyPressQwerty(key, RawInputModifiers.None);
            return WaitAsync();
        }
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task O_leitor_de_tela_diz_o_nome_de_cada_perfil()
    {
        Add("A_P", "a");
        await OpenAsync();
        await SaveAsync("Combate");
        await SaveAsync("Fotos");

        Assert.Equal(["Combate", "Fotos"], Screen.SpokenIn(Page));
        Screen.AssertNoBindingErrors();
    }

    /// <summary>Clica num perfil da lista.</summary>
    private void Choose(string name)
    {
        Screen.Click(Screen.Find<TextBlock>(t => t.DataContext is ProfileItem && t.Text == name));
        Assert.Equal(name, Page.Selected?.Name);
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
        await ClickAsync("Guardar");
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

    /// <summary>O que está escrito em cada coluna do que a troca faria: o título, os nomes e a nota, como saem na tela.</summary>
    private IEnumerable<string> Columns() => Screen.All<StackPanel>(p => p.DataContext is ProfileChanges && p.Children.OfType<SectionTitle>().Any())
        .Select(p => string.Join(" | ", p.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text)).Select(t => t.Text)));

    /// <summary>Quantos mods estão ligados e quantos ficariam, com a frase ao lado.</summary>
    private IEnumerable<string?> Totals() => ((Grid)Screen.Find<TextBlock>(t => t.DataContext is ProfileItem && t.Classes.Contains("count")).Parent!).Children.OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text);

    private List<string> Texts()
    {
        Screen.Pump();
        return [.. Screen.All<TextBlock>().Select(t => t.Text ?? "")];
    }
}

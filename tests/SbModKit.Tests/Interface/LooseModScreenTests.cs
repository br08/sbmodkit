using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using SbModKit.App.ViewModels;
using SbModKit.Core.Domain;
using SbModKit.Tests.Support;

namespace SbModKit.Tests.Interface;

/// <summary>Um mod aberto de um arquivo só para ver: ele não está no jogo e não pode ficar preso na lista.</summary>
public sealed class LooseModScreenTests : IDisposable
{
    private const string Damage = "Modified Execution Damage_P";

    private readonly DiskKit _kit = new();
    private readonly FakePlatform _platform;
    private readonly ShellViewModel _shell;
    private Screen? _screen;

    public LooseModScreenTests()
    {
        _platform = new FakePlatform(_ => _kit);
        _shell = new ShellViewModel(_platform);
        foreach (var content in (string[])["dano", "aio"]) _kit.Brings[content] = [("/Game/Local/Data/SkillTable", 1)];
        // Outro mod da mesma página do Nexus: na lista, os dois têm o mesmo nome.
        DiskMods.Add(_kit.Game, "Dano/Eve-All-in-One-Mod_P", "aio", "~mods_disabled");
        foreach (var name in (string[])[Damage, "Eve-All-in-One-Mod_P"]) _kit.Pages[name] = "Modified Execution Damage";
        _kit.AddDownload("Modified Execution Damage-1920-1-00-1755850328.zip", 5, [(Damage, "dano")]);
    }

    private Screen Screen => _screen!;

    private ModsViewModel Mods => _shell.Pages.OfType<ModsViewModel>().Single();

    private DownloadsViewModel Downloads => _shell.Pages.OfType<DownloadsViewModel>().Single();

    private MergeViewModel Merge => _shell.Pages.OfType<MergeViewModel>().Single();

    public void Dispose()
    {
        _screen?.Dispose();
        _kit.Dispose();
    }

    [AvaloniaTheory(Timeout = 60000)]
    [InlineData(1280, 820, false)]
    [InlineData(960, 600, true)]
    [Triggers("ModDetailView", "CloseCommand")]
    public async Task A_tela_diz_que_ele_nao_esta_no_jogo_e_deixa_tirar_da_lista(int width, int height, bool dark)
    {
        await OpenAsync(width, height);
        if (dark) Screen.Window.RequestedThemeVariant = ThemeVariant.Dark;
        await SeeDownloadAsync();
        var before = DiskMods.Snapshot(_kit.Game.Root);

        Assert.True(Mods.Detail!.Item.IsLoose);
        Assert.EndsWith("não instalado, só aberto para ver", Mods.Detail.Item.Subtitle);
        Assert.Equal(["não instalado"], Tags(Damage));
        Assert.DoesNotContain("não instalado", Tags("Eve-All-in-One-Mod_P"));
        Screen.Save(dark ? "56-aberto-de-um-arquivo-escuro-estreito" : "55-aberto-de-um-arquivo");

        await ClickAsync("Tirar da lista");

        Assert.Empty(_shell.LooseMods);
        Assert.Equal(["Eve-All-in-One-Mod_P"], Mods.Items.Select(i => i.Mod.Name));
        Assert.Null(Mods.Detail);
        Assert.Equal(before, DiskMods.Snapshot(_kit.Game.Root));
        Assert.True(File.Exists(_kit.Downloads.Single().File));
        // O botão é só dos que não estão no jogo.
        Mods.Selected = Mods.Items.Single();
        Screen.Pump();
        Assert.DoesNotContain(Screen.All<Button>(), b => b.Content is "Tirar da lista");
        Screen.AssertNoBindingErrors();
    }

    /// <summary>O caso que apareceu em uso: ver o que muda, instalar, e o que foi aberto continuava lá.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Instalado_o_mod_so_o_do_jogo_fica_na_lista()
    {
        await OpenAsync();
        await SeeDownloadAsync();
        await InstallAsync();

        _shell.Page = Mods;
        await Screen.WaitAsync();

        Assert.Empty(_shell.LooseMods);
        Assert.Equal([("Eve-All-in-One-Mod_P", "desligado"), (Damage, "ligado")], Mods.Items.Select(i => (i.Mod.Name, i.State)));
        // O que estava aberto agora é o instalado, com a chave e a pasta.
        Assert.Equal((Damage, "ligado"), (Mods.Selected?.Mod.Name, Mods.Detail!.Item.State));
        Assert.DoesNotContain(Screen.All<Button>(), b => b.Content is "Tirar da lista");
        Screen.Save("57-instalado-depois-de-aberto");

        // Desligá-lo também não traz o outro de volta.
        await _shell.ToggleModAsync(Mods.Detail.Item.Mod, isOn: false);
        await _shell.SwitchDialog!.ConfirmCommand.ExecuteAsync(null);
        await Screen.WaitAsync();
        Assert.Equal(["desligado", "desligado"], Mods.Items.Select(i => i.State));
        Screen.AssertNoBindingErrors();
    }

    /// <summary>Abrir o zip de um mod que já está no jogo mostra o do jogo, nas duas telas que abrem arquivos.</summary>
    [AvaloniaFact(Timeout = 60000)]
    [Triggers("ModsView", "OpenFileCommand")]
    public async Task Abrir_o_arquivo_de_um_mod_instalado_mostra_o_instalado()
    {
        DiskMods.Add(_kit.Game, "Dano/" + Damage, "dano", "~mods_disabled");
        _kit.Loose = _kit.Downloads.Single().Mods.Single();
        _platform.PickedMod = _kit.Downloads.Single().File;
        await OpenAsync();

        await ClickAsync("Abrir arquivo…");
        Assert.Equal((Damage, "desligado", 2), (Mods.Selected?.Mod.Name, Mods.Detail!.Item.State, Mods.Items.Count));

        _shell.Page = Merge;
        await Screen.WaitAsync();
        await Merge.AddFileCommand.ExecuteAsync(null);
        await Screen.WaitAsync();
        Assert.Equal([(Damage, "desligado")], Merge.Candidates.Where(c => c.IsChosen).Select(c => (c.Item.Mod.Name, c.Item.State)));
        Assert.Empty(_shell.LooseMods);
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task Escolhido_para_juntar_continua_escolhido_depois_de_instalado()
    {
        _kit.Loose = _kit.Downloads.Single().Mods.Single();
        _platform.PickedMod = _kit.Downloads.Single().File;
        await OpenAsync();
        _shell.Page = Merge;
        await Screen.WaitAsync();
        await Merge.AddFileCommand.ExecuteAsync(null);
        await Screen.WaitAsync();
        Assert.Equal([(Damage, "não instalado")], Merge.Candidates.Where(c => c.IsChosen).Select(c => (c.Item.Mod.Name, c.Item.State)));

        await InstallAsync();
        _shell.Page = Merge;
        await Screen.WaitAsync();

        Assert.Equal([(Damage, "ligado")], Merge.Candidates.Where(c => c.IsChosen).Select(c => (c.Item.Mod.Name, c.Item.State)));
        Assert.Equal(2, Merge.Candidates.Count);
        Screen.AssertNoBindingErrors();
    }

    /// <summary>Tirado da lista, ele sai também da tela Juntar Mods.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Tirar_da_lista_vale_tambem_para_a_tela_de_juntar()
    {
        await OpenAsync();
        _shell.Page = Merge;
        await Screen.WaitAsync();
        await SeeDownloadAsync();
        await ClickAsync("Tirar da lista");

        _shell.Page = Merge;
        await Screen.WaitAsync();

        Assert.Equal(["Eve-All-in-One-Mod_P"], Merge.Candidates.Select(c => c.Item.Mod.Name));
    }

    private async Task OpenAsync(int width = 1280, int height = 820)
    {
        _screen = new Screen(_shell, width, height);
        await _shell.StartAsync();
        // Sem isto, a tela de juntar só mostra os que mudam tabelas ou shows.
        Merge.ShowAll = true;
        await Screen.WaitAsync();
    }

    private async Task SeeDownloadAsync()
    {
        await ShowDownloadAsync();
        await ClickAsync("Ver o que muda");
        Assert.Same(Mods, _shell.Page);
    }

    private async Task InstallAsync()
    {
        await ShowDownloadAsync();
        await ClickAsync("Instalar…");
        await _shell.Dialog!.ConfirmCommand.ExecuteAsync(null);
        await Screen.WaitAsync();
    }

    private async Task ShowDownloadAsync()
    {
        _shell.Page = Downloads;
        await Screen.WaitAsync();
        Downloads.Selected = Downloads.Items.Single();
        await Screen.WaitAsync();
    }

    private async Task ClickAsync(string text)
    {
        Screen.Click(Screen.Button(text));
        await Screen.WaitAsync();
    }

    /// <summary>As marcas de um mod na lista da tela Mods.</summary>
    private List<string?> Tags(string name) =>
        [.. Screen.All<Border>(b => b.Classes.Contains("tag") && b.DataContext is ModItem item && item.Mod.Name == name).Select(b => (b.Child as TextBlock)?.Text)];
}

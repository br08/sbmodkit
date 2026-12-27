using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using SbModKit.App.ViewModels;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Workspace;

namespace SbModKit.Tests.Interface;

/// <summary>Na tela Pacotes, dois cliques abrem o mod na tela Mods, e só aparece a instalação que ainda pode ser desfeita.</summary>
public sealed class PackagesScreenTests : IDisposable
{
    private const string Merged = "00_Merged_P";

    private readonly FakeKit _kit = new();
    private ShellViewModel _shell = null!;
    private Screen? _screen;

    private Screen Screen => _screen!;

    private ModsViewModel Mods => _shell.Pages.OfType<ModsViewModel>().Single();

    private PackagesViewModel Packages => _shell.Pages.OfType<PackagesViewModel>().Single();

    public void Dispose() => _screen?.Dispose();

    [AvaloniaFact]
    public async Task Dois_cliques_num_pacote_instalado_o_escolhem_na_tela_Mods()
    {
        _kit.Mods.AddRange([Samples.Mod("Outro_P", Samples.Skills), Samples.Mod($"Meu merge/{Merged}", Samples.Skills)]);
        _kit.Packages.Add(Package(Merged, isInstalled: true));
        await OpenAsync();
        // O filtro e a busca de antes esconderiam o mod.
        Mods.Query = "Outro";
        Mods.Filter = 5;
        ShowPackages();

        Screen.Click(Card(Merged));
        Assert.IsType<PackagesViewModel>(_shell.Page);
        // Um clique sozinho, mais tarde, não pode contar como o segundo do anterior.
        await Task.Delay(700, TestContext.Current.CancellationToken);
        Screen.DoubleClick(Card(Merged));

        AssertShown($"Meu merge/{Merged}");
        Assert.Equal(("", 0), (Mods.Query, Mods.Filter));
        Assert.Empty(_shell.LooseMods);
        Assert.Null(_shell.Notice);
        Screen.Save("80-pacote-na-tela-mods");
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact]
    public async Task Um_pacote_que_nao_esta_no_jogo_abre_como_um_arquivo()
    {
        _kit.Mods.Add(Samples.Mod("Outro_P", Samples.Skills));
        _kit.Packages.Add(Package(Merged, isInstalled: false));
        _kit.Loose = Samples.Mod(Merged, Samples.Skills) with { Enabled = false, EnabledSource = ModPackage.NotInstalled };
        await OpenAsync();
        ShowPackages();

        Screen.DoubleClick(Card(Merged));

        AssertShown(Merged);
        Assert.Equal(Merged, Assert.Single(_shell.LooseMods).Id);
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact]
    public async Task Um_pacote_desligado_abre_onde_esta_e_nao_como_um_arquivo()
    {
        var off = Samples.Mod($"Meu merge/{Merged}", Samples.Skills) with { Enabled = false, EnabledSource = ModPackage.InDisabledFolder };
        _kit.Mods.AddRange([Samples.Mod("Outro_P", Samples.Skills), off]);
        _kit.Packages.Add(Package(Merged, isInstalled: false));
        _kit.Loose = Samples.Mod(Merged, Samples.Skills) with { Enabled = false, EnabledSource = ModPackage.NotInstalled, Fingerprint = off.Fingerprint };
        await OpenAsync();
        ShowPackages();

        Screen.DoubleClick(Card(Merged));

        AssertShown(off.Id);
        Assert.Empty(_shell.LooseMods);
    }

    [AvaloniaFact]
    public async Task Um_pacote_que_nao_abre_deixa_a_tela_como_esta_e_diz_por_que()
    {
        _kit.Packages.Add(Package(Merged, isInstalled: false));
        await OpenAsync();
        ShowPackages();

        Screen.DoubleClick(Card(Merged));

        Assert.IsType<PackagesViewModel>(_shell.Page);
        Assert.Equal(new Notice($"Não achei nenhum mod em \"/saida/{Merged}\".", IsError: true), _shell.Notice);
    }

    [AvaloniaFact]
    public async Task Dois_cliques_nos_botoes_e_no_campo_do_nome_nao_saem_da_tela()
    {
        _kit.Mods.Add(Samples.Mod(Merged, Samples.Skills));
        _kit.Packages.Add(Package(Merged, isInstalled: true));
        await OpenAsync();
        ShowPackages();

        Screen.DoubleClick(Screen.All<Button>(b => b.DataContext is PackageItem && b.Content is "Abrir a pasta").Single());
        Assert.IsType<PackagesViewModel>(_shell.Page);

        await Task.Delay(700, TestContext.Current.CancellationToken);
        Screen.Click(Screen.Button("Renomear…"));
        await Task.Delay(700, TestContext.Current.CancellationToken);
        Screen.DoubleClick(Screen.Find<TextBox>(t => AutomationProperties.GetName(t) == "Nome novo"));
        Assert.IsType<PackagesViewModel>(_shell.Page);
        Assert.True(Assert.Single(Packages.Packages).Rename.IsOpen);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Dois_cliques_numa_instalacao_abrem_o_que_foi_instalado(bool isWhereItWasPut)
    {
        var dress = Samples.Mod("Traje de Noite/Traje_P", Samples.Skills);
        var installed = isWhereItWasPut ? dress : dress with { Id = "Outra pasta/Traje_P", Files = [], Enabled = false, EnabledSource = ModPackage.InDisabledFolder };
        _kit.Mods.AddRange([Samples.Mod("Outro_P", Samples.Skills), installed]);
        _kit.Installations.Add(("/r/1", Record("Traje de Noite", dress) with { Archive = "/baixados/Traje de Noite.zip" }));
        await OpenAsync();
        ShowPackages();

        Screen.DoubleClick(Row("Traje de Noite"));

        AssertShown(installed.Id);
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact]
    public async Task Uma_instalacao_cujo_mod_nao_esta_mais_no_jogo_diz_isso()
    {
        _kit.Mods.Add(Samples.Mod("Outro_P", Samples.Skills));
        _kit.Installations.Add(("/r/1", Record("Traje de Noite", Samples.Mod("Traje_P")) with { Archive = "/baixados/Traje de Noite.zip" }));
        await OpenAsync();
        ShowPackages();

        Screen.DoubleClick(Row("Traje de Noite"));

        Assert.IsType<PackagesViewModel>(_shell.Page);
        Assert.Equal(new Notice("Não achei no jogo nenhum mod desta instalação de Traje de Noite.", IsError: false), _shell.Notice);
    }

    [AvaloniaFact]
    public async Task As_instalacoes_desfeitas_nao_aparecem()
    {
        var undone = Record("Desfeito_P", Samples.Mod("Desfeito_P")) with { UndoneAt = DateTimeOffset.Now };
        _kit.Installations.AddRange([("/r/1", undone), ("/r/2", Record(Merged, Samples.Mod(Merged))), ("/r/3", Record("Parou_P", Samples.Mod("Parou_P")) with { FinishedAt = null })]);
        await OpenAsync();
        ShowPackages();

        Assert.Equal([(Merged, "Feita"), ("Parou_P", "Interrompida")], Packages.Installations.Select(i => (i.Package, i.State)));
        Assert.Equal(2, Screen.All<Button>(b => b.Content is "Desfazer…").Count());
        Screen.Save("81-pacotes-sem-desfeitas");

        // Se só há desfeitas, nem o título aparece.
        _kit.Installations.RemoveRange(1, 2);
        await Packages.ReloadCommand.ExecuteAsync(null);
        Screen.Pump();
        Assert.Empty(Packages.Installations);
        Assert.Empty(Screen.All<TextBlock>(t => t.Text == "Instalações"));
        Screen.AssertNoBindingErrors();
    }

    private void AssertShown(string id)
    {
        Assert.Same(Mods, _shell.Page);
        Assert.Equal(id, Mods.Selected?.Mod.Id);
        Assert.Same(Mods.Selected, Mods.Detail?.Item);
    }

    private TextBlock Card(string name) => Screen.Find<TextBlock>(t => t.DataContext is PackageItem && t.Text == name);

    private TextBlock Row(string name) => Screen.Find<TextBlock>(t => t.DataContext is InstallationItem && t.Text == name);

    private void ShowPackages() => Screen.Click(Screen.Find<ListBoxItem>(i => i.DataContext is PackagesViewModel));

    private static GeneratedPackage Package(string name, bool isInstalled) =>
        new($"/saida/{name}", Samples.Manifest(name, PackageKind.Merge, Samples.Build, "A_P", "B_P"), IsCurrent: true, IsInstalled: isInstalled);

    private static InstallRecord Record(string package, ModPackage mod) => new()
    {
        Package = package,
        StartedAt = DateTimeOffset.UnixEpoch,
        FinishedAt = DateTimeOffset.UnixEpoch,
        Disabled = [],
        Steps = [.. mod.Files.Select(f => new InstallStep(StepKind.Copy, mod.Id, "/cache/" + Path.GetFileName(f), f))],
    };

    private async Task OpenAsync()
    {
        _shell = new ShellViewModel(new FakePlatform(_ => _kit));
        _screen = new Screen(_shell);
        await _shell.StartAsync();
        Screen.Pump();
    }
}

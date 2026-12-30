using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using SbModKit.App.ViewModels;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Merge;
using SbModKit.Workspace;

namespace SbModKit.Tests.Interface;

/// <summary>O usuário escolhe o nome com que um mod ou pacote aparece, sem mudar o arquivo dele.</summary>
public sealed class RenameScreenTests : IDisposable
{
    private const string File = "00_AllInOne_ESE_P";
    private const string Page = "Eve All-in-One Mod";

    private readonly FakeKit _kit = new();
    private ShellViewModel _shell = null!;
    private Screen? _screen;

    private Screen Screen => _screen!;

    private ModsViewModel Mods => _shell.Pages.OfType<ModsViewModel>().Single();

    private PackagesViewModel Packages => _shell.Pages.OfType<PackagesViewModel>().Single();

    public void Dispose() => _screen?.Dispose();

    [AvaloniaFact]
    [Triggers("RenameView", "SaveCommand (Return)")]
    public async Task Um_pacote_feito_aqui_ganha_o_nome_que_o_usuario_escolhe()
    {
        await OpenAsync();
        Select(File);
        Assert.Null(Mods.Detail!.Item.FileName);

        OpenBox();
        Screen.Save("70-renomear-aberto");
        // O nome de agora vem selecionado: dá para digitar por cima dele, sem clicar no campo.
        Assert.Equal(File, Box.Text);
        Screen.Window.KeyTextInput("Tudo junto, do meu jeito");
        Screen.Window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Screen.Pump();

        Assert.Equal("Tudo junto, do meu jeito", _kit.Given[File]);
        Assert.Empty(Boxes);
        Assert.Equal([(Page, "EAIO_P"), ("Traje_P", null), ("Tudo junto, do meu jeito", File)], Mods.Items.Select(i => (i.Name, i.FileName)));
        Assert.Equal(("Tudo junto, do meu jeito", File), (Mods.Detail.Item.Name, Mods.Detail.Item.FileName));
        Assert.Same(Mods.Detail.Item, Mods.Selected);
        Assert.Null(_shell.Notice);
        Screen.Save("71-renomeado");

        foreach (var query in (string[])["do meu jeito", "allinone"])
        {
            Mods.Query = query;
            Assert.Equal([File], Mods.Items.Select(i => i.Mod.Name));
        }

        // O pacote editado a partir dele continua saindo com o nome do arquivo.
        Assert.StartsWith("00_AllInOne_ESE", Mods.Detail.PackageName, StringComparison.Ordinal);
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact]
    [Triggers("RenameView", "RestoreCommand")]
    public async Task O_nome_dado_a_um_mod_do_Nexus_pode_ser_desfeito()
    {
        await OpenAsync();
        Select("EAIO_P");
        await RenameAsync("Combate da Eve");

        var item = Mods.Items.Single(i => i.Mod.Name == "EAIO_P");
        Assert.Equal(("Combate da Eve", "EAIO_P"), (item.Name, item.FileName));
        Assert.Equal($"Combate da Eve\n{Page}\nAiO/EAIO_P", item.Tip);
        Assert.True(item.Matches("all-in-one"));

        OpenBox();
        Assert.Equal("Combate da Eve", Box.Text);
        Screen.Click(Screen.Button("Usar o nome do Nexus"));
        Assert.Empty(_kit.Given);
        Assert.Equal((Page, "EAIO_P"), (Mods.Detail!.Item.Name, Mods.Detail.Item.FileName));

        // Sem um nome dado, não há a que voltar.
        OpenBox();
        Assert.Empty(Screen.All<Button>(b => b.Content is "Usar o nome do Nexus"));
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact]
    [Triggers("ModDetailView", "OnNameDoubleTapped")]
    public async Task Dois_cliques_no_nome_do_mod_escolhido_abrem_o_campo()
    {
        await OpenAsync();
        // Na lista, dois cliques só escolhem o mod.
        Screen.DoubleClick(Screen.Find<ListBoxItem>(i => i.DataContext is ModItem { Mod.Name: File }));
        Assert.Equal(File, Mods.Detail!.Item.Name);
        Assert.Empty(Boxes);

        var title = Screen.Find<SelectableTextBlock>(t => t.Classes.Contains("title") && t.Text == File);
        Assert.True(title.Bounds.Width < 300);
        Screen.Click(title);
        Assert.Empty(Boxes);

        // Um clique sozinho, mais tarde, não pode contar como o segundo do anterior.
        await Task.Delay(700, TestContext.Current.CancellationToken);
        Screen.DoubleClick(title);
        Assert.Equal(File, Box.Text);
        Assert.True(Box.IsFocused);
        Assert.Equal("", title.SelectedText);
        Screen.Save("75-renomear-com-dois-cliques");
        // O nome de agora vem selecionado.
        Screen.Window.KeyTextInput("Tudo junto");
        Assert.Equal("Tudo junto", Box.Text);

        // Com o campo aberto, o que foi digitado continua.
        await Task.Delay(700, TestContext.Current.CancellationToken);
        Screen.DoubleClick(title);
        Assert.Equal("Tudo junto", Box.Text);

        Box.Focus();
        Screen.Window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Screen.Pump();
        Assert.Equal("Tudo junto", _kit.Given[File]);
        Assert.Equal(("Tudo junto", File), (Mods.Detail.Item.Name, Mods.Detail.Item.FileName));
        Assert.Empty(Boxes);
        Screen.AssertNoBindingErrors();
    }

    /// <summary>O lápis só aparece com o campo fechado.</summary>
    [AvaloniaFact]
    [Triggers("ModDetailView", "StartCommand")]
    public async Task O_lapis_ao_lado_do_nome_do_mod_abre_o_campo()
    {
        await OpenAsync();
        Select(File);
        Assert.Empty(Boxes);

        Screen.Click(Assert.Single(Pencils()));

        Assert.Equal((File, true), (Box.Text, Box.IsFocused));
        Assert.Empty(Pencils());
        // O nome de agora vem selecionado, e o novo entra no lugar dele.
        Screen.Window.KeyTextInput("Tudo junto");
        Screen.Window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Screen.Pump();
        Assert.Equal("Tudo junto", _kit.Given[File]);
        Assert.Single(Pencils());
        Screen.AssertNoBindingErrors();

        IEnumerable<Button> Pencils() => Screen.All<Button>(b => ToolTip.GetTip(b) is "Mudar o nome");
    }

    [AvaloniaFact]
    [Triggers("RenameView", "GoBackCommand", "GoBackCommand (Escape)")]
    public async Task Desistir_ou_deixar_o_nome_em_branco_nao_muda_nada()
    {
        await OpenAsync();
        Select(File);

        OpenBox();
        Screen.Window.KeyTextInput("Outro");
        Screen.Window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Screen.Pump();
        Assert.Empty(Boxes);

        OpenBox();
        Assert.Equal(File, Box.Text);
        Box.Text = "   ";
        Screen.Pump();
        Assert.False(Screen.Button("Guardar o nome").IsEffectivelyEnabled);
        Screen.Click(Screen.Button("Deixar como está"));
        Assert.Empty(Boxes);

        // Guardar sem mudar nada também só fecha.
        OpenBox();
        Screen.Click(Screen.Button("Guardar o nome"));
        Assert.Empty(Boxes);
        Assert.Empty(_kit.Given);
    }

    [AvaloniaFact]
    public async Task Se_o_nome_nao_pode_ser_guardado_o_campo_continua_aberto_com_o_que_foi_digitado()
    {
        await OpenAsync();
        Select(File);
        var rename = Mods.Detail!.Rename;
        rename.StartCommand.Execute(null);
        rename.NewName = new string('a', GivenNameStore.MaxLength + 1);
        await rename.SaveCommand.ExecuteAsync(null);

        Assert.True(rename.IsOpen);
        Assert.Same(rename, Mods.Detail.Rename);
        Assert.True(_shell.Notice?.IsError);
        Assert.Equal(GivenNameStore.MaxLength + 1, rename.NewName.Length);
    }

    [AvaloniaFact]
    public async Task O_pacote_aparece_com_o_nome_dado_na_tela_Pacotes_e_na_instalacao()
    {
        _kit.Packages.Add(Package("ZZ_Solto_P", isInstalled: false, "EAIO_P", "Traje_P"));
        _kit.Loose = Samples.Mod("ZZ_Solto_P", Samples.Skills) with { Enabled = false, EnabledSource = ModPackage.NotInstalled };
        _kit.Packages.Add(Package(File, isInstalled: true, "EAIO_P"));
        _kit.Installations.Add(("/r/1", new InstallRecord { Package = File, StartedAt = DateTimeOffset.UnixEpoch, Steps = [], Disabled = [] }));
        await OpenAsync();
        Screen.Click(Screen.Find<TabStripItem>(i => i.DataContext is PackagesViewModel));

        // Dois cliques no cartão levam à tela Mods, esteja o pacote instalado ou não, e lá mais dois, no nome, o renomeiam.
        foreach (var (file, name) in ((string, string)[])[("ZZ_Solto_P", "Combate e trajes"), (File, "Tudo junto")])
        {
            Screen.DoubleClick(Screen.Find<TextBlock>(t => t.DataContext is PackageItem && t.Text == file));
            Assert.Same(Mods, _shell.Page);
            OpenBox();
            Screen.Save($"72-renomear-pacote-{file}");
            Screen.Window.KeyTextInput(name);
            Screen.Click(Screen.Button("Guardar o nome"));
            Screen.Click(Screen.Find<TabStripItem>(i => i.DataContext is PackagesViewModel));
        }

        Assert.Equal([("Combate e trajes", "ZZ_Solto_P"), ("Tudo junto", File)], Packages.Packages.Select(p => (p.Name, p.FileName)));
        Assert.Equal([false, true], Packages.Packages.Select(p => p.CanUndo));
        Screen.Save("73-pacotes-renomeados");

        await _shell.InstallAsync("/saida/ZZ_Solto_P");
        Assert.Equal(["Combate e trajes"], _shell.Dialog!.Lines.Select(l => l.Mod));
        // Os caminhos continuam os dos arquivos.
        Assert.Contains("ZZ_Solto_P.utoc", _shell.Dialog.FilesText);
        Screen.Save("74-instalar-renomeado");
        await _shell.Dialog.ConfirmCommand.ExecuteAsync(null);
        Assert.StartsWith("Combate e trajes foi instalado.", _shell.Notice?.Text);
        Assert.Equal("ZZ_Solto_P", Assert.Single(_kit.Installed).Package);
        Screen.AssertNoBindingErrors();
    }

    /// <summary>O nome mostrado não pode virar o do pacote gerado: o jogo o carregaria em outra ordem.</summary>
    [AvaloniaFact]
    public async Task Refazer_um_pacote_renomeado_usa_o_nome_do_arquivo()
    {
        _kit.Given[File] = "Tudo junto";
        _kit.Packages.Add(Package(File, isInstalled: true, "EAIO_P") with { IsCurrent = false });
        await OpenAsync();
        var plan = Samples.Plan(new MergeRequest { Mods = [.. _kit.Mods.Take(2)] }, []);
        _kit.Rebase = new RebasePlan { Manifest = _kit.Packages[0].Manifest, Merge = plan, Choices = new Dictionary<string, Choice>(), Unused = [], Reverted = [], Notes = [] };
        _shell.Page = Packages;
        await Packages.ShowAsync();
        Assert.Equal("Tudo junto", Assert.Single(Packages.Packages).Name);

        await Packages.Packages[0].RebaseCommand.ExecuteAsync(null);

        Assert.Equal(File, Assert.IsType<MergeViewModel>(_shell.Page).PackageName);
    }

    [AvaloniaFact]
    public async Task Um_mod_aberto_de_um_arquivo_tambem_muda_de_nome()
    {
        var loose = Samples.Mod("Baixado_P", Samples.Skills) with { Enabled = false, EnabledSource = ModPackage.NotInstalled };
        await OpenAsync();
        await _shell.ShowModAsync(loose);
        Assert.Equal("Baixado_P", Mods.Detail?.Item.Name);

        await RenameAsync("Para testar depois");

        Assert.Equal("Para testar depois", Mods.Detail!.Item.Name);
        Assert.Equal("Para testar depois", Assert.Single(_shell.LooseMods).Title);
        Assert.Null(_kit.Mods.Single(m => m.Name == File).CustomName);
    }

    private IEnumerable<TextBox> Boxes => Screen.All<TextBox>(t => AutomationProperties.GetName(t) == "Nome novo");

    private TextBox Box => Assert.Single(Boxes);

    private void Select(string file) => Screen.Click(Screen.Find<ListBoxItem>(i => i.DataContext is ModItem item && item.Mod.Name == file));

    /// <summary>Abre o campo com dois cliques no nome do mod escolhido.</summary>
    private void OpenBox() => Screen.DoubleClick(Screen.Find<SelectableTextBlock>(t => t.Classes.Contains("title") && t.Text == Mods.Detail!.Item.Name));

    private async Task RenameAsync(string name)
    {
        var rename = Mods.Detail!.Rename;
        rename.StartCommand.Execute(null);
        rename.NewName = name;
        await rename.SaveCommand.ExecuteAsync(null);
        Screen.Pump();
    }

    private static GeneratedPackage Package(string name, bool isInstalled, params string[] mods) =>
        new($"/saida/{name}", Samples.Manifest(name, PackageKind.Merge, Samples.Build, mods), IsInstalled: isInstalled, IsCurrent: true);

    private async Task OpenAsync()
    {
        var aio = Samples.Mod("AiO/EAIO_P", Samples.Skills);
        _kit.Mods.AddRange(new GivenNames(_kit.Given).ApplyTo(
        [
            Samples.Mod($"{File}/{File}", Samples.Skills, Samples.Effects) with { Archive = null },
            aio with { Archive = aio.Archive! with { NexusId = 1234, PageName = Page } },
            Samples.Costume("Traje_P"),
        ]));
        _shell = new ShellViewModel(new FakePlatform(_ => _kit));
        _screen = new Screen(_shell);
        await _shell.StartAsync();
        Screen.Pump();
    }
}

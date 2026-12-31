using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using SbModKit.App.ViewModels;
using SbModKit.Core.Domain;
using SbModKit.Tests.Support;

namespace SbModKit.Tests.Interface;

/// <summary>A pasta de cada mod com o nome dele, pela janela e com o instalador de verdade num jogo falso.</summary>
public sealed class FoldersScreenTests : IDisposable
{
    private const string Hair = "/Game/Art/Cabelo";
    private const string File = "00_AllInOne_ESE_P";

    private readonly DiskKit _kit = new();
    private readonly ShellViewModel _shell;
    private Screen? _screen;

    public FoldersScreenTests() => _shell = new ShellViewModel(new FakePlatform(_ => _kit));

    private Screen Screen => _screen!;

    private ModsViewModel Mods => _shell.Pages.OfType<ModsViewModel>().Single();

    private ProfilesViewModel Profiles => _shell.Pages.OfType<ProfilesViewModel>().Single();

    public void Dispose()
    {
        _screen?.Dispose();
        _kit.Dispose();
    }

    [AvaloniaFact(Timeout = 60000)]
    [Triggers("ModsView", "NameFoldersCommand")]
    public async Task O_aviso_da_tela_Mods_leva_ao_plano_e_some_quando_as_pastas_tem_o_nome_dos_mods()
    {
        _kit.Brings["azul"] = _kit.Brings["rosa"] = [(Hair, 1)];
        DiskMods.Add(_kit.Game, "Azul/Azul_P", "azul");
        DiskMods.Add(_kit.Game, "Rosa/Rosa_P", "rosa");
        DiskMods.Add(_kit.Game, "Certo_P/Certo_P", "certo");
        DiskMods.Add(_kit.Game, "9_Trajes/Traje_P", "traje", root: "~mods_disabled");
        (_kit.Pages["Azul_P"], _kit.Pages["Rosa_P"], _kit.Pages["Traje_P"]) = ("Hair in Blue", "A Pink Hair", "Night Dress");
        await OpenAsync();
        var before = DiskMods.Snapshot(_kit.Game.Paks);
        Assert.Contains("3 mods estão em pastas com outro nome.", Texts());
        Screen.Save("80-pastas-aviso");

        await ClickAsync("Dar às pastas o nome dos mods…");

        var dialog = _shell.SwitchDialog!;
        Assert.Equal(("Dar às pastas o nome dos mods", "Segure para mudar as pastas", false), (dialog.Title, dialog.HoldText, dialog.OffersSave));
        Assert.Equal(["Em 1 arquivo, passa a valer o A Pink Hair no lugar do Hair in Blue, por causa da ordem das pastas. O Hair in Blue deixa de ter efeito no jogo."], dialog.Notes);
        var folders = Assert.Single(dialog.Groups);
        Assert.Equal("3 pastas mudam de nome", folders.Title);
        Assert.Equal(["9_Trajes → Night Dress, em ~mods_disabled", "Azul → Hair in Blue", "Rosa → A Pink Hair"], folders.Names);
        Assert.Equal(before, DiskMods.Snapshot(_kit.Game.Paks));
        Screen.Save("81-pastas-plano");
        await Screen.HoldAsync("Segure para mudar as pastas");

        Assert.Null(_shell.SwitchDialog);
        Assert.Equal("A pasta de cada mod agora tem o nome dele. Para voltar atrás, use Desfazer na tela Perfis.", _shell.Notice?.Text);
        Assert.Equal(["A Pink Hair/Rosa_P", "Certo_P/Certo_P", "Hair in Blue/Azul_P", "Night Dress/Traje_P"], DiskMods.Scan(_kit.Game).Select(m => m.Id));
        Assert.Null(Mods.FoldersText);
        Assert.Empty(Screen.All<Button>(b => b.Content is "Dar às pastas o nome dos mods…"));

        await OpenProfilesAsync();
        Assert.Equal("Última mudança", Profiles.LastSwitchTitle);
        Assert.StartsWith("As pastas de 3 mods mudaram de nome, em ", Profiles.LastSwitchText);
        Screen.Save("82-pastas-perfis");
        await Profiles.UndoCommand.ExecuteAsync(null);
        Assert.Equal("Desfazer a mudança do nome das pastas", _shell.SwitchDialog!.Title);
        await ConfirmAsync();
        Assert.Equal(before, DiskMods.Snapshot(_kit.Game.Paks));
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact(Timeout = 60000)]
    [Triggers("RenameView", "SaveCommand")]
    public async Task Renomear_um_mod_instalado_muda_a_pasta_junto_e_desfazer_devolve_o_nome()
    {
        DiskMods.Add(_kit.Game, $"{File}/{File}", "tudo");
        DiskMods.Add(_kit.Game, "Certo_P/Certo_P", "certo");
        await OpenAsync();
        var before = DiskMods.Snapshot(_kit.Game.Paks);
        Assert.Null(Mods.FoldersText);
        Select(File);

        // Sem confirmar, nem o nome nem a pasta mudam, e o que foi digitado continua no campo.
        Mods.Detail!.Rename.StartCommand.Execute(null);
        Mods.Detail.Rename.NewName = "AllInOne + ESE Shield";
        Screen.Pump();
        await ClickAsync("Guardar o nome");
        Assert.Equal(($"Mudar o nome do {File} para AllInOne + ESE Shield", "Segure para mudar o nome"), (_shell.SwitchDialog!.Title, _shell.SwitchDialog.HoldText));
        Assert.Equal($"{File} → AllInOne + ESE Shield", Assert.Single(Assert.Single(_shell.SwitchDialog.Groups).Names));
        Assert.Empty(_shell.SwitchDialog.Notes);
        Screen.Save("83-renomear-com-pasta");
        await ClickAsync("Agora não");
        Assert.Equal((true, "AllInOne + ESE Shield"), (Mods.Detail.Rename.IsOpen, Mods.Detail.Rename.NewName));
        Assert.Empty(_kit.Given);
        Assert.Equal(before, DiskMods.Snapshot(_kit.Game.Paks));

        await ClickAsync("Guardar o nome");
        await ConfirmAsync();

        Assert.Equal("AllInOne + ESE Shield", _kit.Given[File]);
        Assert.Equal("O mod agora se chama AllInOne + ESE Shield, e a pasta dele também. Para voltar atrás, use Desfazer na tela Perfis.", _shell.Notice?.Text);
        Assert.Equal(["AllInOne + ESE Shield/" + File, "Certo_P/Certo_P"], DiskMods.Scan(_kit.Game).Select(m => m.Id));
        Assert.Equal(("AllInOne + ESE Shield", File, false), (Mods.Detail.Item.Name, Mods.Detail.Item.FileName, Mods.Detail.Rename.IsOpen));
        Assert.Null(Mods.FoldersText);
        Screen.Save("84-renomeado-com-pasta");

        await OpenProfilesAsync();
        Assert.StartsWith($"O nome do {File} mudou para AllInOne + ESE Shield, e o da pasta dele também, em ", Profiles.LastSwitchText);
        await Profiles.UndoCommand.ExecuteAsync(null);
        Assert.Equal("Desfazer a mudança de nome", _shell.SwitchDialog!.Title);
        await ConfirmAsync();
        Assert.Empty(_kit.Given);
        Assert.Equal(before, DiskMods.Snapshot(_kit.Game.Paks));
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task Se_a_pasta_nao_pode_mudar_o_nome_volta_a_ser_o_de_antes()
    {
        DiskMods.Add(_kit.Game, $"{File}/{File}", "tudo");
        await OpenAsync();
        await _shell.RenameAsync(File, "Tudo junto");
        // Alguém pôs um arquivo no lugar depois do plano.
        Directory.CreateDirectory(Path.Combine(_kit.Game.Mods, "Tudo junto"));
        System.IO.File.WriteAllText(Path.Combine(_kit.Game.Mods, "Tudo junto", File + ".pak"), "outro");

        await ConfirmAsync();

        Assert.NotNull(_shell.SwitchDialog);
        Assert.StartsWith("A mudança do nome das pastas falhou e foi desfeita", _shell.SwitchDialog.Notice?.Text);
        Assert.Empty(_kit.Given);
        Assert.Equal("tudo.pak", System.IO.File.ReadAllText(Path.Combine(_kit.Game.Mods, File, File + ".pak")));
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task Um_nome_que_nao_muda_a_pasta_e_guardado_sem_confirmar()
    {
        DiskMods.Add(_kit.Game, "Tudo_ junto/" + File, "tudo");
        await OpenAsync();

        Assert.True(await _shell.RenameAsync(File, "Tudo: junto"));

        Assert.Null(_shell.SwitchDialog);
        Assert.Equal("Tudo: junto", _kit.Given[File]);
        Assert.Null(Mods.FoldersText);
    }

    private async Task ConfirmAsync()
    {
        await _shell.SwitchDialog!.ConfirmCommand.ExecuteAsync(null);
        await Screen.WaitAsync();
    }

    private async Task OpenProfilesAsync()
    {
        _shell.Page = Profiles;
        await Profiles.ShowAsync();
        Screen.Pump();
    }

    private void Select(string file)
    {
        Mods.Selected = Mods.Items.Single(i => i.Mod.Name == file);
        Screen.Pump();
    }

    private async Task ClickAsync(string text)
    {
        Screen.Click(Screen.Button(text));
        await Screen.WaitAsync();
    }

    private List<string?> Texts() => [.. Screen.All<TextBlock>(t => t.IsEffectivelyVisible).Select(t => t.Text)];

    private async Task OpenAsync()
    {
        _screen = new Screen(_shell);
        await _shell.StartAsync();
        await Screen.WaitAsync();
    }
}

using System.Reflection;
using System.Xml.Linq;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using SbModKit.App.ViewModels;
using SbModKit.App.Views;
using SbModKit.Core.Domain;
using SbModKit.Tests.Support;
using Xunit.Sdk;
using Xunit.v3;

namespace SbModKit.Tests.Interface;

/// <summary>Cada comando, evento e marca de estado dos layouts tem um teste que o aciona na janela.</summary>
public sealed class LayoutPartsTests(GameFixture fixture) : IDisposable
{
    /// <summary>
    /// O que já existia sem um teste quando esta conferência nasceu. A lista só diminui: uma parte nova precisa do teste,
    /// e uma que ganhou o dela sai daqui.
    /// </summary>
    private static readonly string[] Untested =
    [
        "DeleteView: Classes.error",
        "InstallView: Classes.error",
        "MergeView: AcceptSuggestionsCommand",
        "MergeView: AddFileCommand",
        "MergeView: BackCommand",
        "MergeView: Classes.off",
        "MergeView: PreferCommand",
        "MergeView: ReloadCommand",
        "MissingView: Classes.error",
        "ModDetailView: UndoAllCommand",
        "PackagesView: ChangeFolderCommand",
        "PackagesView: InstallCommand",
        "PackagesView: RebaseCommand",
        "PackagesView: ShowFolderCommand",
        "ShellView: ChooseGameCommand",
        "ShellView: Classes.error",
        "ShellView: CloseNoticeCommand",
        "SwitchView: Classes.error",
    ];

    private readonly FakeKit _kit = new();
    private Screen? _screen;

    public void Dispose() => _screen?.Dispose();

    [Fact]
    public void Cada_parte_de_um_layout_tem_um_teste_que_a_aciona()
    {
        var parts = Parts();
        var claimed = Claimed();
        AssertNone(parts.Except(claimed).Except(Untested), "sem um teste com [Triggers] que a acione na janela");
        AssertNone(claimed.Except(parts), "está num [Triggers], e nenhum layout a tem");
        AssertNone(Untested.Intersect(claimed), "já tem um teste: tire da lista Untested");
        AssertNone(Untested.Except(parts), "saiu dos layouts: tire da lista Untested");
    }

    [Fact]
    public void Os_comandos_os_eventos_e_as_marcas_sao_lidos_do_layout()
    {
        var layout = XDocument.Parse("""
            <UserControl xmlns:x="x">
              <!-- <Button Command="{Binding OldCommand}" /> -->
              <KeyBinding Gesture="Escape" Command="{Binding GoBackCommand}" />
              <Button Command="{Binding GoBackCommand}" Content="{Binding Text}" />
              <Button Command="{Binding $parent[UserControl].((vm:Tela)DataContext).OpenCommand}" />
              <Button Command="{Binding Rename.StartCommand, Mode=OneTime}" />
              <Border Classes="card" Classes.off="{Binding IsOff}" DoubleTapped="OnNameDoubleTapped" />
              <Border Classes.off="{Binding IsOff}" />
            </UserControl>
            """);

        Assert.Equal(
            ["Tela: GoBackCommand (Escape)", "Tela: GoBackCommand", "Tela: OpenCommand", "Tela: StartCommand", "Tela: Classes.off", "Tela: OnNameDoubleTapped"],
            LayoutParts.In("Tela", layout));
    }

    /// <summary>Um botão que perdeu o comando passaria por todos os testes que só chamam o comando pelo modelo.</summary>
    [AvaloniaFact]
    public async Task So_conta_o_comando_que_a_janela_acionou()
    {
        var test = Start();
        var shell = await OpenAsync();
        var mods = shell.Pages.OfType<ModsViewModel>().Single();

        await mods.OpenFileCommand.ExecuteAsync(null);
        AssertRefused(test, "ModsView", "OpenFileCommand");

        _screen!.Click(_screen.Find<Button>(b => ReferenceEquals(b.Command, mods.OpenFileCommand)));
        AssertAccepted(test, "ModsView", "OpenFileCommand");

        // O lápis chega ao comando por dentro do modelo da tela: Rename.StartCommand.
        mods.Selected = mods.Items[0];
        mods.Detail!.Rename.StartCommand.Execute(null);
        mods.Detail.Rename.GoBackCommand.Execute(null);
        _screen.Pump();
        AssertRefused(test, "ModDetailView", "StartCommand");
        _screen.Click(_screen.Find<Button>(b => ReferenceEquals(b.Command, mods.Detail.Rename.StartCommand)));
        AssertAccepted(test, "ModDetailView", "StartCommand");
    }

    /// <summary>Quem escuta um evento sai de uma lista interna do Avalonia, que uma versão nova dele pode mudar.</summary>
    [AvaloniaFact]
    public async Task Um_evento_e_uma_tecla_contam_quando_chegam_a_quem_os_escuta()
    {
        var test = Start();
        var shell = await OpenAsync();
        var mods = shell.Pages.OfType<ModsViewModel>().Single();
        mods.Selected = mods.Items[0];
        _screen!.Pump();

        AssertRefused(test, "ModDetailView", "OnNameDoubleTapped");
        _screen.DoubleClick(_screen.Find<SelectableTextBlock>(t => t.Classes.Contains("title")));
        AssertAccepted(test, "ModDetailView", "OnNameDoubleTapped");

        // O botão de desistir tem o mesmo comando, e a tecla não diz nada dele.
        AssertRefused(test, "RenameView", "GoBackCommand (Escape)");
        _screen.Window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        AssertAccepted(test, "RenameView", "GoBackCommand (Escape)");
        AssertRefused(test, "RenameView", "GoBackCommand");
    }

    /// <summary>Um evento comum do .NET, que não passa pelos controles em volta. Este avisa de toda propriedade do campo, e só conta quando ele aparece.</summary>
    [AvaloniaFact]
    public async Task Um_evento_de_propriedade_so_conta_quando_o_controle_aparece()
    {
        var test = Start();
        using var kit = new DiskKit();
        DiskMods.Add(kit.Game, "Traje_P", "t");
        await kit.SaveProfileAsync("UM", false, TestContext.Current.CancellationToken);
        var shell = await OpenAsync(kit);
        var profiles = shell.Pages.OfType<ProfilesViewModel>().Single();
        shell.Page = profiles;
        await _screen!.WaitAsync();
        AssertRefused(test, "ProfilesView", "OnNameBoxChanged");

        _screen.Click(_screen.Find<Button>(b => ReferenceEquals(b.Command, profiles.Selected!.StartRenamingCommand)));
        AssertAccepted(test, "ProfilesView", "OnNameBoxChanged");
    }

    /// <summary>A marca de um trecho de um texto, e o evento de um controle que passa a mostrar outra coisa.</summary>
    [AvaloniaFact]
    public async Task A_marca_de_um_trecho_e_a_troca_do_que_e_mostrado_contam_quando_acontecem()
    {
        var test = Start();
        var mod = Samples.Mod("AiO_P", Samples.Skills);
        _kit.Mods.Add(mod);
        _kit.Diffs[mod.Id] = Samples.Diff(mod,
            Samples.Group("Igual", Samples.Set(Samples.Skills, "P_Eve_Parry", "Damage", 1, 2)) with { Explanation = [new OutlineNode { Key = "alvo", Value = "inimigo" }] },
            Samples.Group("Mudado", Samples.Set(Samples.Skills, "P_Eve_Execution", "Damage", 100, 150)));
        var shell = await OpenAsync();
        var mods = shell.Pages.OfType<ModsViewModel>().Single();
        mods.Selected = mods.Items.Single(i => i.Mod.Id == mod.Id);
        await _screen!.WaitAsync();
        AssertRefused(test, "ModDetailView", "OnShownChanged");

        // O texto deste não tem um valor novo.
        Open("Igual");
        Assert.NotEmpty(_screen.All<OutlineView>());
        AssertRefused(test, "OutlineView", "Classes.changed");
        Open("Mudado");
        AssertAccepted(test, "OutlineView", "Classes.changed");
        AssertAccepted(test, "ModDetailView", "OnShownChanged");

        void Open(string title) => _screen!.Click(_screen.Find<ToggleButton>(b => b.DataContext is GroupViewModel && AutomationProperties.GetName(b) == title));
    }

    /// <summary>A lista dos mods de uma junção recebe o comando da tela, e só o roda se o mod ainda existe.</summary>
    [AvaloniaFact]
    public async Task O_comando_passado_a_uma_parte_so_conta_quando_ela_o_roda()
    {
        var test = Start();
        using var kit = new DiskKit();
        DiskMods.Add(kit.Game, "Fica_P", "f", "~mods_disabled");
        DiskMods.AddMerge(kit.Game, "Junto_P", "j", [("Sumiu_P", "s", null), ("Fica_P", "f", null)]);
        var shell = await OpenAsync(kit);
        var mods = shell.Pages.OfType<ModsViewModel>().Single();
        mods.Selected = mods.Items.Single(i => i.Name == "Junto_P");
        await _screen!.WaitAsync();

        await DoubleClickAsync("Sumiu_P");
        AssertAccepted(test, "MergedModsView", "OnDoubleTapped");
        AssertRefused(test, "ModDetailView", "ShowSourceCommand");
        await DoubleClickAsync("Fica_P");
        Assert.Equal("Fica_P", mods.Selected?.Name);
        AssertAccepted(test, "ModDetailView", "ShowSourceCommand");

        Task DoubleClickAsync(string name)
        {
            _screen!.DoubleClick(_screen.Find<Border>(b => b.Name == "MergedRow" && b.DataContext is MergedMod mod && mod.Name == name));
            return _screen.WaitAsync();
        }
    }

    [AvaloniaFact]
    public async Task Uma_marca_so_conta_quando_aparece_na_janela()
    {
        var test = Start();
        var shell = await OpenAsync();
        AssertRefused(test, "ShellView", "Classes.error");

        await shell.RunAsync("Lendo…", _ => throw new InvalidOperationException("Falhou."));
        AssertRefused(test, "ShellView", "Classes.error");
        _screen!.Pump();
        AssertAccepted(test, "ShellView", "Classes.error");
    }

    private static IXunitTest Start()
    {
        var test = Assert.IsAssignableFrom<IXunitTest>(TestContext.Current.Test);
        Triggered.Start(test.UniqueID);
        return test;
    }

    private static void AssertAccepted(IXunitTest test, string view, string name) => new TriggersAttribute(view, name).After(test.TestMethod.Method, test);

    private static void AssertRefused(IXunitTest test, string view, string name) => Assert.ThrowsAny<XunitException>(() => AssertAccepted(test, view, name));

    private Task<ShellViewModel> OpenAsync()
    {
        _kit.Mods.Add(Samples.Costume("Traje_P"));
        return OpenAsync(_kit);
    }

    private async Task<ShellViewModel> OpenAsync(FakeKit kit)
    {
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        _screen = new Screen(shell);
        await shell.StartAsync();
        _screen.Pump();
        return shell;
    }

    private HashSet<string> Parts()
    {
        var app = Path.Combine(fixture.RepositoryRoot, "src", "SbModKit.App");
        Assert.SkipUnless(Directory.Exists(app), "Os layouts não estão junto dos testes.");
        return [.. Directory.EnumerateFiles(app, "*.axaml", SearchOption.AllDirectories)
            .Where(f => !Path.GetRelativePath(app, f).Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj")).SelectMany(LayoutParts.In)];
    }

    private static HashSet<string> Claimed() =>
        [.. typeof(LayoutPartsTests).Assembly.GetTypes().SelectMany(t => t.GetMethods()).SelectMany(m => m.GetCustomAttributes<TriggersAttribute>()).SelectMany(a => a.Parts)];

    private static void AssertNone(IEnumerable<string> parts, string problem)
    {
        var found = parts.Order(StringComparer.Ordinal).Select(p => $"{p}: {problem}").ToList();
        Assert.True(found.Count == 0, string.Join('\n', found));
    }
}

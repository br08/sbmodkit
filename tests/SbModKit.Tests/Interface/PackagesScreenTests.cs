using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using SbModKit.App.ViewModels;
using SbModKit.Core.Domain;
using SbModKit.Install;

namespace SbModKit.Tests.Interface;

/// <summary>Na tela Pacotes, só aparece a instalação que ainda pode ser desfeita.</summary>
public sealed class PackagesScreenTests : IDisposable
{
    private const string Merged = "00_Merged_P";

    private readonly FakeKit _kit = new();
    private ShellViewModel _shell = null!;
    private Screen? _screen;

    private Screen Screen => _screen!;

    private PackagesViewModel Packages => _shell.Pages.OfType<PackagesViewModel>().Single();

    public void Dispose() => _screen?.Dispose();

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

    private void ShowPackages() => Screen.Click(Screen.Find<ListBoxItem>(i => i.DataContext is PackagesViewModel));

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

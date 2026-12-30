using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using SbModKit.App.Services;
using SbModKit.App.ViewModels;
using SbModKit.Core.Domain;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;
using SbModKit.Toolchain.Probes;

namespace SbModKit.Tests.Interface;

/// <summary>
/// As telas sobre o jogo e os mods instalados, pelo kit de verdade. Só lê a pasta do jogo: nenhuma instalação é
/// confirmada aqui.
/// </summary>
[Collection(GameCollection.Name)]
[Trait("Categoria", "Integração")]
public class RealScreenTests(GameFixture fixture)
{
    private const string AllInOne = "Eve-All-in-One-Mod_P";
    private const string ExecutionDamage = "Modified Execution Damage_P";

    [AvaloniaFact]
    public async Task Telas_com_os_mods_instalados()
    {
        fixture.RequireInstalled("Modified Execution Damage/" + AllInOne);
        fixture.RequireInstalled("Modified Execution Damage/" + ExecutionDamage);
        using var kit = new WorkspaceModKit(await fixture.OpenWorkspaceAsync());
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        using var screen = new Screen(shell);
        await shell.StartAsync();
        var mods = (ModsViewModel)shell.Page!;
        Assert.True(mods.Items.Count > 10);

        mods.Selected = mods.Items.Single(i => i.Name == AllInOne);
        var detail = mods.Detail!;
        await UntilAsync(() => !detail.IsLoading);
        Assert.Null(detail.Error);
        Assert.True(detail.Groups.Count > 5);
        // O grupo do traje quebrado: desligá-lo é o pedido que motivou a F4.
        var suit = detail.Groups.First(g => g.Title.Contains("Traje", StringComparison.OrdinalIgnoreCase));
        suit.IsOn = false;
        suit.IsOpen = true;
        screen.Pump();
        screen.Save("real-1-mods");

        // Gera e para na confirmação: nada é instalado, nem vai para a pasta de saída dos testes.
        var saved = Path.Combine(kit.OutputFolder, "AiO_Tela_P");
        // Antes, este teste deixava o pacote lá.
        if (Directory.Exists(saved)) Directory.Delete(saved, recursive: true);
        detail.PackageName = "AiO_Tela_P";
        await detail.GenerateCommand.ExecuteAsync(null);
        var dialog = Assert.IsType<InstallViewModel>(shell.Dialog, exactMatch: true);
        Assert.Contains(dialog.Lines, l => l is { Mod: "AiO_Tela_P", IsEntering: true });
        Assert.Contains(dialog.Lines, l => l is { Mod: AllInOne, IsEntering: false });
        var generated = dialog.Pending!.Built.Directory;
        Assert.True(File.Exists(Path.Combine(generated, "manifest.json")));
        Assert.Equal(saved, dialog.Pending.Destination);
        // Daria para confirmar: quem olha se o jogo está aberto é a confirmação, que este teste nunca dá.
        Assert.True(dialog.ConfirmCommand.CanExecute(null));
        screen.Save("real-4-instalar");
        dialog.CancelCommand.Execute(null);
        Assert.Null(shell.Dialog);
        Assert.False(Directory.Exists(generated));
        Assert.False(Directory.Exists(saved));

        var shared = shell.Pages.OfType<SharedViewModel>().Single();
        shell.Page = shared;
        await shared.ShowAsync();
        Assert.Contains(shared.Groups, g => g.Title.Contains(AllInOne, StringComparison.Ordinal));
        // Um cartão por conjunto de mods que trazem o mesmo arquivo, com a regra que a lista de mods usa para contar.
        var overlaps = (await kit.ScanAsync(false, TestContext.Current.CancellationToken)).Overlaps();
        Assert.Equal(overlaps.Select(o => string.Join('|', o.ProvidedBy.Select(m => m.Id).Order(StringComparer.OrdinalIgnoreCase))).Distinct().Count(), shared.Groups.Count);
        screen.Save("real-2-arquivos-em-comum");

        var merge = shell.Pages.OfType<MergeViewModel>().Single();
        var inventory = await kit.ScanAsync(false, TestContext.Current.CancellationToken);
        await shell.MergeAsync([.. inventory.Mods.Where(m => m.Enabled && m.Name is AllInOne or ExecutionDamage)]);
        Assert.True(merge.IsReviewing, shell.Notice?.Text);
        Assert.NotEmpty(merge.Conflicts);
        merge.Prefer(merge.Conflicts[0].Conflict.Sides[0].Mods[0]);
        screen.Save("real-3-juntar-revisao");
        screen.AssertNoBindingErrors();
    }

    /// <summary>
    /// As três junções da etapa 4 da F11, decididas na roda só com o teclado ou só com o mouse: conflitos em duas tabelas, arquivos
    /// inteiros e nenhum conflito. Os mods entram por Adicionar arquivo…, para o teste não depender de estarem ligados.
    /// </summary>
    [AvaloniaTheory]
    [InlineData("tabelas", false)]
    [InlineData("tabelas", true)]
    [InlineData("arquivos inteiros", false)]
    [InlineData("arquivos inteiros", true)]
    [InlineData("nenhum conflito", false)]
    public async Task Os_casos_reais_se_decidem_na_roda(string what, bool byKeyboard)
    {
        var (mods, wheels, conflicts) = what switch
        {
            "tabelas" => (new[] { "Modified Execution Damage/" + AllInOne, "ESE-Shield/ESE-Shield_P", "Modified Execution Damage/" + ExecutionDamage }, 2, 8),
            "arquivos inteiros" => (["Black or White Kunoichi - transparent/Eve_Black_kunoichi_transparent_v3_P", "Black or White Kunoichi - transparent/Eve_White_kunoichi_transparent_v3_P",
                "Uncensored Initial Design - Costume Restoration Project/InitialDesign-Black&WhiteKunoichi_P"], 1, 3),
            _ => (["Better Gunplay - Remove only the slow motion effect/RemoveSlowMotion_P", "Smooth Combat - No Slow Motion/DeadEnemy_NoSlowMo_P"], 1, 0),
        };
        var files = mods.Select(fixture.RequireMod).ToList();
        using var kit = new WorkspaceModKit(await fixture.OpenWorkspaceAsync());
        var platform = new FakePlatform(_ => kit);
        var shell = new ShellViewModel(platform);
        using var screen = new Screen(shell);
        await shell.StartAsync();
        var merge = shell.Pages.OfType<MergeViewModel>().Single();
        shell.Page = merge;
        foreach (var file in files)
        {
            platform.PickedMod = file;
            await merge.AddFileCommand.ExecuteAsync(null);
        }
        Assert.Equal(mods.Length, merge.Chosen);
        screen.Pump();
        screen.Save($"real-roda-{what}-escolha");
        await merge.CompareCommand.ExecuteAsync(null);
        screen.Pump();
        Assert.True(merge.IsReviewing, shell.Notice?.Text);
        Assert.Equal((wheels, conflicts), (merge.Wheels.Count, merge.Conflicts.Count));
        screen.Save($"real-roda-{what}-comeco");

        while (merge.Remaining > 0)
        {
            var before = merge.Remaining;
            if (byKeyboard)
            {
                if (merge.Current!.IsDecided) Press(PhysicalKey.N);
                Press(PhysicalKey.Digit1);
            }
            else
            {
                if (merge.Wheel!.Conflicts.All(c => c.IsDecided)) screen.Click(screen.Find<Button>(b => b.IsEffectivelyVisible && AutomationProperties.GetName(b) == "Próxima roda"));
                var open = merge.Wheel.Conflicts.First(c => !c.IsDecided);
                screen.Click(screen.Find<ListBoxItem>(i => i.DataContext == open));
                screen.Click(screen.Find<RadioButton>(r => r.DataContext == open.Options[1]));
            }
            Assert.Equal(before - 1, merge.Remaining);
        }
        Assert.True(screen.Button("Gerar pacote").IsEffectivelyEnabled);
        screen.Save($"real-roda-{what}-fim");
        screen.AssertNoBindingErrors();

        void Press(PhysicalKey key)
        {
            screen.Window.KeyPressQwerty(key, RawInputModifiers.None);
            screen.Window.KeyReleaseQwerty(key, RawInputModifiers.None);
            screen.Pump();
        }
    }

    [AvaloniaFact]
    public async Task O_mod_de_teste_mostra_o_quadro_Isso_tambem_desfaz()
    {
        var workspace = await fixture.OpenWorkspaceAsync();
        using var output = new TempDirectory(fixture.WorkDirectory, "dependencia");
        await workspace.BuildDependencyProbeAsync(output.Path, TestContext.Current.CancellationToken);
        using var kit = new WorkspaceModKit(workspace);
        var platform = new FakePlatform(_ => kit) { PickedMod = Path.Combine(output.Path, DependencyProbe.Folder, DependencyProbe.PackageName + ".utoc") };
        var shell = new ShellViewModel(platform);
        using var screen = new Screen(shell);
        await shell.StartAsync();
        var mods = (ModsViewModel)shell.Page!;

        // Como no Abrir arquivo…: o mod não está instalado.
        await mods.OpenFileCommand.ExecuteAsync(null);
        var detail = mods.Detail!;
        await UntilAsync(() => !detail.IsLoading);
        Assert.Null(detail.Error);
        Assert.Equal(DependencyProbe.PackageName, detail.Item.Name);
        Assert.False(detail.HasDependents);
        screen.Pump();

        screen.Click(screen.Find<ToggleSwitch>(t => AutomationProperties.GetName(t) == DependencyProbe.ChangedRow));
        Assert.True(detail.HasDependents);
        Assert.Equal(["UITutorialTable / Test_Final: tira UITutorialTable/Test_Final, que volta a ser citada"], detail.Dependents);
        Assert.Equal("1 de 1 sai junto com o que foi desligado", detail.Groups.Single(g => g.Title != DependencyProbe.ChangedRow).UndoneText);
        screen.Save("real-5-isso-tambem-desfaz");
        screen.AssertNoBindingErrors();

        detail.Groups.Single(g => g.Title == DependencyProbe.ChangedRow).IsOn = true;
        Assert.False(detail.HasDependents);
    }

    [AvaloniaFact]
    public async Task Os_downloads_de_verdade_e_um_mod_aberto_de_dentro_de_um_deles()
    {
        var workspace = await fixture.OpenWorkspaceAsync();
        Assert.SkipWhen(workspace.DownloadsDirectory is null, "Não há uma pasta de downloads de mods.");
        using var kit = new WorkspaceModKit(workspace);
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        using var screen = new Screen(shell);
        await shell.StartAsync();
        var downloads = shell.Pages.OfType<DownloadsViewModel>().Single();
        shell.Page = downloads;
        await downloads.ShowAsync();
        Assert.Null(shell.Notice);
        downloads.Selected = downloads.Items.MaxBy(d => d.Inspected.Mods.Count);
        screen.Save("real-6-downloads");

        // Um que muda tabelas e ainda não está instalado, como o All-in-One sem o pacote editado.
        var (item, mod) = downloads.Items.SelectMany(d => d.Inspected.Mods, (d, m) => (d, m.Mod)).FirstOrDefault(x => x.Mod.IsMergeable && x.Mod.Assets.Any(a => a.AssetClass == "DataTable")
            && x.d.Inspected.Mods.Single(m => ReferenceEquals(m.Mod, x.Mod)).State == InstallState.Absent);
        Assert.SkipWhen(mod is null, "Nenhum download traz um mod de tabelas que não esteja instalado.");
        downloads.Selected = item;
        screen.Save("real-7-download-de-tabelas");
        await downloads.Detail!.Mods.Single(m => m.Location == mod.Id || m.Name == mod.Name).ShowCommand.ExecuteAsync(null);

        var detail = Assert.IsType<ModsViewModel>(shell.Page).Detail!;
        Assert.Equal(mod.Fingerprint, detail.Item.Mod.Fingerprint);
        await UntilAsync(() => !detail.IsLoading);
        Assert.Null(detail.Error);
        Assert.NotEmpty(detail.Groups);
        screen.Save("real-8-mod-de-um-download");
        screen.AssertNoBindingErrors();
    }

    /// <summary>Deixa a interface trabalhar até a condição valer, o que inclui o que roda fora dela.</summary>
    private static async Task UntilAsync(Func<bool> condition)
    {
        var limit = DateTime.UtcNow.AddMinutes(2);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < limit, "Demorou demais.");
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
    }
}

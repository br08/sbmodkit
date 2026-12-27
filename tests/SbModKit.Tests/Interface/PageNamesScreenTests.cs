using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using SbModKit.App.ViewModels;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Merge;
using SbModKit.Scanner;
using SbModKit.Workspace;

namespace SbModKit.Tests.Interface;

/// <summary>Os mods aparecem com o nome da página deles no Nexus, e o do arquivo fica à vista.</summary>
public class PageNamesScreenTests
{
    private const string Hair = "Beautiful Long Hair for EVE - 4K & Physics (Replaces the default ponytail)";
    private const string Colors = "Signature Hair Colors";
    private const string Costume = "/Game/Art/Character/PC/CH_P_EVE_25/CH_P_EVE_25";

    private static readonly ModPackage Long = Named(Samples.Costume("KH/KH_v2_final_P"), Hair, 1123);
    private static readonly ModPackage Blue = Named(Samples.Costume("Cores/Blue_P"), Colors, 578);
    private static readonly ModPackage Red = Named(Samples.Costume("Cores/Red_P"), Colors, 578);
    private static readonly ModPackage Aio = Named(Samples.Mod("AiO/EAIO_P", Samples.Skills), "Eve All-in-One Mod", 1234);
    private static readonly ModPackage Med = Samples.Mod("Meu_Dano_P", Samples.Skills);

    [AvaloniaFact]
    public async Task A_lista_de_mods_mostra_o_nome_da_pagina_e_embaixo_o_do_arquivo()
    {
        var (shell, screen, _) = await OpenAsync();
        using var _ = screen;
        var mods = Assert.IsType<ModsViewModel>(shell.Page);

        // Em ordem pelo nome que se vê; os da mesma página, pelo do arquivo.
        Assert.Equal([(Hair, "KH_v2_final_P"), ("Eve All-in-One Mod", "EAIO_P"), ("Meu_Dano_P", null), (Colors, "Blue_P"), (Colors, "Red_P")], mods.Items.Select(i => (i.Name, i.FileName)));
        Assert.Contains("KH_v2_final_P", Texts(screen));
        // Um nome longo é cortado na lista; a dica o mostra inteiro.
        Assert.Equal($"{Hair}\nKH/KH_v2_final_P", mods.Items[0].Tip);
        Assert.Equal("Meu_Dano_P", mods.Items[2].Tip);

        // Vale o de nome que vem antes: numa frase, o nome do arquivo só aparece se o da página não basta.
        Assert.Equal($"Hoje não tem efeito: no único arquivo dele, vale o {Colors} (Blue_P).", mods.Items.Single(i => i.Mod == Long).Effect);

        screen.Click(screen.Find<ListBoxItem>(i => i.DataContext is ModItem item && item.Mod == Long));
        Assert.Equal(2, Texts(screen).Count(t => t == "KH_v2_final_P"));
        screen.Save("60-nomes-mods");

        foreach (var query in (string[])["ponytail", "kh_v2", "KH/"])
        {
            mods.Query = query;
            Assert.Equal([Hair], mods.Items.Select(i => i.Name));
        }
        screen.AssertNoBindingErrors();
    }

    [AvaloniaFact]
    public async Task Os_downloads_mostram_o_nome_da_pagina_e_os_mods_deles_o_do_arquivo()
    {
        var (shell, screen, kit) = await OpenAsync(k => k.Downloads.AddRange(
        [
            Page(Samples.Download("KH_v2-1123-2-0-1755820800.zip", 5, Long with { Id = "KH_v2_final_P" }), Hair),
            Page(Samples.Download("Colors-578-1-0-1750412901.zip", 6, Blue, Red with { Fingerprint = "outro" }), Colors),
            Samples.Download("Solto.zip", 4, Samples.Mod("Solto_P", Samples.Skills)),
        ]));
        using var _ = screen;
        screen.Click(screen.Find<ListBoxItem>(i => i.DataContext is DownloadsViewModel));
        var downloads = Assert.IsType<DownloadsViewModel>(shell.Page);

        Assert.Equal([(Colors, "Colors"), (Hair, "KH_v2"), ("Solto", null)], downloads.Items.Select(d => (d.Title, d.FileTitle)));
        screen.Click(screen.Find<ListBoxItem>(i => i.DataContext is DownloadItem { Title: Colors }));
        Assert.Equal(["Blue_P", "Red_P"], downloads.Detail!.Mods.Select(m => m.Name));
        Assert.StartsWith($"O {Colors} (Red_P) que está instalado tem outro conteúdo", downloads.Detail.Mods[1].Difference);
        // A página é a mesma: o que distingue o irmão é só o arquivo.
        Assert.Equal("Neste download, Red_P também traz arquivos dele.", downloads.Detail.Mods[0].Siblings);
        Assert.Contains($"em comum com o {Hair}, que está ligado.", downloads.Detail.Mods[1].Rivals);
        screen.Save("61-nomes-downloads");

        downloads.Query = "ponytail";
        Assert.Equal([Hair], downloads.Items.Select(d => d.Title));
        Assert.Equal(["KH_v2_final_P"], kit.Downloads[0].Mods.Select(m => m.Name));
        screen.AssertNoBindingErrors();
    }

    [AvaloniaFact]
    public async Task Arquivos_em_comum_e_o_merge_falam_dos_mods_pelo_nome_da_pagina()
    {
        var parry = Samples.Set(Samples.Skills, "P_Eve_Parry", "CalculationValue", -1, -2);
        var conflict = Samples.Conflict(parry, Aio.Id, parry with { Value = Samples.Node(-6) }, Med.Id);
        var (shell, screen, _) = await OpenAsync(k =>
        {
            k.Shared = new ConflictReport(
                [.. k.Mods],
                [
                    new SharedAsset(Costume, [Blue.Id, Long.Id], ContentComparer.OutcomeOf(Costume, inGame: true, [(Blue.Id, "a"), (Long.Id, "b")])),
                    new SharedAsset(Samples.Skills, [Aio.Id, Med.Id], new MergeOutcome([], [conflict])),
                ]);
            k.Plan = request => Samples.Plan(request, [], conflict);
        });
        using var _ = screen;
        screen.Click(screen.Find<ListBoxItem>(i => i.DataContext is SharedViewModel));
        var shared = Assert.IsType<SharedViewModel>(shell.Page);
        var costume = shared.Groups.Single(g => !g.CanMerge);
        Assert.Equal($"{Colors} (Blue_P) × {Hair}", costume.Title);
        Assert.Equal($"Hoje aparece a versão do {Colors} (Blue_P). Para usar a do {Hair}, desligue o {Colors} (Blue_P).", costume.Verdict);
        Assert.Equal($"Desligar o {Colors} (Blue_P)…", costume.TurnOffText);
        screen.Save("62-nomes-em-comum");

        await shared.Groups.Single(g => g.CanMerge).MergeCommand.ExecuteAsync(null);
        var merge = Assert.IsType<MergeViewModel>(shell.Page);
        Assert.Equal("Eve All-in-One Mod + Meu_Dano_P", merge.Heading);
        Assert.Equal(["Eve All-in-One Mod", "Meu_Dano_P", "Manter o jogo", "Outro valor"], Assert.Single(merge.Conflicts).Options.Select(o => o.Who));
        Assert.Equal(["Usar Eve All-in-One Mod nos que faltam", "Usar Meu_Dano_P nos que faltam"], merge.Rivals.Select(r => r.Text));
        screen.Save("63-nomes-merge");

        merge.BackCommand.Execute(null);
        merge.ShowAll = true;
        merge.Query = "ponytail";
        Assert.Contains(merge.Candidates, c => c.Item.Mod == Long);
        screen.Save("64-nomes-escolher");
        screen.AssertNoBindingErrors();
    }

    [AvaloniaFact]
    public async Task O_plano_e_o_recado_de_desligar_falam_do_mod_pelo_nome_da_pagina()
    {
        var kit = new ToggleKit();
        var (shell, screen, _) = await OpenAsync(kit: kit);
        using var _ = screen;

        await shell.ToggleModAsync(Long, isOn: false);
        Assert.Equal($"Desligar o {Hair}", shell.SwitchDialog?.Title);
        screen.Save("65-nomes-desligar");
        shell.SwitchDialog!.IsGameClosed = true;
        await shell.SwitchDialog.ConfirmCommand.ExecuteAsync(null);
        Assert.StartsWith($"O {Hair} foi desligado.", shell.Notice?.Text);

        // Vários de uma vez: os da mesma página aparecem juntos, com o que os distingue.
        kit.Changes = [new(Red.Id, SwitchChange.Leaves), new(Blue.Id, SwitchChange.Leaves), new(Long.Id, SwitchChange.Leaves)];
        await shell.ToggleModAsync(Long, isOn: false);
        Assert.Equal($"{Hair}, {Colors} (Blue_P, Red_P)", Assert.Single(shell.SwitchDialog!.Groups).Mods);
        screen.AssertNoBindingErrors();
    }

    [AvaloniaFact]
    public async Task A_instalacao_e_os_pacotes_falam_dos_mods_pelo_nome_da_pagina()
    {
        var (shell, screen, _) = await OpenAsync(k =>
        {
            k.Leaving.Add(Aio);
            k.Overlapping.Add(Long);
            k.Packages.Add(new GeneratedPackage("/saida/AiO_edited_P", Samples.Manifest("AiO_edited_P", PackageKind.Merge, Samples.Build, Red.Id, Aio.Id, Blue.Id), IsInstalled: false, IsCurrent: true));
            k.Installations.Add(("/r/1", new InstallRecord { Package = "AiO_edited_P", StartedAt = DateTimeOffset.UnixEpoch, Steps = [], Disabled = [Aio.Id, Blue.Id] }));
        });
        using var _ = screen;
        await shell.InstallAsync("/saida/AiO_edited_P");
        Assert.Equal(["Eve All-in-One Mod", "AiO_edited_P"], shell.Dialog!.Lines.Select(l => l.Mod));
        var rival = Assert.Single(shell.Dialog.Rivals);
        Assert.Equal((Hair, "KH/KH_v2_final_P"), (rival.Name, rival.Location));
        screen.Save("66-nomes-instalar");
        shell.Dialog.CancelCommand.Execute(null);

        screen.Click(screen.Find<ListBoxItem>(i => i.DataContext is PackagesViewModel));
        var packages = Assert.IsType<PackagesViewModel>(shell.Page);
        Assert.Equal($"Junta {Colors} (Red_P, Blue_P), Eve All-in-One Mod", Assert.Single(packages.Packages).Contents);
        Assert.EndsWith($" · tirou Eve All-in-One Mod, {Colors} (Blue_P)", Assert.Single(packages.Installations).Text);
        screen.AssertNoBindingErrors();
    }

    private static async Task<(ShellViewModel Shell, Screen Screen, FakeKit Kit)> OpenAsync(Action<FakeKit>? setup = null, FakeKit? kit = null)
    {
        kit ??= new FakeKit();
        kit.Mods.AddRange(ModNames.Distinguish([Long, Blue, Red, Aio, Med]));
        setup?.Invoke(kit);
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        var screen = new Screen(shell);
        await shell.StartAsync();
        screen.Pump();
        return (shell, screen, kit);
    }

    private static List<string?> Texts(Screen screen) => [.. screen.All<TextBlock>().Select(t => t.Text)];

    private static ModPackage Named(ModPackage mod, string page, int id) => mod with { IsOnlyOfPage = page != Colors, Archive = mod.Archive! with { NexusId = id, PageName = page } };

    private static Download Page(Download download, string page)
    {
        var archive = download.Archive with { PageName = page };
        return download with { Archive = archive, Mods = [.. download.Mods.Select(m => m with { Archive = archive })] };
    }

    /// <summary>Um kit em que ligar e desligar só devolve o plano pedido.</summary>
    private sealed class ToggleKit : FakeKit
    {
        public IReadOnlyList<SwitchedMod>? Changes { get; set; }

        public override Task<SwitchPreview> PlanToggleAsync(ModPackage mod, bool isOn, CancellationToken cancellation) => Task.FromResult(new SwitchPreview(new SwitchPlan
        {
            Profile = "",
            Steps = [.. mod.Files.Select(f => new InstallStep(StepKind.Move, mod.Id, f, f.Replace("~mods", "~mods_disabled", StringComparison.Ordinal) + GameLayout.DisabledSuffix))],
            Mods = Changes ?? [new SwitchedMod(mod.Id, isOn ? SwitchChange.Enters : SwitchChange.Leaves)],
        }));

        public override Task SwitchAsync(SwitchPreview confirmed) => Task.CompletedTask;
    }
}

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using SbModKit.App.ViewModels;
using SbModKit.App.Views;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Knowledge;
using SbModKit.Knowledge.Grouping;
using SbModKit.Merge;
using SbModKit.Workspace;

namespace SbModKit.Tests.Interface;

/// <summary>As telas desenhadas com dados inventados: os bindings funcionam, o mouse chega onde deve, e as imagens ficam para conferir.</summary>
public class ScreenTests
{
    private const string Aio = "Eve-All-in-One-Mod/Eve-All-in-One-Mod_P";
    private const string Med = "Modified Execution Damage/Modified Execution Damage_P";

    private static readonly Change Execution = Samples.Set(Samples.Skills, "P_Eve_Sword_Execution1_Hit1", "ResultTargetCommonEffect[Alias=SkillDamage_Eve].CalculationValue", 100, 150);
    private static readonly Change Parry = Samples.Set(Samples.Skills, "P_Eve_Sword_Normal_Guard2_1_JustParry1", "ResultTargetCommonEffect[Alias=P_Eve_SkillTree_JustParry_StaminaDamage].CalculationValue", -1, -2);
    private static readonly Change Suit = Samples.AddRow(Samples.Effects, "BlockShieldRegenWhenShieldZero_PC");
    private const string Costume = "/Game/Art/Character/PC/CH_P_EVE_OneMillion_01/CH_P_EVE_OneMillion_01";

    private static readonly Change UsesSuit = Samples.Set("/Game/Local/Data/CharacterTable", "Player", "PassiveEffect", "None", "BlockShieldRegenWhenShieldZero_PC");

    private static FakeKit Kit()
    {
        var kit = new FakeKit();
        var aio = Samples.Mod(Aio, Samples.Effects, Samples.Skills) with { Name = "Eve-All-in-One-Mod_P" };
        var med = Samples.Mod(Med, Samples.Skills) with { Name = "Modified Execution Damage_P" };
        kit.Mods.AddRange(
        [
            aio, med, Samples.Mod("CombatOverhaul_v1.3_P", Samples.Effects), Samples.Mod("ESE-Shield/ESE-Shield_P", Samples.Effects),
            Samples.Costume("Outfits/CrimsonWings_P"), Samples.Costume("Outfits/CrimsonWings_NoJacket_P"), Samples.Script("UE4SS/ActorDumperMod") with { Enabled = false, EnabledSource = Message.Raw("mods.txt") },
        ]);
        kit.Diffs[aio.Id] = Samples.Diff(
            aio,
            Samples.Group("Dano das execuções", Execution),
            Samples.Group("Estamina tirada pelo parry perfeito", Parry),
            Samples.Group("Traje quebrado quando o escudo zera", Suit) with { Tags = ["Traje"], Explanation = [new OutlineNode { Value = "BlockShieldRegenWhenShieldZero_PC", Mark = ChangeKind.Added, Children = [new OutlineNode { Key = "equipa", Value = "BS_102", Note = "Traje de Pele" }] }] },
            Samples.Group("Personagem usa o efeito novo", UsesSuit));
        kit.Dependents = (accepted, rejected) => rejected.Contains(Suit) && accepted.Contains(UsesSuit) ? [new Dependent(UsesSuit, "cita BlockShieldRegenWhenShieldZero_PC, que deixaria de existir")] : [];
        kit.Shared = new ConflictReport(
            [kit.Mods[0], kit.Mods[1], kit.Mods[4], kit.Mods[5]],
            [
                new SharedAsset(Samples.Skills, [Aio, Med], new MergeOutcome([.. Enumerable.Range(0, 10).Select(i => new MergedChange(Execution, [Aio]))], [Samples.Conflict(Parry, Aio, Parry with { Value = Samples.Node(-6) }, Med)])),
                new SharedAsset(Costume, ["Outfits/CrimsonWings_P", "Outfits/CrimsonWings_NoJacket_P"], ContentComparer.OutcomeOf(Costume, inGame: true, [("Outfits/CrimsonWings_P", "com-jaqueta"), ("Outfits/CrimsonWings_NoJacket_P", "sem-jaqueta")])),
            ]);
        kit.Plan = request => Samples.Plan(
            request,
            [.. Enumerable.Range(0, 3).Select(i => new MergedChange(Execution, [Aio]))],
            Samples.Conflict(Parry, Aio, Parry with { Value = Samples.Node(-6) }, Med),
            Samples.Conflict(Execution, Aio, Execution with { Value = Samples.Node(300) }, Med)) with { Warnings = ["Modified Execution Damage_P, SkillResultTable: 4 células de JSON malformadas foram copiadas como estão."] };
        kit.Leaving.AddRange([aio, med]);
        kit.Overlapping.Add(kit.Mods[3]);
        var old = new GameBuild(new string('b', 64), new DateTimeOffset(2025, 6, 1, 0, 0, 0, TimeSpan.Zero));
        kit.Packages.AddRange(
        [
            new GeneratedPackage("/saida/ZZ_Merged_P", Samples.Manifest("ZZ_Merged_P", PackageKind.Merge, Samples.Build, Aio, Med), true, true),
            new GeneratedPackage("/saida/Eve-All-in-One-Mod_edited_P", Samples.Manifest("Eve-All-in-One-Mod_edited_P", PackageKind.Edit, Samples.Build, Aio), true, false),
            new GeneratedPackage("/saida/ZZ_SemCameraLenta_P", Samples.Manifest("ZZ_SemCameraLenta_P", PackageKind.Merge, old, "RemoveSlowMotion_P", "DeadEnemy_NoSlowMo_P"), false, false),
        ]);
        kit.Installations.Add(("/r1.sbmodkit.json", new InstallRecord { Package = "ZZ_Merged_P", StartedAt = new DateTimeOffset(2026, 12, 14, 18, 52, 0, TimeSpan.FromHours(-3)), FinishedAt = DateTimeOffset.Now, Disabled = [Aio, Med], Steps = [] }));
        return kit;
    }

    private static async Task<(Screen Screen, ShellViewModel Shell, FakeKit Kit)> OpenAsync()
    {
        var kit = Kit();
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        var screen = new Screen(shell);
        await shell.StartAsync();
        screen.Pump();
        return (screen, shell, kit);
    }

    [AvaloniaFact]
    [Triggers("ModDetailView", "GenerateCommand")]
    public async Task Mods_com_grupos_desligados_e_valor_trocado()
    {
        var (screen, shell, kit) = await OpenAsync();
        using var _ = screen;
        var mods = (ModsViewModel)shell.Page!;
        mods.Selected = mods.Items.Single(i => i.Mod.Id == Aio);
        screen.Pump();
        var detail = mods.Detail!;

        // O clique no interruptor do terceiro grupo chega até ele.
        screen.Click(screen.All<ToggleSwitch>(t => t.DataContext is GroupViewModel).ElementAt(2));
        Assert.False(detail.Groups[2].IsOn);
        Assert.True(detail.HasDependents);
        screen.Pump();
        // O que sai junto aparece na hora, com o motivo.
        screen.Find<TextBlock>(t => t.Text == "Isso também desfaz");
        screen.Find<TextBlock>(t => t.Text == Assert.Single(detail.Dependents));
        detail.Groups[0].IsOpen = true;
        detail.Groups[0].ShowsChanges = true;
        screen.Pump();
        screen.Click(screen.Button("Trocar valor"));
        Assert.True(detail.Groups[0].Changes[0].IsEditing);
        detail.Groups[0].Changes[0].Text = "175";
        screen.Save("1-mods");

        screen.Click(screen.Button("Gerar pacote"));
        Assert.Single(kit.Edits);
        Assert.NotNull(shell.Dialog);
        screen.Save("6-instalar");
        Assert.StartsWith("O pacote ainda não foi salvo.", shell.Dialog!.PendingText);
        foreach (var text in new[] { shell.Dialog.PendingText, "Nada muda na pasta do jogo até você confirmar.", "Se o Stellar Blade estiver aberto, nada muda." }) screen.Find<TextBlock>(t => t.Text == text);
        Assert.Contains(screen.Button("Agora não").GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Esc" && t.IsEffectivelyVisible);

        // Com a confirmação aberta, o menu atrás não responde.
        screen.Click(screen.Find<TabStripItem>(i => i.DataContext is PackagesViewModel));
        Assert.IsType<ModsViewModel>(shell.Page);
        screen.AssertNoBindingErrors();
    }

    [AvaloniaFact]
    public async Task Script_com_configuracao_e_tecla_em_comum()
    {
        static ScriptConfig Config(string cfg, string main) =>
            SbModKit.Scanner.ScriptConfigReader.Read([("CharacterLight.cfg", System.Text.Encoding.UTF8.GetBytes(cfg)), ("Scripts/main.lua", System.Text.Encoding.UTF8.GetBytes(main))]);
        var kit = new FakeKit();
        kit.Mods.AddRange(
        [
            Samples.Script("ue4ss/CharacterLightControl") with
            {
                Name = "CharacterLightControl",
                Config = Config("Enabled=1\n; Brilho, de 0 a 10\nIntensity=0.5\nTemperature=7500", "RegisterKeyBindAsync(Key.F9, {}, function() end)\nRegisterKeyBindAsync(Key.PAGE_UP, {}, function() end)"),
            },
            Samples.Script("ue4ss/LineTraceMod") with { Name = "LineTraceMod", Config = Config("", "RegisterKeyBind(Key.F9, GetObjectName)") },
        ]);
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        using var screen = new Screen(shell);
        await shell.StartAsync();
        screen.Pump();
        var mods = (ModsViewModel)shell.Page!;
        // O clique na aba chega até ela, e a lista troca.
        Assert.Empty(mods.Items);
        screen.Click(screen.Find<TabStripItem>(t => t.Content is "Scripts e plugins (2)"));
        Assert.Equal(2, mods.Tab);
        mods.Selected = mods.Items.Single(i => i.Name == "CharacterLightControl");
        screen.Pump();
        var detail = mods.Detail!;

        Assert.True(detail.HasConfig);
        Assert.Equal("Teclas: F9 e Page Up.", detail.KeysText);
        Assert.Equal(["F9 também é usada pelo LineTraceMod, que está ligado."], detail.Keyboard!.Shortcuts.Where(s => s.IsDisputed).Select(s => s.Text));
        Assert.Equal(["Enabled = 1", "Intensity = 0.5", "Temperature = 7500"], detail.ConfigFiles.Single().Settings.Select(s => s.Text));
        Assert.Equal("Brilho, de 0 a 10", detail.ConfigFiles.Single().Settings[1].Comment);
        screen.Save("1c-mods-script-com-configuracao");
        screen.AssertNoBindingErrors();
    }

    [AvaloniaFact]
    public async Task As_abas_cabem_numa_linha_com_mais_de_cem_mods()
    {
        var kit = new FakeKit();
        kit.Mods.AddRange(
        [
            .. Enumerable.Range(0, 188).Select(i => Samples.Costume($"Traje{i:000}_P")),
            .. Enumerable.Range(0, 28).Select(i => Samples.Mod($"LogicMods/Blueprint{i:00}") with { Kind = ModKind.LogicMod }),
            .. Enumerable.Range(0, 48).Select(i => Samples.Script($"ue4ss/Script{i:00}")),
        ]);
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        using var screen = new Screen(shell);
        await shell.StartAsync();
        screen.Pump();

        var list = screen.Find<TabStrip>(t => t.Classes.Contains("lists"));
        var tabs = list.GetVisualDescendants().OfType<TabStripItem>().ToList();
        Assert.Equal(["Mods (188)", "Logical Mods (28)", "Scripts e plugins (48)"], tabs.Select(t => t.Content));
        screen.Click(tabs[1]);
        Assert.Equal(28, ((ModsViewModel)shell.Page!).Items.Count);
        screen.Save("1d-mods-abas");

        // O que não cabe na linha desce para a de baixo.
        var width = list.Bounds.Width;
        Assert.True(tabs.All(t => t.Bounds.Y == tabs[0].Bounds.Y) && tabs.Sum(t => t.Bounds.Width) <= width, $"As abas têm {string.Join(" + ", tabs.Select(t => t.Bounds.Width))} de largura, e a lista, {width}.");
        screen.AssertNoBindingErrors();
    }

    /// <summary>As barras eram um risco de 2 pontos até o mouse parar em cima, difícil de acertar com o clique.</summary>
    [AvaloniaFact]
    public async Task As_barras_de_rolagem_ja_aparecem_na_espessura_cheia()
    {
        var kit = new FakeKit();
        var aio = Samples.Mod(Aio, Samples.Effects, Samples.Skills);
        kit.Mods.AddRange([aio, .. Enumerable.Range(0, 40).Select(i => Samples.Costume($"Traje{i:000}_P"))]);
        kit.Diffs[aio.Id] = Samples.Diff(aio, [.. Enumerable.Range(0, 20).Select(i => Samples.Group($"Mudança {i}", Execution))]);
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        using var screen = new Screen(shell);
        await shell.StartAsync();
        var mods = (ModsViewModel)shell.Page!;
        mods.Selected = mods.Items.Single(i => i.Mod.Id == Aio);
        screen.Pump();
        screen.Save("1e-mods-barras-de-rolagem");

        var bars = screen.All<ScrollBar>().ToList();
        Assert.Equal(2, bars.Count);
        foreach (var bar in bars)
        {
            var scroller = bar.FindAncestorOfType<ScrollViewer>()!;
            Assert.True(bar.IsExpanded);
            Assert.True(bar.Bounds.Width >= 16, $"A barra tem {bar.Bounds.Width} de largura.");
            Assert.True(bar.Bounds.X >= scroller.Presenter!.Bounds.Right, "A barra está por cima do conteúdo.");

            // Sem passar o mouse antes: o clique na beirada esquerda já pega a barra, e arrastar rola a lista.
            Assert.Equal(0, scroller.Offset.Y);
            var edge = bar.GetVisualDescendants().OfType<Thumb>().Single().TranslatePoint(new Point(2, 8), screen.Window)!.Value;
            screen.Window.MouseDown(edge, MouseButton.Left);
            screen.Window.MouseMove(edge + new Point(0, 60));
            screen.Window.MouseUp(edge + new Point(0, 60), MouseButton.Left);
            screen.Pump();
            Assert.True(scroller.Offset.Y > 0, "Arrastar a barra pela beirada não rolou nada.");
        }
        screen.AssertNoBindingErrors();
    }

    [AvaloniaFact]
    public async Task Instalar_compactando_os_mods_que_saem()
    {
        var (screen, shell, _) = await OpenAsync();
        using var _ = screen;
        await shell.InstallAsync("/saida/ZZ_Merged_P");
        screen.Pump();

        screen.Click(screen.Find<RadioButton>(r => AutomationProperties.GetName(r) == "Compactar em zip"));
        await Task.Yield();
        screen.Pump();

        var dialog = shell.Dialog!;
        Assert.Equal(DisableMethod.Zip, dialog.Plan!.Method);
        Assert.Contains(dialog.Lines, l => l.Text == "vira Eve-All-in-One-Mod_P.zip, na mesma pasta");
        screen.Save("6b-instalar-zip");
        screen.AssertNoBindingErrors();
    }

    [AvaloniaFact]
    [Triggers("SharedView", "MergeCommand")]
    public async Task Arquivos_em_comum()
    {
        var (screen, shell, _) = await OpenAsync();
        using var _ = screen;
        screen.Click(screen.Find<TabStripItem>(i => i.DataContext is SharedViewModel));
        Assert.IsType<SharedViewModel>(shell.Page);
        screen.Save("2-arquivos-em-comum");

        screen.Click(screen.Button("Juntar estes mods"));
        var merge = Assert.IsType<MergeViewModel>(shell.Page);
        Assert.True(merge.IsReviewing);
        screen.AssertNoBindingErrors();
    }

    [AvaloniaFact]
    [Triggers("ConfirmationCard", "CancelCommand")]
    [Triggers("MergeView", "CompareCommand", "GenerateCommand")]
    public async Task Juntar_mods_do_comeco_ao_fim()
    {
        var (screen, shell, kit) = await OpenAsync();
        using var _ = screen;
        screen.Click(screen.Find<TabStripItem>(i => i.DataContext is MergeViewModel));
        var merge = Assert.IsType<MergeViewModel>(shell.Page);
        foreach (var candidate in merge.Candidates.Where(c => c.Item.Mod.Id is Aio or Med)) screen.Click(screen.Find<CheckBox>(b => b.DataContext == candidate));
        Assert.Equal(2, merge.Chosen);
        screen.Save("3-juntar-escolha");

        screen.Click(screen.Button("Comparar"));
        Assert.True(merge.IsReviewing);
        screen.Click(screen.Find<RadioButton>(r => r.DataContext == merge.Conflicts[0].Options[1]));
        Assert.Equal(Choice.Of(Med), merge.Conflicts[0].Choice);
        merge.Conflicts[1].Options[3].Typed = "200";
        screen.Save("4-juntar-revisao");

        screen.Click(screen.Button("Gerar pacote"));
        Assert.Equal(Choice.Typed("200"), Assert.Single(kit.Merges).Choices[Execution.Id]);
        screen.Save("4b-juntar-instalar");

        screen.Click(screen.Button("Agora não"));
        Assert.Null(shell.Dialog);
        Assert.Empty(kit.Pending);
        Assert.True(merge.IsReviewing);
        screen.AssertNoBindingErrors();
    }

    [AvaloniaFact]
    [Triggers("MergeView", "Classes.off")]
    public async Task Juntar_mods_mostra_os_ligados_os_desligados_e_os_resultados_de_juncao()
    {
        var kit = Kit();
        kit.Mods[3] = kit.Mods[3] with { Enabled = false, EnabledSource = ModPackage.InDisabledFolder };
        kit.Mods.Add(Samples.Mod("Combate/00_Combate_P", Samples.Skills) with { CustomName = "Combate do meu jeito", GeneratedAs = PackageKind.Merge });
        kit.Mods.Add(Samples.Mod("Antigo/ZZ_Merged_P", Samples.Skills) with { GeneratedAs = PackageKind.Merge, Enabled = false, EnabledSource = ModPackage.InDisabledFolder });
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        using var screen = new Screen(shell);
        await shell.StartAsync();
        screen.Pump();
        screen.Click(screen.Find<TabStripItem>(i => i.DataContext is MergeViewModel));
        var merge = Assert.IsType<MergeViewModel>(shell.Page);

        Assert.Equal(["ligado", "resultado de junção"], TagsOf("Combate do meu jeito"));
        Assert.Equal(["desligado", "resultado de junção"], TagsOf("ZZ_Merged_P"));
        Assert.Equal(["desligado"], TagsOf("ESE-Shield_P"));
        Assert.Equal(["ligado"], TagsOf("Eve-All-in-One-Mod_P"));
        screen.Save("3b-juntar-ligados-e-desligados");
        screen.AssertNoBindingErrors();

        IEnumerable<string?> TagsOf(string name)
        {
            var candidate = merge.Candidates.Single(c => c.Item.Name == name);
            return screen.All<Border>(b => b.DataContext == candidate && b.Classes.Contains("tag")).Select(b => b.GetVisualDescendants().OfType<TextBlock>().Single().Text);
        }
    }

    /// <summary>A tela Juntar Mods continuava igual à de antes de gerar, e parecia que nada tinha acontecido.</summary>
    [AvaloniaFact]
    public async Task Instalado_o_merge_a_tela_Pacotes_abre_com_ele_no_alto()
    {
        const string package = "00_Merged_P";
        var kit = Kit();
        kit.Packages.AddRange(Enumerable.Range(1, 12).Select(i => new GeneratedPackage($"/saida/Antigo{i}_P", Samples.Manifest($"Antigo{i}_P", PackageKind.Merge, Samples.Build, Aio, Med), true, false)));
        var platform = new FakePlatform(_ => kit);
        var shell = new ShellViewModel(platform);
        using var screen = new Screen(shell);
        await shell.StartAsync();
        screen.Pump();
        // A lista de pacotes ficou rolada até o fim.
        screen.Click(screen.Find<TabStripItem>(i => i.DataContext is PackagesViewModel));
        var packages = Assert.IsType<PackagesViewModel>(shell.Page);
        var list = Assert.IsType<ScrollViewer>(screen.Find<ListBox>().Scroll);
        packages.Selected = packages.Packages[^1];
        list.ScrollToEnd();
        screen.Pump();
        Assert.True(list.Offset.Y > 0);
        Assert.NotEqual(package, Title());

        await shell.MergeAsync([kit.Mods[0], kit.Mods[1]]);
        var merge = Assert.IsType<MergeViewModel>(shell.Page);
        merge.Prefer(Aio);
        screen.Pump();
        screen.Click(screen.Button("Gerar pacote"));

        // Enquanto a instalação não acontece, a revisão continua onde estava.
        platform.IsGameRunning = true;
        await screen.HoldAsync("Segure para instalar");
        Assert.NotNull(shell.Dialog);
        Assert.Same(merge, shell.Page);

        platform.IsGameRunning = false;
        kit.Packages.Add(new GeneratedPackage($"/saida/{package}", Samples.Manifest(package, PackageKind.Merge, Samples.Build, Aio, Med), true, true));
        kit.Installations.Add(("/r2.sbmodkit.json", new InstallRecord { Package = package, StartedAt = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero), FinishedAt = DateTimeOffset.Now, Disabled = [Aio, Med], Steps = [] }));
        await screen.HoldAsync("Segure para instalar");

        Assert.Null(shell.Dialog);
        Assert.Same(packages, shell.Page);
        Assert.Same(packages, screen.Find<TabStrip>(l => l.Classes.Contains("pages")).SelectedItem);
        Assert.Equal(package, packages.Packages[0].Name);
        Assert.Equal(0, list.Offset.Y);
        // Ele também é o que está aberto ao lado da lista.
        Assert.Equal((package, package), (packages.Selected?.Name, Title()));
        Assert.StartsWith($"{package} foi instalado.", shell.Notice?.Text);
        screen.Save("4c-juntar-instalado");
        screen.AssertNoBindingErrors();

        string? Title() => screen.Find<SelectableTextBlock>(t => t.DataContext is PackageItem && t.Classes.Contains("title")).Text;
    }

    [AvaloniaFact]
    public async Task Instalada_a_edicao_de_um_mod_a_tela_Pacotes_abre_com_ela_no_alto()
    {
        const string package = "Eve-All-in-One-Mod_edited_P";
        var (screen, shell, kit) = await OpenAsync();
        using var _ = screen;
        var mods = (ModsViewModel)shell.Page!;
        mods.Selected = mods.Items.Single(i => i.Mod.Id == Aio);
        screen.Pump();
        var detail = mods.Detail!;
        detail.Groups[0].IsOn = false;
        screen.Pump();

        // Desistir deixa a tela, e o que foi desligado, como estavam.
        screen.Click(screen.Button("Gerar pacote"));
        await screen.WaitAsync();
        screen.Click(screen.Button("Agora não"));
        Assert.Null(shell.Dialog);
        Assert.Same(mods, shell.Page);
        Assert.False(detail.Groups[0].IsOn);

        screen.Click(screen.Button("Gerar pacote"));
        await screen.WaitAsync();
        Assert.Equal([package, package], kit.Edits.Select(e => e.Name));
        kit.Installations.Add(("/r2.sbmodkit.json", new InstallRecord { Package = package, StartedAt = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero), FinishedAt = DateTimeOffset.Now, Disabled = [Aio], Steps = [] }));
        await screen.HoldAsync("Segure para instalar");

        Assert.Null(shell.Dialog);
        var packages = Assert.IsType<PackagesViewModel>(shell.Page);
        Assert.Equal(package, packages.Packages[0].Name);
        Assert.StartsWith($"{package} foi instalado.", shell.Notice?.Text);
        screen.Save("6c-edicao-instalada");
        screen.AssertNoBindingErrors();
    }

    [AvaloniaFact]
    public async Task Pacotes_e_instalacoes()
    {
        var (screen, shell, kit) = await OpenAsync();
        using var _ = screen;
        screen.Click(screen.Find<TabStripItem>(i => i.DataContext is PackagesViewModel));
        screen.Save("5-pacotes");

        screen.Click(screen.Button("Desfazer…"));
        var dialog = shell.Dialog!;
        Assert.Equal("Desfazer a instalação", dialog.Title);
        Assert.Empty(kit.RolledBack);
        await screen.HoldAsync("Segure para desfazer");
        Assert.Equal(["/r1.sbmodkit.json"], kit.RolledBack);
        screen.AssertNoBindingErrors();
    }

    [AvaloniaFact]
    [Triggers("ShellView", "CancelRunningCommand")]
    public async Task Sem_o_jogo_e_ocupado()
    {
        var platform = new FakePlatform(_ => throw new WorkspaceException("Não encontrei o Stellar Blade. Informe a pasta com --game ou na variável SBMODKIT_GAME."));
        var shell = new ShellViewModel(platform);
        using var screen = new Screen(shell);
        await shell.StartAsync();
        screen.Save("7-sem-jogo");
        Assert.NotNull(screen.Button("Escolher a pasta do jogo…"));

        var kit = Kit();
        var opened = new ShellViewModel(new FakePlatform(_ => kit));
        screen.Window.DataContext = opened;
        await opened.StartAsync();
        var gate = new TaskCompletionSource();
        var running = opened.RunAsync("Comparando os mods com o jogo e entre si…", cancellation => gate.Task.WaitAsync(cancellation));
        screen.Save("8-ocupado");
        screen.Click(screen.Button("Cancelar"));
        gate.SetResult();
        await running;
        Assert.Equal("Cancelado.", opened.Notice!.Text);
        screen.AssertNoBindingErrors();
    }

    [AvaloniaFact]
    public async Task Nao_fecha_enquanto_a_pasta_do_jogo_esta_sendo_mudada()
    {
        var (screen, shell, kit) = await OpenAsync();
        using var _ = screen;
        await shell.InstallAsync("/saida/ZZ_Merged_P");
        kit.Gate = new TaskCompletionSource();
        var installing = shell.Dialog!.ConfirmCommand.ExecuteAsync(null);

        screen.Window.Close();
        Assert.True(screen.Window.IsVisible);
        Assert.StartsWith("Espere terminar", shell.Notice!.Text);

        kit.Gate.SetResult();
        await installing;
        Assert.Single(kit.Installed);
        Assert.True(shell.CanClose());
    }

    [AvaloniaFact]
    public async Task Tema_escuro()
    {
        var (screen, shell, kit) = await OpenAsync();
        using var _ = screen;
        var mods = (ModsViewModel)shell.Page!;
        mods.Selected = mods.Items.Single(i => i.Mod.Id == Aio);
        screen.Pump();
        mods.Detail!.Groups[2].IsOn = false;
        shell.Tell("ZZ_Merged_P foi instalado. Para voltar atrás, use Desfazer na tela Pacotes.");
        screen.Save("9-escuro-mods");
        screen.AssertDark();
        kit.Mods.Add(Samples.Mod("Antigo/ZZ_Merged_P", Samples.Skills) with { GeneratedAs = PackageKind.Merge, Enabled = false, EnabledSource = ModPackage.InDisabledFolder });
        screen.Click(screen.Find<TabStripItem>(i => i.DataContext is MergeViewModel));
        screen.Save("9-escuro-juntar-escolha");
        screen.AssertDark();
        await shell.MergeAsync([mods.Items[0].Mod, mods.Items[1].Mod]);
        screen.Save("9-escuro-juntar");
        screen.AssertDark();
        screen.AssertNoBindingErrors();
    }
}

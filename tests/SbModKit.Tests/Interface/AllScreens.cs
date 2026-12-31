using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using SbModKit.App.Services;
using SbModKit.App.ViewModels;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Knowledge;
using SbModKit.Knowledge.Grouping;
using SbModKit.Merge;
using SbModKit.Tests.Localization;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;
using SbModKit.Workspace;

namespace SbModKit.Tests.Interface;

/// <summary>
/// Passa por todas as telas e confirmações da janela, com dados de cada situação, para um teste conferir algo que vale em toda
/// ela. Os nomes de mods, perfis e arquivos daqui são todos em maiúsculas: assim, uma palavra em minúsculas na tela só pode ser
/// um texto do programa.
/// </summary>
public abstract class AllScreens : IDisposable
{
    protected const string Alfa = "ALFA/ALFA_P";
    protected const string Beta = "ZZ_BETA_P/ZZ_BETA_P";
    protected const string Delta = "00_DELTA_P/00_DELTA_P";

    protected static readonly Change Execution = Samples.Set(Samples.Skills, "P_Eve_Sword_Execution1_Hit1", "ResultTargetCommonEffect[Alias=SkillDamage_Eve].CalculationValue", 100, 150);
    protected static readonly Change Parry = Samples.Set(Samples.Skills, "P_Eve_Sword_Normal_Guard2_1_JustParry1", "ResultTargetCommonEffect[Alias=P_Eve_SkillTree_JustParry_StaminaDamage].CalculationValue", -1, -2) with
    {
        Suspicion = new Suspicion(SuspicionReason.MissingRow, Message.Of("The row exists in the current game and is missing from the mod. That almost always means that the mod started from an older table.")),
    };

    protected static readonly Change Suit = Samples.AddRow(Samples.Effects, "BlockShieldRegenWhenShieldZero_PC");
    private static readonly Change UsesSuit = Samples.Set("/Game/Local/Data/CharacterTable", "PLAYER", "PassiveEffect", "NADA", "BlockShieldRegenWhenShieldZero_PC");
    private static readonly Change Dropped = Samples.Remove(Samples.Skills, "P_Eve_Sword_Execution2_Hit1", "ResultTargetCommonEffect[Alias=SkillDamage_Eve]");

    private static readonly KnowledgeBase Knowledge = KnowledgeBase.Load();

    private protected readonly TempDirectory _folder = new(Path.GetTempPath(), "sbmodkit-telas");
    private readonly IDisposable _language = LanguageCollection.Use(Language.Current);
    private protected readonly DiskKit _kit = new();
    private protected Screen? _screen;
    private protected ShellViewModel? _shell;
    private protected FakePlatform? _platform;

    private protected Screen Screen => _screen!;

    protected ShellViewModel Shell => _shell!;

    private protected string SettingsFile => _folder.Combine("settings.json");

    protected ModsViewModel Mods => PageOf<ModsViewModel>();

    protected MergeViewModel Merge => PageOf<MergeViewModel>();

    public void Dispose()
    {
        _screen?.Dispose();
        _kit.Dispose();
        _language.Dispose();
        _folder.Dispose();
    }

    /// <summary>Os dados de todas as telas: mods de cada tipo e em cada situação, e o que há para juntar, instalar, trocar e desfazer.</summary>
    protected async Task FillAsync()
    {
        var none = CancellationToken.None;
        // Um perfil com um mod que já não existe, outro com os de agora, e uma mudança para desfazer.
        DiskMods.Add(_kit.Game, Alfa, "alfa");
        // O BETA usa um arquivo do ALFA: desligar o ALFA tem o que avisar, e por isso pede a confirmação.
        _kit.Brings["alfa"] = [("/Game/Art/ALFA", 10)];
        _kit.Uses["beta"] = [10];
        DiskMods.Add(_kit.Game, "SAIU/SAIU_P", "saiu");
        await _kit.SaveProfileAsync("UM", false, none);
        Directory.Delete(Path.Combine(_kit.Game.Mods, "SAIU"), recursive: true);
        DiskMods.Add(_kit.Game, Beta, "beta");
        DiskMods.Add(_kit.Game, "GAMA/GAMA_P", "gama");
        DiskMods.AddMerge(_kit.Game, Delta, "delta", [("GAMA/GAMA_P", "gama", null), (Alfa, "alfa antigo", null), ("SAIU/SAIU_P", "saiu", "SAIU-12-1-0.zip")]);
        await _kit.SaveProfileAsync("DOIS", false, none);
        await _kit.SwitchAsync(await _kit.PlanToggleAsync(DiskMods.Scan(_kit.Game).Single(m => m.Id == "GAMA/GAMA_P"), false, none));
        // Um pacote instalado, um por instalar e um feito para outra versão do jogo.
        var output = Directory.CreateDirectory(_kit.Outside("PACOTES")).FullName;
        await _kit.ChangeOutputFolderAsync(output, none);
        var ready = _kit.Generate(output, "OMEGA_P", "omega");
        await _kit.InstallAsync((await _kit.PlanInstallAsync(ready, [], DisableMethod.Move, null, none)).Plan);
        _kit.Installed.Clear();
        var old = new GameBuild(new string('b', 64), new DateTimeOffset(2025, 6, 1, 0, 0, 0, TimeSpan.Zero));
        _kit.Packages.AddRange(
        [
            new GeneratedPackage(ready, BuildManifest.Load(Path.Combine(ready, BuildManifest.FileName)), true, false),
            new GeneratedPackage(Path.Combine(output, "NOVO_P"), Samples.Manifest("NOVO_P", PackageKind.Edit, Samples.Build, Alfa), true, false),
            new GeneratedPackage(Path.Combine(output, "VELHO_P"), Samples.Manifest("VELHO_P", PackageKind.Merge, old, Alfa, Beta), false, false),
        ]);

        static ScriptConfig Config(string main) => SbModKit.Scanner.ScriptConfigReader.Read([("LUZ.cfg", "LIGADA=1\n; ACESA\nPODER=0.5"u8.ToArray()), ("Scripts/main.lua", System.Text.Encoding.UTF8.GetBytes(main))]);
        const string f9 = "RegisterKeyBind(Key.F9, function() end)";
        _kit.Mods.AddRange(
        [
            .. DiskMods.Scan(_kit.Game).Select(m => m with
            {
                Archive = new SourceArchive(m.Name + ".zip", new DateTimeOffset(2025, 7, 1, 0, 0, 0, TimeSpan.Zero), null),
                Assets = [.. (m.Name switch { "ALFA_P" => [Samples.Effects, Samples.Skills], "OMEGA_P" => [], _ => new[] { Samples.Skills } }).Select(t => new ProvidedAsset(t, t, 1, "DataTable", false, 1000, false))],
            }),
            Samples.Costume("TRAJE/TRAJE_P"),
            Samples.Mod("SHOW/SHOW_P") with { Assets = [new ProvidedAsset("/Game/Art/Show/A", "x", 9, "SBShow", false, 1000, false)], Enabled = false, EnabledSource = Message.Of("incomplete trio") },
            Samples.Mod("AINDA/AINDA_P", Samples.Skills) with { Enabled = false, EnabledSource = ModPackage.InDisabledFolder },
            Samples.Mod("BLUEPRINT") with { Kind = ModKind.LogicMod },
            Samples.Script("LUZ") with { Config = Config(f9) },
            Samples.Script("TECLA") with { Config = SbModKit.Scanner.ScriptConfigReader.Read([("Scripts/main.lua", System.Text.Encoding.UTF8.GetBytes(f9))]), Enabled = false, EnabledSource = Message.Of("not in mods.txt") },
            Samples.Script("OUTRA") with { Config = Config(f9), Detail = Message.Of("C++ mod") },
            Samples.Script("PLUGIN") with { Kind = ModKind.CpsPlugin },
            Samples.Script("CARREGADOR") with { Kind = ModKind.DllProxy, Detail = Message.Of("the UE4SS loader") },
        ]);
        _kit.Warnings.Add(new ScanWarning(Alfa, Message.Of("Incomplete trio: the .pak is missing. Without it the game doesn't mount the container.")));

        var (added, broken) = Samples.Fix("P_Eve_Sword_Normal_Attack1", 5);
        _kit.Compare = mod => mod.Id != Alfa ? null : Group(Samples.WithFixes(Samples.Diff(mod, new ChangeGroup { Title = "", Changes = [Execution, Parry, Suit, UsesSuit, Dropped, added] }).Diff, broken) is var diff
            ? diff with { Assets = [.. diff.Assets.Select(a => a with { Warnings = [Message.Of("The mod also changes the order of the game's rows. Edited or merged packages keep the game's order.")] })] }
            : throw new InvalidOperationException());
        _kit.Dependents = (accepted, rejected) => rejected.Contains(Suit) && accepted.Contains(UsesSuit) ? [new Dependent(UsesSuit, "MOTIVO")] : [];
        _kit.Clashes["ALFA_edited_P"] = new PackageClash("/saida/ALFA_edited_P", null);
        _kit.Clashes["REPETIDO"] = new PackageClash("/saida/REPETIDO", Samples.Manifest("REPETIDO", PackageKind.Merge, Samples.Build, "A_P", "B_P"));
        _kit.Shared = new ConflictReport(
            [.. _kit.Mods.Where(m => m.Id is Alfa or Beta or Delta or "BLUEPRINT")],
            [
                new SharedAsset(Samples.Skills, [Alfa, Beta], new MergeOutcome([new MergedChange(Execution, [Alfa])], [Samples.Conflict(Parry, Alfa, Parry with { Value = Samples.Node(-6) }, Beta)])),
                new SharedAsset("/Game/Art/A", ["BLUEPRINT", Alfa], ContentComparer.OutcomeOf("/Game/Art/A", inGame: true, [("BLUEPRINT", "a"), (Alfa, "b")])),
                new SharedAsset("/Game/Art/B", [Delta, Beta], ContentComparer.OutcomeOf("/Game/Art/B", inGame: true, [(Delta, "a"), (Beta, "a")])),
            ]);
        _kit.Plan = request => Samples.Plan(
            request,
            [new MergedChange(Suit, [Alfa])],
            Samples.Conflict(Parry, Alfa, Parry with { Value = Samples.Node(-6), Suspicion = null }, Beta),
            Samples.Conflict(Execution, Alfa, Execution with { Value = Samples.Node(300) }, Beta)) with
        {
            Diffs = [.. request.Mods.Select(m => Samples.WithFixes(Samples.Diff(m, new ChangeGroup { Title = "", Changes = [Parry] }).Diff, broken))],
            // Como no programa: os avisos do plano já vêm escritos, no idioma em que ele foi feito.
            Warnings = [Message.Of("The mod also changes the order of the game's rows. Edited or merged packages keep the game's order.").ToString()],
        };

        // Cada situação de um download: instalado, pela metade, com outro conteúdo, sem mods e que não dá para ler.
        _kit.AddDownload("NOVO-12-1-0-1755820800.zip", 5, [("AZUL/AZUL_P", "azul"), ("ROSA/ROSA_P", "rosa"), (Alfa, "alfa")], "LEIA.txt");
        _kit.AddDownload("ALFA-13-1-0-1755820800.zip", 6, [(Alfa, "outra versão")]);
        _kit.AddDownload("BETA-14-1-0-1755820800.zip", 7, [(Beta, "beta")]);
        _kit.Downloads.Add(Samples.Download("LUZ-15-1-0-1755820800.zip", 8, _kit.Mods.Single(m => m.Id == "LUZ") with { Fingerprint = "do autor", Config = Config(f9 + "\nRegisterKeyBind(Key.F10, function() end)") }));
        _kit.Downloads.Add(Samples.Download("RUIM.rar", 3) with { Problem = Message.Of("it's password-protected.") });
        _kit.Downloads.Add(Samples.Download("DENTRO.zip", 4, Samples.Mod("SOLTO_P", Samples.Skills)) with { Others = [new ArchivedFile("OUTRO.zip", 1000, null) { IsArchive = true }] });
        _kit.Ignored.Add("PASTA/");
    }

    /// <summary>O que o programa faz com o diff de um mod: os grupos com os títulos e as explicações, no idioma em uso.</summary>
    private static GroupedDiff Group(ModDiff diff) => new(diff, new ChangeGrouper(Knowledge).Group(diff, [], new GameNames(Knowledge.Catalog, new Dictionary<string, string>())));

    /// <param name="variable">O que há em <c>SBMODKIT_LANGUAGE</c>.</param>
    /// <param name="open">Como o jogo abre; nulo para abrir com os dados do teste.</param>
    private protected async Task OpenAsync(Languages languages, string? variable = null, Func<string?, IModKit>? open = null, int width = 1280, int height = 820)
    {
        var setting = LanguageSetting.Load(languages, variable, () => SettingsFile);
        // Como o App.axaml.cs, antes de a janela existir.
        Language.Current = setting.Chosen;
        _platform = new FakePlatform(open ?? (_ => _kit)) { Languages = setting };
        _shell = new ShellViewModel(_platform);
        _screen = new Screen(_shell, width, height);
        await _shell.StartAsync();
        _screen.Pump();
    }

    protected T PageOf<T>()
        where T : PageViewModel => Shell.Pages.OfType<T>().Single();

    protected async Task ShowAsync(PageViewModel page)
    {
        Shell.Page = page;
        await Screen.WaitAsync();
    }

    /// <summary>Passa por todas as telas e janelas de confirmação, com tudo aberto, e junta os textos que estão errados em cada uma.</summary>
    protected async Task VisitAllAsync(Func<IEnumerable<string>> findWrong)
    {
        var wrong = new SortedSet<string>(StringComparer.Ordinal);
        var seen = 0;

        await ShowAsync(Mods);
        _kit.Loose = Samples.Mod("SOLTO/SOLTO_P", Samples.Effects) with { Enabled = false, EnabledSource = ModPackage.NotInstalled };
        Look("a tela Mods");
        for (var tab = 0; tab < 3; tab++)
        {
            Mods.Tab = tab;
            Screen.Pump();
            foreach (var id in Mods.Items.Select(i => i.Mod.Id).ToList())
            {
                Mods.Selected = Mods.Items.First(i => i.Mod.Id == id);
                await Screen.WaitAsync();
                Mods.Detail!.Rename.StartCommand.Execute(null);
                if (id == Alfa)
                {
                    Look($"o mod {id}, sem nada desligado");
                    foreach (var group in Mods.Detail.Groups.Where(g => g.Group.Changes.Contains(Suit))) group.IsOn = false;
                    foreach (var change in Mods.Detail.Groups.SelectMany(g => g.Changes).Where(c => c.CanEdit)) change.IsEditing = true;
                    Mods.Detail.Fixes!.IsOn = false;
                }
                Look($"o mod {id}");
                if (id != Alfa) continue;
                LookAtGroups($"o mod {id}");
                foreach (var group in Mods.Detail.Groups) group.IsOn = false;
                LookAtGroups($"o mod {id}, com todos os grupos desligados");
            }
        }

        foreach (var page in Shell.Pages.Where(p => p is not ModsViewModel and not MergeViewModel))
        {
            await ShowAsync(page);
            Look($"a tela {page.GetType().Name}");
        }
        var shared = PageOf<SharedViewModel>();
        await ShowAsync(shared);
        foreach (var group in shared.Groups)
        {
            shared.Selected = group;
            Look($"os arquivos em comum de {group.Title}");
        }
        var downloads = PageOf<DownloadsViewModel>();
        await ShowAsync(downloads);
        foreach (var name in downloads.Items.Select(i => i.FileName).ToList())
        {
            downloads.Selected = downloads.Items.Single(i => i.FileName == name);
            Screen.Pump();
            foreach (var mod in downloads.Detail!.Mods) mod.IsOpen = mod.IsConfigOpen = true;
            Look($"o download {name}");
        }
        var folder = _kit.DownloadsFolder;
        _kit.DownloadsFolder = null;
        await downloads.ReloadCommand.ExecuteAsync(null);
        Assert.True(downloads.NeedsFolder);
        Look("a tela Downloads, sem a pasta escolhida");
        _kit.DownloadsFolder = folder;
        await downloads.ReloadCommand.ExecuteAsync(null);
        var packages = PageOf<PackagesViewModel>();
        await ShowAsync(packages);
        foreach (var package in packages.Packages.ToList())
        {
            packages.Selected = package;
            package.Rename?.StartCommand.Execute(null);
            Look($"o pacote {package.Name}");
        }
        var profiles = PageOf<ProfilesViewModel>();
        await ShowAsync(profiles);
        profiles.NewName = "UM";
        foreach (var profile in profiles.Profiles.ToList())
        {
            profiles.Selected = profile;
            Look($"o perfil {profile.Name}");
            profile.StartRenamingCommand.Execute(null);
            Look($"o perfil {profile.Name}, mudando de nome");
            profile.GoBackCommand.Execute(null);
            profile.StartDeletingCommand.Execute(null);
            Look($"o perfil {profile.Name}, prestes a ser apagado");
            profile.GoBackCommand.Execute(null);
        }

        await ShowAsync(Merge);
        Merge.BackCommand.Execute(null);
        Look("a escolha do que juntar");
        foreach (var candidate in Merge.Candidates) candidate.IsChosen = candidate.Item.Mod.Id is Alfa or Beta;
        Assert.NotNull(Merge.Diagram);
        Look("o desenho do que juntar");
        await Shell.MergeAsync([.. _kit.Mods.Where(m => m.Id is Alfa or Beta)]);
        Merge.PackageName = "REPETIDO";
        Look("a revisão de uma junção");
        Merge.Conflicts[0].Options[1].IsChosen = true;
        Look("um conflito decidido");
        Merge.Conflicts[0].Options[^1].Typed = "7";
        Look("um valor digitado");
        var plan = _kit.Plan;
        _kit.Plan = request => Samples.Plan(request, [new MergedChange(Suit, [Alfa])]);
        await Shell.MergeAsync([.. _kit.Mods.Where(m => m.Id is Alfa or Beta)]);
        Assert.False(Merge.HasConflicts);
        Look("uma junção sem conflitos");
        _kit.Plan = plan;
        await Shell.MergeAsync([.. _kit.Mods.Where(m => m.Id is Alfa or Beta)]);
        Assert.True(Merge.HasConflicts);

        // Com o jogo aberto, cada confirmação o diz, embaixo de um erro de outra coisa.
        _platform!.IsGameRunning = true;
        foreach (var (what, open) in Dialogs()) await LookAtDialogAsync(what, open());
        _platform.IsGameRunning = false;

        // O último erro das janelas continua no alto: com uma linha e, depois, com outra embaixo.
        Look("um erro no alto da janela");
        Shell.Notice = new Notice($"{Shell.Notice!.Text}\n{Shell.Notice.Text}", IsError: true);
        Look("dois erros no alto da janela");

        var gate = new TaskCompletionSource();
        var busy = Shell.RunAsync("…", _ => gate.Task);
        Look("a espera");
        gate.SetResult();
        await busy;

        Shell.StartError = "MOTIVO";
        Look("a tela de quando o jogo não abre");
        Shell.StartError = null;

        Assert.True(seen > 1000, $"Só {seen} textos foram vistos.");
        Assert.True(wrong.Count == 0, string.Join('\n', wrong));

        void Look(string place)
        {
            OpenEverything();
            seen += TextsOf(Screen).Count();
            wrong.UnionWith(findWrong().Select(text => $"{place}: {text}"));
        }

        // Numa janela larga, o que cada grupo faz aparece ao lado da lista, um por vez.
        void LookAtGroups(string place)
        {
            foreach (var group in Mods.Detail!.Groups)
            {
                group.IsOpen = false;
                group.IsOpen = true;
                Assert.Same(group, Mods.Detail.Shown);
                Look($"{place}, com o grupo {group.Title}");
            }
        }

        async Task LookAtDialogAsync(string what, Task opening)
        {
            await opening;
            await Screen.WaitAsync();
            Assert.False(Shell.IsFree, $"A janela para {what} não abriu: {Shell.Notice?.Text}");
            // Ela mostra um erro acima dos botões, como o de uma mudança que falhou.
            Shell.Notice = null;
            Shell.Notice = new Notice(Texts.Tr("Stellar Blade is open, and nothing was changed. Close the game and confirm again."), IsError: true);
            Look($"a janela para {what}");
            CloseDialogs();
        }
    }

    /// <summary>Cada confirmação, e a pergunta sobre os mods que faltam num perfil, com o que a abre.</summary>
    protected IReadOnlyList<(string What, Func<Task> Open)> Dialogs() =>
    [
        ("trocar de perfil", () => Shell.SwitchProfileAsync("DOIS")),
        ("trocar para um perfil a que falta um mod", () => Shell.SwitchProfileAsync("UM")),
        ("desligar um mod", () => Shell.ToggleModAsync(_kit.Mods.Single(m => m.Id == Alfa), isOn: false)),
        ("desfazer uma junção", () => Shell.UndoMergeAsync(_kit.Mods.Single(m => m.Id == Delta))),
        ("apagar um mod", () => Shell.DeleteModAsync(_kit.Mods.Single(m => m.Id == Alfa))),
        ("mudar o nome de um mod", () => Shell.RenameAsync("ALFA_P", "OUTRO NOME")),
        ("mudar o nome das pastas", () => Shell.NameFoldersAsync()),
        ("desfazer a última mudança", () => Shell.UndoSwitchAsync()),
        ("instalar um pacote", () => Shell.InstallAsync(Path.Combine(_kit.OutputFolder, "OMEGA_P"), ["NOTA"])),
        ("desfazer uma instalação", async () => await Shell.RollbackAsync((await _kit.FindInstallationsAsync(CancellationToken.None))[0].Path)),
        ("instalar um download", () => Shell.InstallDownloadAsync(_kit.Downloads[0].File, ["AZUL/AZUL_P", "ROSA/ROSA_P"])),
    ];

    protected void CloseDialogs()
    {
        Shell.Closed();
        Shell.SwitchDialog = null;
        Shell.MissingDialog = null;
        Shell.DeleteDialog = null;
    }

    /// <summary>Abre o que está recolhido: o que não se vê até clicar também tem textos.</summary>
    private void OpenEverything()
    {
        Screen.Pump();
        for (var level = 0; level < 4; level++)
        {
            var closed = Screen.All<Expander>(e => !e.IsExpanded).ToList();
            var arrows = Screen.All<ToggleButton>(b => b.IsChecked == false && (b.Classes.Contains("header") || b.Classes.Contains("chevron"))).ToList();
            if (closed.Count + arrows.Count == 0) return;
            foreach (var expander in closed) expander.IsExpanded = true;
            foreach (var arrow in arrows) arrow.IsChecked = true;
            Screen.Pump();
        }
    }

    /// <summary>Tudo o que o usuário lê na tela, as dicas e os nomes que o leitor de tela diz.</summary>
    private protected static IEnumerable<string> TextsOf(Screen screen, Func<TextBlock, bool>? leavesOut = null)
    {
        foreach (var control in screen.All<Control>())
        {
            if (control is TextBlock block && leavesOut?.Invoke(block) != true && TextOf(block) is { } text && !string.IsNullOrWhiteSpace(text)) yield return text;
            if (ToolTip.GetTip(control) is string tip) yield return tip;
            // Os das partes de uma barra de rolagem são do tema, que não os deixa trocar.
            if (control.TemplatedParent is not ScrollBar && AutomationProperties.GetName(control) is { } name) yield return name;
            // O que há numa lista fechada, como a dos filtros.
            if (control is ComboBox { ItemsSource: IEnumerable<string> options })
            {
                foreach (var option in options) yield return option;
            }
        }
    }

    protected static string TextOf(TextBlock block) => (block.Inlines is { Count: > 0 } inlines ? inlines.Text : block.Text) ?? "";
}

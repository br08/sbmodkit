using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using SbModKit.App.Services;
using SbModKit.App.ViewModels;
using SbModKit.App.Views;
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
/// A janela em cada idioma, e a troca de um para outro com algo aberto. Os nomes de mods, perfis e arquivos daqui são todos em
/// maiúsculas: assim, uma palavra em minúsculas na tela só pode ser um texto do programa.
/// </summary>
[Collection(LanguageCollection.Name)]
public sealed partial class LanguageScreenTests : IDisposable
{
    private const string Alfa = "ALFA/ALFA_P";
    private const string Beta = "ZZ_BETA_P/ZZ_BETA_P";
    private const string Delta = "00_DELTA_P/00_DELTA_P";

    /// <summary>Um <c>settings.json</c> que não dá para ler, e em que por isso não dá para guardar a escolha.</summary>
    private const string Broken = "{ isto não é JSON";

    /// <summary>O que a janela diz logo depois da causa, se a escolha não pôde ser guardada.</summary>
    private const string Unsaved = "O idioma que você escolheu não foi guardado e só vale até você fechar a janela. Resolva isso e escolha-o de novo na próxima vez em que abrir a janela.";

    private const string OldPackage = "O jogo foi atualizado, e 1 pacote foi feito para uma versão anterior. Refaça esse pacote na tela Pacotes.";

    private static readonly Change Execution = Samples.Set(Samples.Skills, "P_Eve_Sword_Execution1_Hit1", "ResultTargetCommonEffect[Alias=SkillDamage_Eve].CalculationValue", 100, 150);
    private static readonly Change Parry = Samples.Set(Samples.Skills, "P_Eve_Sword_Normal_Guard2_1_JustParry1", "ResultTargetCommonEffect[Alias=P_Eve_SkillTree_JustParry_StaminaDamage].CalculationValue", -1, -2) with
    {
        Suspicion = new Suspicion(SuspicionReason.MissingRow, Message.Of("The row exists in the current game and is missing from the mod. That almost always means that the mod started from an older table.")),
    };

    private static readonly Change Suit = Samples.AddRow(Samples.Effects, "BlockShieldRegenWhenShieldZero_PC");
    private static readonly Change UsesSuit = Samples.Set("/Game/Local/Data/CharacterTable", "PLAYER", "PassiveEffect", "NADA", "BlockShieldRegenWhenShieldZero_PC");

    private static readonly KnowledgeBase Knowledge = KnowledgeBase.Load();

    private readonly TempDirectory _folder = new(Path.GetTempPath(), "sbmodkit-idioma");
    private readonly IDisposable _language = LanguageCollection.Use(Language.Current);
    private readonly DiskKit _kit = new();
    private Screen? _screen;
    private ShellViewModel? _shell;

    private Screen Screen => _screen!;

    private ShellViewModel Shell => _shell!;

    private string SettingsFile => _folder.Combine("settings.json");

    private ModsViewModel Mods => PageOf<ModsViewModel>();

    private MergeViewModel Merge => PageOf<MergeViewModel>();

    public void Dispose()
    {
        _screen?.Dispose();
        _kit.Dispose();
        _language.Dispose();
        _folder.Dispose();
    }

    [AvaloniaFact(Timeout = 120000)]
    public async Task Sem_escolha_as_telas_aparecem_em_ingles()
    {
        await FillAsync();
        await OpenAsync(LanguageCollection.All);

        Assert.Same(Language.English, Language.Current);
        Assert.Equal(["Mods", "Downloads", "Common Files", "Merge Mods", "Packages", "Profiles"], Shell.Pages.Select(p => p.Title));
        Assert.Equal("Game version: 2025-09-12", Shell.GameText);
        // Uma frase é portuguesa se cabe numa das traduções, com qualquer coisa no lugar dos valores, e em nenhum texto em inglês.
        var texts = LanguageCollection.All.Find("pt-BR")!.Translations;
        var portuguese = texts.SelectMany(t => new[] { t.Value.One, t.Value.Other }).OfType<string>().Select(Shape).ToList();
        var english = texts.Keys.Select(k => Shape(Language.English.Translate(k))).ToList();
        await VisitAllAsync(text => text != "Português (Brasil)" && (AccentRegex().IsMatch(text) || (portuguese.Exists(p => p.IsMatch(text)) && !english.Exists(e => e.IsMatch(text)))));
        Screen.AssertNoBindingErrors();

        static Regex Shape(string text) => new($"^{HoleRegex().Replace(Regex.Escape(text), ".*")}$", RegexOptions.Singleline);
    }

    /// <summary>
    /// O idioma escolhido na lista é um inventado, em que cada texto sai entre marcas. Tudo o que já estava na tela, e tudo o que
    /// se abre depois, tem de sair com elas: uma palavra fora delas ficou do idioma anterior ou nunca passou pela tradução.
    /// </summary>
    [AvaloniaFact(Timeout = 120000)]
    public async Task Trocar_de_idioma_muda_todas_as_telas_na_hora()
    {
        await FillAsync();
        await OpenAsync(WithMarks());
        foreach (var page in Shell.Pages.Reverse()) await ShowAsync(page);
        Assert.Same(Mods, Shell.Page);
        Mods.Selected = Mods.Items.Single(i => i.Mod.Id == Alfa);
        await Screen.WaitAsync();
        await Shell.MergeAsync([.. _kit.Mods.Where(m => m.Id is Alfa or Beta)]);
        Assert.True(Merge.IsReviewing);
        await ShowAsync(Mods);
        Shell.Tell("Installing…");

        await ChooseAsync("⟦Marks⟧");

        Assert.Equal("xx", Language.Current.Code);
        Assert.Null(Shell.Notice);
        Assert.Same(Mods, Shell.Page);
        Assert.Equal(Alfa, Mods.Detail?.Item.Mod.Id);
        // A escolha já está guardada, e vale da próxima vez.
        Assert.Equal("xx", LanguageSetting.Load(WithMarks(), null, () => SettingsFile).Chosen.Code);
        LookAtMenu(Screen.Find<TextBox>());
        LookAtMenu(Screen.Find<ScrollBar>(b => b.Orientation == Avalonia.Layout.Orientation.Vertical));
        await VisitAllAsync(text => UnmarkedRegex().IsMatch(Unmarked(text)));
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task Trocar_de_idioma_mantem_a_edicao_em_andamento()
    {
        await FillAsync();
        await OpenAsync(LanguageCollection.All);
        Mods.Query = "ALFA";
        Mods.Filter = 1;
        Mods.Selected = Mods.Items.Single(i => i.Mod.Id == Alfa);
        await Screen.WaitAsync();
        var before = Mods.Detail!;
        GroupOf(before, Suit).IsOn = false;
        var edited = GroupOf(before, Execution);
        edited.IsOpen = edited.ShowsChanges = true;
        edited.Changes[0].IsEditing = true;
        edited.Changes[0].Text = "300";
        before.Fixes!.IsOn = false;
        before.PackageName = "REPETIDO";
        before.Replaces = true;
        before.Rename.StartCommand.Execute(null);
        before.Rename.NewName = "NOVO NOME";
        Screen.Pump();
        Assert.Equal("SkillResultTable: probably an old table", GroupOf(before, Parry).Title);
        Assert.Contains("1 value replaced", before.Summary);

        await ChooseAsync("Português (Brasil)");

        Assert.Same(Mods, Shell.Page);
        Assert.Equal(("ALFA", 1, 0), (Mods.Query, Mods.Filter, Mods.Tab));
        var after = Mods.Detail!;
        Assert.NotSame(before, after);
        Assert.Same(after.Item, Mods.Selected);
        Assert.Equal(before.Groups.Count, after.Groups.Count);
        Assert.Same(GroupOf(after, Suit), Assert.Single(after.Groups, g => !g.IsOn));
        Assert.True(GroupOf(after, Parry) is { IsOn: true, Title: "SkillResultTable: provável tabela velha" });
        var same = GroupOf(after, Execution);
        Assert.True(same is { IsOpen: true, ShowsChanges: true });
        Assert.True(same.Changes[0] is { IsEditing: true, Text: "300" });
        Assert.False(after.Fixes!.IsOn);
        Assert.Contains("1 valor trocado", after.Summary);
        Assert.Equal(("REPETIDO", true), (after.PackageName, after.Replaces));
        Assert.StartsWith("Já existe", after.Clash!.ToString());
        Assert.True(after.Rename is { IsOpen: true, NewName: "NOVO NOME" });
        // E está tudo na tela, não só guardado.
        Assert.Contains(Screen.All<TextBox>(), t => t.Text == "300");
        Assert.Contains(Screen.All<TextBox>(), t => t.Text == "NOVO NOME");

        after.GenerateCommand.Execute(null);
        await Screen.WaitAsync();
        var (_, request, name) = Assert.Single(_kit.Edits);
        Assert.Equal("REPETIDO", name);
        Assert.Contains(Suit.Id, request.Off);
        Assert.Equal([$"{Execution.Id}=300"], request.Set);
        Assert.True(request.KeepBrokenJson);
        Screen.AssertNoBindingErrors();

        static GroupViewModel GroupOf(ModDetailViewModel detail, Change change) => detail.Groups.Single(g => g.Group.Changes.Contains(change));
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task Trocar_de_idioma_mantem_a_juncao_em_revisao()
    {
        await FillAsync();
        await OpenAsync(LanguageCollection.All);
        await Shell.MergeAsync([.. _kit.Mods.Where(m => m.Id is Alfa or Beta)]);
        Merge.Suspects[0].IsIgnored = true;
        await Screen.WaitAsync();
        Merge.Fixes!.IsOn = false;
        await Screen.WaitAsync();
        var typed = Merge.Conflicts.Single(c => c.Conflict.Path == Execution.Path);
        typed.Options.Single(o => o.IsTyped).Typed = "777";
        Merge.PackageName = "REPETIDO";
        Merge.Replaces = true;
        Screen.Pump();
        Assert.Equal("1 of 2 conflicts left to decide.", Merge.Progress);

        await ChooseAsync("Português (Brasil)");

        Assert.Same(Merge, Shell.Page);
        Assert.True(Merge.IsReviewing);
        Assert.Equal("Falta 1 de 2 conflitos.", Merge.Progress);
        Assert.True(Merge.Suspects[0].IsIgnored);
        Assert.StartsWith("Ignorar", Merge.Suspects[0].Text);
        Assert.False(Merge.Fixes!.IsOn);
        Assert.Equal(("REPETIDO", true), (Merge.PackageName, Merge.Replaces));
        Assert.Equal("777", Merge.Conflicts.Single(c => c.Conflict.Path == Execution.Path).Choice?.Value);
        Assert.Contains(Merge.Conflicts[0].Options, o => o.Who == "Manter o jogo");
        Assert.Contains(Screen.All<TextBox>(), t => t.Text == "777");

        Merge.Prefer(Beta);
        Merge.GenerateCommand.Execute(null);
        await Screen.WaitAsync();
        var (plan, choices, name) = Assert.Single(_kit.Merges);
        Assert.Equal("REPETIDO", name);
        Assert.Equal("777", choices[typed.Conflict.Id].Value);
        Assert.Equal(Beta, choices.Single(c => c.Key != typed.Conflict.Id).Value.Value);
        Assert.NotEmpty(plan.Request.IgnoreSuspect);
        Assert.True(plan.Request.KeepBrokenJson);
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task Trocar_de_idioma_mantem_o_que_estava_marcado_num_download()
    {
        await FillAsync();
        await OpenAsync(LanguageCollection.All);
        var downloads = PageOf<DownloadsViewModel>();
        await ShowAsync(downloads);
        downloads.Query = "novo";
        downloads.Filter = 2;
        Screen.Pump();
        downloads.Selected = Assert.Single(downloads.Items);
        var before = downloads.Detail!;
        before.Mods.Single(m => m.Id == "ROSA/ROSA_P").IsChosen = true;
        before.Mods.Single(m => m.Id == "AZUL/AZUL_P").IsOpen = true;
        Screen.Pump();
        Assert.Equal("Install the checked one…", before.InstallText);

        await ChooseAsync("Português (Brasil)");

        Assert.Same(downloads, Shell.Page);
        Assert.Equal(("novo", 2), (downloads.Query, downloads.Filter));
        var after = downloads.Detail!;
        Assert.Same(after.Item, downloads.Selected);
        Assert.Equal("Instalar 1 marcado…", after.InstallText);
        Assert.Equal(["ROSA/ROSA_P"], after.Mods.Where(m => m.IsChosen).Select(m => m.Id));
        Assert.Equal(["AZUL/AZUL_P"], after.Mods.Where(m => m.IsOpen).Select(m => m.Id));
        Screen.AssertNoBindingErrors();
    }

    /// <summary>Num mod grande, a releitura demora, e o usuário pode desistir dela no meio.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Cancelar_a_releitura_mantem_a_edicao_e_a_seguinte_traduz()
    {
        await FillAsync();
        await OpenAsync(LanguageCollection.All);
        Mods.Selected = Mods.Items.Single(i => i.Mod.Id == Alfa);
        await Screen.WaitAsync();
        var before = Mods.Detail!;
        var off = before.Groups.Single(g => g.Group.Changes.Contains(Parry));
        off.IsOn = false;
        var compare = _kit.Compare!;
        _kit.Compare = mod =>
        {
            Shell.CancelRunningCommand.Execute(null);
            return compare(mod);
        };

        await ChooseAsync("Português (Brasil)");

        Assert.Same(before, Mods.Detail);
        Assert.False(off.IsOn);
        Assert.Equal(["Cancelado.", OldPackage], Shell.Notice!.Text.Split('\n'));

        _kit.Compare = compare;
        await Mods.ShowAsync();
        await Screen.WaitAsync();
        Assert.NotSame(before, Mods.Detail);
        Assert.Equal("SkillResultTable: provável tabela velha", Assert.Single(Mods.Detail!.Groups, g => !g.IsOn).Title);
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task Se_a_escolha_nao_pode_ser_guardada_ela_vale_ate_fechar_e_o_motivo_e_dito()
    {
        await FillAsync();
        await OpenAsync(LanguageCollection.All);
        File.WriteAllText(SettingsFile, Broken);

        await ChooseAsync("Português (Brasil)");

        Assert.Equal("Arquivos em Comum", Shell.Pages[2].Title);
        Assert.True(Shell.Notice!.IsError);
        var said = Shell.Notice.Text.Split('\n');
        Assert.StartsWith($"{SettingsFile} não é um JSON válido: ", said[0]);
        // O recado da abertura, que também passa ao idioma novo, não cobre o motivo.
        Assert.Equal([Unsaved, OldPackage], said[1..]);
        Assert.Contains(Shell.Notice.Text, TextsOf(Screen));
        // As outras configurações, que o usuário ainda pode consertar, continuam no arquivo.
        Assert.Equal(Broken, File.ReadAllText(SettingsFile));

        // O que o recado manda fazer dá certo: com o arquivo consertado, a mesma escolha é guardada quando a janela abre de novo.
        File.WriteAllText(SettingsFile, "{}");
        Screen.Dispose();
        await OpenAsync(LanguageCollection.All);
        Assert.Same(Language.English, Language.Current);
        await ChooseAsync("Português (Brasil)");
        Assert.Equal(new Notice(OldPackage, IsError: false), Shell.Notice);
        Assert.Equal("pt-BR", LanguageSetting.Load(LanguageCollection.All, null, () => SettingsFile).Chosen.Code);
    }

    /// <summary>
    /// A releitura que vem depois da escolha também fala no alto da janela, e não pode cobrir o motivo. O mesmo vale para a
    /// primeira leitura das telas, se o jogo só abre na hora da escolha.
    /// </summary>
    [AvaloniaTheory(Timeout = 60000)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task O_motivo_de_a_escolha_nao_ser_guardada_continua_se_a_releitura_para_no_meio(bool wasOpen, bool isCanceled)
    {
        var hasGame = wasOpen;
        await FillAsync();
        await OpenAsync(LanguageCollection.All, open: _ => hasGame ? _kit : throw new WorkspaceException("Sem jogo."));
        Assert.Equal(wasOpen, Shell.StartError is null);
        hasGame = true;
        File.WriteAllText(SettingsFile, Broken);
        _kit.Gate = new TaskCompletionSource();
        if (!isCanceled) _kit.Gate.SetException(new WorkspaceException("Falta a pasta dos mods."));

        var choosing = ChooseAsync("Português (Brasil)");
        if (isCanceled) Shell.CancelRunningCommand.Execute(null);
        await choosing;

        var said = Shell.Notice!.Text.Split('\n');
        Assert.Equal(isCanceled ? "Cancelado." : "Falta a pasta dos mods.", said[0]);
        Assert.StartsWith($"{SettingsFile} não é um JSON válido: ", said[1]);
        Assert.Equal([Unsaved, OldPackage], said[2..]);
        Assert.Contains(Shell.Notice.Text, TextsOf(Screen));
        // Cancelar não é um erro, mas a escolha que não foi guardada é.
        Assert.True(Shell.Notice.IsError);
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task Sem_o_jogo_da_para_escolher_o_idioma_e_ler_o_motivo_nele()
    {
        var hasGame = false;
        await OpenAsync(LanguageCollection.All, open: _ => hasGame ? _kit : throw new WorkspaceException(Texts.Tr("Couldn't find Stellar Blade. Give its folder with --game or in the SBMODKIT_GAME variable.")));
        Assert.StartsWith("Couldn't find Stellar Blade.", Shell.StartError);

        await ChooseAsync("Português (Brasil)");
        Assert.StartsWith("Não encontrei o Stellar Blade.", Shell.StartError);
        Assert.Contains(TextsOf(Screen), t => t == "Escolher a pasta do jogo…");

        hasGame = true;
        await ChooseAsync("English");
        Assert.Null(Shell.StartError);
        Assert.Equal("Common Files", Shell.Pages[2].Title);
        Screen.AssertNoBindingErrors();
    }

    /// <summary>Sem o jogo não há telas, nem o recado no alto delas: o motivo de tudo estar em inglês aparece junto do outro.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Sem_o_jogo_o_que_ha_de_errado_com_as_traducoes_tambem_e_dito()
    {
        await OpenAsync(LanguageCollection.All, variable: "zz", open: _ => throw new WorkspaceException("Sem jogo."));

        Assert.Contains(TextsOf(Screen), t => t.StartsWith("Sem jogo.\n\nThe variable SBMODKIT_LANGUAGE asks for the language zz", StringComparison.Ordinal));
        await ChooseAsync("Português (Brasil)");
        Assert.Equal("Sem jogo.\n\nA escolha foi guardada, mas a variável SBMODKIT_LANGUAGE pede zz e vem primeiro da próxima vez. Tire a variável para a escolha valer.", Shell.StartError);
    }

    /// <summary>O que impede de guardar a escolha pode ser o mesmo que impede de abrir o jogo, e aí é dito uma vez só.</summary>
    [AvaloniaTheory(Timeout = 60000)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Sem_o_jogo_o_motivo_de_a_escolha_nao_ser_guardada_tambem_e_dito(bool isSameReason)
    {
        File.WriteAllText(SettingsFile, Broken);
        await OpenAsync(LanguageCollection.All, open: _ =>
        {
            if (isSameReason) WorkspaceOptions.ReadSettings(SettingsFile);
            throw new WorkspaceException("Sem jogo.");
        });

        await ChooseAsync("Português (Brasil)");

        var said = Shell.StartError!.Split("\n\n");
        Assert.Equal(isSameReason ? 2 : 3, said.Length);
        Assert.Equal(!isSameReason, said[0] == "Sem jogo.");
        Assert.Contains("não é um JSON válido", said[^2]);
        Assert.Equal(Unsaved, said[^1]);
        Assert.Contains(Shell.StartError, TextsOf(Screen));
    }

    /// <summary>O recado não some atrás de outro, e o idioma pedido pela variável que não existe não é repetido depois de o usuário escolher.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task O_que_ha_de_errado_com_as_traducoes_e_dito_ao_abrir()
    {
        var folder = Directory.CreateDirectory(_folder.Combine("quebradas")).FullName;
        File.Copy(Path.Combine(AppContext.BaseDirectory, "translations", "pt-BR.json"), Path.Combine(folder, "pt-BR.json"));
        File.WriteAllText(Path.Combine(folder, "yy.json"), "{");
        await OpenAsync(Languages.Load(folder), variable: "zz");

        Assert.Same(Language.English, Language.Current);
        Assert.Equal(["English", "Português (Brasil)"], Shell.Languages.Select(l => l.Name));
        Assert.False(Shell.Notice!.IsError);
        Assert.Contains("yy.json", Shell.Notice.Text);
        Assert.Contains("SBMODKIT_LANGUAGE asks for the language zz", Shell.Notice.Text);

        await ChooseAsync("Português (Brasil)");
        // A escolha foi guardada, mas a variável vem antes dela na próxima vez.
        Assert.False(Shell.Notice!.IsError);
        Assert.StartsWith("A escolha foi guardada, mas a variável SBMODKIT_LANGUAGE pede zz", Shell.Notice.Text);
        // O que continua errado também é dito, agora no idioma escolhido.
        Assert.Contains("Não consegui ler o arquivo de tradução", Shell.Notice.Text);
    }

    /// <summary>Quem troca de idioma ao abrir a janela ainda não leu o que ela disse no alto.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task O_recado_da_abertura_passa_ao_idioma_escolhido()
    {
        await FillAsync();
        await OpenAsync(LanguageCollection.All);
        Assert.StartsWith("The game was updated, and 1 package was made", Shell.Notice?.Text);

        await ChooseAsync("Português (Brasil)");
        Assert.StartsWith("O jogo foi atualizado, e 1 pacote foi feito", Shell.Notice?.Text);

        // Depois de fechado, ele não volta.
        Shell.CloseNoticeCommand.Execute(null);
        await ChooseAsync("English");
        Assert.Null(Shell.Notice);
    }

    /// <summary>Cada idioma na largura em que a janela abre e na menor que ela aceita.</summary>
    public static TheoryData<string, int> Widths => new(LanguageCollection.All.All.SelectMany(l => new[] { (l.Code, 1280), (l.Code, 960) }));

    /// <summary>Um texto que cabe num idioma pode não caber em outro. O que pode terminar em reticências diz isso no layout.</summary>
    [AvaloniaTheory(Timeout = 120000)]
    [MemberData(nameof(Widths))]
    public async Task Nenhum_texto_sai_cortado(string code, int width)
    {
        File.WriteAllText(SettingsFile, $$"""{ "language": "{{code}}" }""");
        await OpenAsync(LanguageCollection.All, open: _ => throw new WorkspaceException(Texts.Tr("Couldn't find Stellar Blade. Give its folder with --game or in the SBMODKIT_GAME variable.")), width: width);
        Assert.Equal(code, Language.Current.Code);
        Assert.NotNull(Shell.StartError);
        Assert.Empty(Screen.All<TextBlock>(IsCut).Select(TextOf));
        Screen.Dispose();

        await FillAsync();
        await OpenAsync(LanguageCollection.All, width: width);
        await VisitAllAsync(() => Screen.All<TextBlock>(IsCut).Select(TextOf));
    }

    /// <summary>Os dados de todas as telas: mods de cada tipo e em cada situação, e o que há para juntar, instalar, trocar e desfazer.</summary>
    private async Task FillAsync()
    {
        var none = CancellationToken.None;
        // Um perfil com um mod que já não existe, outro com os de agora, e uma mudança para desfazer.
        DiskMods.Add(_kit.Game, Alfa, "alfa");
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
        _kit.Compare = mod => mod.Id != Alfa ? null : Group(Samples.WithFixes(Samples.Diff(mod, new ChangeGroup { Title = "", Changes = [Execution, Parry, Suit, UsesSuit, added] }).Diff, broken) is var diff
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
    private async Task OpenAsync(Languages languages, string? variable = null, Func<string?, IModKit>? open = null, int width = 1280)
    {
        var setting = LanguageSetting.Load(languages, variable, () => SettingsFile);
        // Como o App.axaml.cs, antes de a janela existir.
        Language.Current = setting.Chosen;
        _shell = new ShellViewModel(new FakePlatform(open ?? (_ => _kit)) { Languages = setting });
        _screen = new Screen(_shell, width);
        await _shell.StartAsync();
        _screen.Pump();
    }

    /// <summary>Os idiomas de sempre e mais um, num arquivo como o de qualquer outro, em que cada texto é o inglês entre marcas.</summary>
    private Languages WithMarks()
    {
        var folder = Directory.CreateDirectory(_folder.Combine("translations")).FullName;
        File.Copy(Path.Combine(AppContext.BaseDirectory, "translations", "pt-BR.json"), Path.Combine(folder, "pt-BR.json"), overwrite: true);
        var texts = LanguageCollection.All.Find("pt-BR")!.Translations.ToDictionary(t => t.Key, t => $"⟦{Language.English.Translate(t.Key)}⟧");
        File.WriteAllText(Path.Combine(folder, "xx.json"), JsonSerializer.Serialize(
            new { name = "⟦Marks⟧", gameTexts = "en", shortDate = "yyyy-MM-dd", decimalSeparator = ".", texts }, new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        var languages = Languages.Load(folder);
        Assert.Empty(languages.Problems);
        return languages;
    }

    /// <summary>Escolhe um idioma na lista, com o mouse, e espera a janela se refazer.</summary>
    private async Task ChooseAsync(string name)
    {
        // Sem o jogo, a lista que dá para usar é a do cartão que diz o motivo.
        var list = Screen.Find<ComboBox>(c => c.ItemsSource == Shell.Languages && c.IsEffectivelyEnabled);
        Screen.Click(list);
        Assert.True(list.IsDropDownOpen);
        var item = list.ContainerFromItem(Shell.Languages.Single(l => l.Name == name))!;
        var popup = TopLevel.GetTopLevel(item)!;
        var center = item.TranslatePoint(new Point(item.Bounds.Width / 2, item.Bounds.Height / 2), popup)!.Value;
        popup.MouseMove(center);
        popup.MouseDown(center, MouseButton.Left);
        popup.MouseUp(center, MouseButton.Left);
        await Screen.WaitAsync();
        Assert.Equal(name, Language.Current.Name);
        Assert.All(Screen.All<ComboBox>(c => c.ItemsSource == Shell.Languages), c => Assert.Equal(Language.Current, c.SelectedItem));
    }

    /// <summary>O menu que o tema abre com o botão direito também está no idioma escolhido.</summary>
    private void LookAtMenu(Control control)
    {
        var center = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), Screen.Window)!.Value;
        Screen.Window.MouseDown(center, MouseButton.Right);
        Screen.Window.MouseUp(center, MouseButton.Right);
        Screen.Pump();
        var items = ((MenuFlyout)control.ContextFlyout!).Items.OfType<MenuItem>().Select(i => i.Header as string).ToList();
        Assert.NotEmpty(items);
        Assert.All(items, text => Assert.Matches("^⟦.+⟧$", text));
        control.ContextFlyout!.Hide();
        Screen.Pump();
    }

    private T PageOf<T>()
        where T : PageViewModel => Shell.Pages.OfType<T>().Single();

    private async Task ShowAsync(PageViewModel page)
    {
        Shell.Page = page;
        await Screen.WaitAsync();
    }

    private Task VisitAllAsync(Func<string, bool> isWrong) => VisitAllAsync(() => TextsOf(Screen).Where(isWrong));

    /// <summary>Passa por todas as telas e janelas de confirmação, com tudo aberto, e junta os textos que estão errados em cada uma.</summary>
    private async Task VisitAllAsync(Func<IEnumerable<string>> findWrong)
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
            }
        }

        foreach (var page in Shell.Pages.Where(p => p is not ModsViewModel and not MergeViewModel))
        {
            await ShowAsync(page);
            Look($"a tela {page.GetType().Name}");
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
        var profiles = PageOf<ProfilesViewModel>();
        await ShowAsync(profiles);
        profiles.NewName = "UM";
        profiles.Profiles[0].StartRenamingCommand.Execute(null);
        profiles.Profiles[1].StartDeletingCommand.Execute(null);
        Look("a tela de perfis, mudando um e apagando outro");

        await ShowAsync(Merge);
        Merge.BackCommand.Execute(null);
        Look("a escolha do que juntar");
        await Shell.MergeAsync([.. _kit.Mods.Where(m => m.Id is Alfa or Beta)]);
        Merge.PackageName = "REPETIDO";
        Look("a revisão de uma junção");

        await LookAtDialogAsync("trocar de perfil", Shell.SwitchProfileAsync("DOIS"));
        await LookAtDialogAsync("trocar para um perfil a que falta um mod", Shell.SwitchProfileAsync("UM"));
        await LookAtDialogAsync("desligar um mod", Shell.ToggleModAsync(_kit.Mods.Single(m => m.Id == Alfa), isOn: false));
        await LookAtDialogAsync("desfazer uma junção", Shell.UndoMergeAsync(_kit.Mods.Single(m => m.Id == Delta)));
        await LookAtDialogAsync("apagar um mod", Shell.DeleteModAsync(_kit.Mods.Single(m => m.Id == Alfa)));
        await LookAtDialogAsync("mudar o nome de um mod", Shell.RenameAsync("ALFA_P", "OUTRO NOME"));
        await LookAtDialogAsync("mudar o nome das pastas", Shell.NameFoldersAsync());
        await LookAtDialogAsync("desfazer a última mudança", Shell.UndoSwitchAsync());
        await LookAtDialogAsync("instalar um pacote", Shell.InstallAsync(Path.Combine(_kit.OutputFolder, "OMEGA_P"), ["NOTA"]));
        await LookAtDialogAsync("desfazer uma instalação", Shell.RollbackAsync((await _kit.FindInstallationsAsync(CancellationToken.None))[0].Path));
        await LookAtDialogAsync("instalar um download", Shell.InstallDownloadAsync(_kit.Downloads[0].File, ["AZUL/AZUL_P", "ROSA/ROSA_P"]));

        var gate = new TaskCompletionSource();
        var busy = Shell.RunAsync("…", _ => gate.Task);
        Look("a espera");
        gate.SetResult();
        await busy;

        Assert.True(seen > 1000, $"Só {seen} textos foram vistos.");
        Assert.True(wrong.Count == 0, string.Join('\n', wrong));

        void Look(string place)
        {
            OpenEverything();
            seen += TextsOf(Screen).Count();
            wrong.UnionWith(findWrong().Select(text => $"{place}: {text}"));
        }

        async Task LookAtDialogAsync(string what, Task opening)
        {
            await opening;
            await Screen.WaitAsync();
            Assert.False(Shell.IsFree, $"A janela para {what} não abriu: {Shell.Notice?.Text}");
            Look($"a janela para {what}");
            Shell.Closed();
            Shell.SwitchDialog = null;
            Shell.MissingDialog = null;
            Shell.DeleteDialog = null;
        }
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
    private static IEnumerable<string> TextsOf(Screen screen)
    {
        foreach (var control in screen.All<Control>())
        {
            if (control is TextBlock block && TextOf(block) is { } text && !string.IsNullOrWhiteSpace(text)) yield return text;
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

    private static string TextOf(TextBlock block) => (block.Inlines is { Count: > 0 } inlines ? inlines.Text : block.Text) ?? "";

    /// <summary>O texto é maior que o lugar dele, sai do painel em que está ou quebra uma palavra no meio.</summary>
    private static bool IsCut(TextBlock block)
    {
        if (block.TextTrimming != TextTrimming.None) return false;
        var text = block.TextLayout;
        return text.Width > block.Bounds.Width + 1 || text.Height > block.Bounds.Height + 1
            || text.TextLines.Skip(1).Any(line => BreaksWord(TextOf(block), line.FirstTextSourceIndex))
            || block.GetVisualAncestors().OfType<Control>().TakeWhile(p => p is not ScrollContentPresenter { CanHorizontallyScroll: true })
                .Any(p => block.TranslatePoint(new Point(text.Width, 0), p)?.X > p.Bounds.Width + 1)
            // Para baixo, o que está numa área com rolagem não conta.
            || block.GetVisualAncestors().OfType<Control>().TakeWhile(p => p is not ScrollContentPresenter)
                .Any(p => block.TranslatePoint(new Point(0, text.Height), p)?.Y > p.Bounds.Height + 1);
    }

    /// <summary>Um código do jogo ou um caminho não conta: sem espaços, ele às vezes só cabe quebrado.</summary>
    private static bool BreaksWord(string text, int at)
    {
        if (at <= 0 || at >= text.Length || !char.IsLetter(text[at - 1]) || !char.IsLetter(text[at])) return false;
        var start = at;
        while (start > 0 && !char.IsWhiteSpace(text[start - 1])) start--;
        var end = at;
        while (end < text.Length && !char.IsWhiteSpace(text[end])) end++;
        return !DataRegex().IsMatch(text[start..end]);
    }

    /// <summary>O que fica fora das marcas, sem o que não se traduz: caminhos, nomes de arquivo e códigos do jogo.</summary>
    private static string Unmarked(string text)
    {
        var rest = new System.Text.StringBuilder();
        var depth = 0;
        foreach (var c in text)
        {
            if (c == '⟦') depth++;
            if (depth == 0) rest.Append(c);
            if (c == '⟧') depth--;
        }
        return DataRegex().Replace(rest.ToString().Replace("Português (Brasil)", "").Replace("English", ""), " ");
    }

    [GeneratedRegex(@"\\\{[0-9]+}")]
    private static partial Regex HoleRegex();

    [GeneratedRegex("[áàâãéêíóôõúçÁÀÂÃÉÊÍÓÔÕÚÇ]")]
    private static partial Regex AccentRegex();

    /// <summary>
    /// Uma palavra com barra, ponto, sublinhado ou til, ou com maiúscula no meio, como <c>EffectTable</c> e <c>SBShow</c>, e os
    /// campos das linhas dos testes.
    /// </summary>
    [GeneratedRegex(@"\S*([/\\_~=]|\.\w|[a-z][A-Z]|[A-Z]{2}[a-z])\S*|\b(Alias|Valor)\b")]
    private static partial Regex DataRegex();

    [GeneratedRegex(@"\p{Ll}{2,}")]
    private static partial Regex UnmarkedRegex();
}

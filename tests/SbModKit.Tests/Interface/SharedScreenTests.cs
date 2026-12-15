using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using SbModKit.App.ViewModels;
using SbModKit.Core.Domain;
using SbModKit.Merge;
using SbModKit.Workspace;

namespace SbModKit.Tests.Interface;

/// <summary>A tela de arquivos em comum com mods de LogicMods, que só podem ser comparados pelo conteúdo.</summary>
public class SharedScreenTests
{
    private const string Herald = "Herald of Goddess/Herald_of_Goddess_P";
    private const string Sprint = "LogicMods/Quick Sprint - 2.5 seconds/QuickSprintAnywhere";
    private const string OldHair = "Hair Fix/Stuck_Hair_Fixer_Old_P";
    private const string Hair = "LogicMods/Stuck_Hair_Fixer/Stuck_Hair_Fixer_P";
    private const string HairActor = "/Game/Mods/Stuck_Hair_Fixer_P/ModActor";
    private const string Aio = "AiO/Eve-All-in-One-Mod_P";
    private const string Med = "MED/Modified Execution Damage_P";

    private static readonly string[] Sprinting = ["/Game/Mods/QuickSprintAnywhere/ModActor", "/Game/Mods/QuickSprintAnywhere/ModSound", "/Game/Mods/QuickSprintAnywhere/ModUI"];

    [AvaloniaFact]
    public async Task Mod_de_LogicMods_e_comparado_pelo_conteudo_e_nao_se_junta()
    {
        var kit = new FakeKit();
        var herald = Blueprints(Samples.Mod(Herald), Sprinting);
        var sprint = Blueprints(Samples.Mod(Sprint), Sprinting) with { Kind = ModKind.LogicMod };
        var oldHair = Blueprints(Samples.Mod(OldHair), [HairActor]);
        var hair = Blueprints(Samples.Mod(Hair), [HairActor]) with { Kind = ModKind.LogicMod };
        var aio = Samples.Mod(Aio, Samples.Skills);
        var med = Samples.Mod(Med, Samples.Skills);
        kit.Mods.AddRange([herald, sprint, oldHair, hair, aio, med]);
        var parry = Samples.Set(Samples.Skills, "P_Eve_Parry", "CalculationValue", -1, -2);
        kit.Shared = new ConflictReport(
            [.. kit.Mods],
            [
                .. Sprinting.Select(b => new SharedAsset(b, [Herald, Sprint], ContentComparer.OutcomeOf(b, inGame: false, [(Herald, "h-" + b), (Sprint, "h-" + b)]))),
                new SharedAsset(HairActor, [OldHair, Hair], ContentComparer.OutcomeOf(HairActor, inGame: false, [(OldHair, "antigo"), (Hair, "novo")])),
                new SharedAsset(Samples.Skills, [Aio, Med], new MergeOutcome([], [Samples.Conflict(parry, Aio, parry with { Value = Samples.Node(-6) }, Med)])),
            ]);
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        using var screen = new Screen(shell);
        await shell.StartAsync();
        screen.Pump();

        // A lista de mods conta os arquivos em comum pela mesma regra.
        var mods = Assert.IsType<ModsViewModel>(shell.Page);
        Assert.Equal(3, mods.Items.Single(i => i.Mod.Id == Sprint).SharedFiles);
        Assert.Equal(1, mods.Items.Single(i => i.Mod.Id == Hair).SharedFiles);

        screen.Click(screen.Find<ListBoxItem>(i => i.DataContext is SharedViewModel));
        var shared = Assert.IsType<SharedViewModel>(shell.Page);
        Assert.Equal(3, shared.Groups.Count);

        var same = shared.Groups.Single(g => g.Title == "Herald_of_Goddess_P × QuickSprintAnywhere (LogicMods)");
        Assert.False(same.CanMerge);
        Assert.Equal("Trazem exatamente o mesmo conteúdo: hoje tanto faz qual deles vale. Se você trocar um deles por outra versão, a cópia do outro pode continuar valendo.", same.Verdict);
        Assert.NotNull(same.Note);
        Assert.Equal("Não dá para saber qual deles vale hoje: o QuickSprintAnywhere fica em LogicMods, e o teste no jogo só mediu mods de ~mods.", same.Doubt);
        Assert.All(same.Files, f => Assert.Equal("idêntico nos mods", f.Summary));

        var different = shared.Groups.Single(g => g.Title == "Stuck_Hair_Fixer_Old_P × Stuck_Hair_Fixer_P (LogicMods)");
        Assert.False(different.CanMerge);
        Assert.Equal("Só a versão de um deles aparece no jogo. Para escolher qual, desligue o outro.", different.Verdict);
        Assert.Equal("cada um tem a sua versão do arquivo", Assert.Single(different.Files).Summary);

        // Só o cartão dos mods que dá para juntar tem o botão, e só ele não tem a nota.
        var tables = shared.Groups.Single(g => g.CanMerge);
        Assert.Null(tables.Note);
        Assert.Equal("Hoje só o Eve-All-in-One-Mod_P tem efeito nestes arquivos. Dá para juntar decidindo 1 conflito.", tables.Verdict);
        Assert.Null(tables.Doubt);
        var visible = screen.All<Button>(b => b.Content is "Juntar estes mods").Where(b => b.IsEffectivelyVisible).ToList();
        Assert.Same(tables, Assert.Single(visible).DataContext);
        screen.Save("2-arquivos-em-comum-logicmods");
        screen.AssertNoBindingErrors();
    }

    [AvaloniaFact]
    public async Task Diz_qual_mod_vale_hoje_pela_ordem_alfabetica()
    {
        const string mesh = "/Game/Art/Character/PC/CH_P_EVE_25/CH_P_EVE_25";
        const string sound = "/Game/Sound/Eve/Voice";
        var kit = new FakeKit();
        var first = Blueprints(Samples.Mod("1_SBPRX/Suit_P"), [mesh]);
        var cape = Blueprints(Samples.Mod("Suit Cape Removal/Suit(Type2)_P"), [mesh]);
        var voiceA = Blueprints(Samples.Mod("Voice/VoiceA_P"), [sound]);
        var voiceB = Blueprints(Samples.Mod("Voice/VoiceB_P"), [sound]);
        var g = Blueprints(Samples.Mod("MR09/MR09G_P"), ["/Game/Art/X"]);
        var gr = Blueprints(Samples.Mod("MR09/MR09GR_P"), ["/Game/Art/X"]);
        kit.Mods.AddRange([first, cape, voiceA, voiceB, g, gr]);
        kit.Shared = new ConflictReport(
            [.. kit.Mods],
            [
                new SharedAsset(mesh, [first.Id, cape.Id], ContentComparer.OutcomeOf(mesh, inGame: true, [(first.Id, "a"), (cape.Id, "b")])),
                new SharedAsset(sound, [voiceA.Id, voiceB.Id], ContentComparer.OutcomeOf(sound, inGame: true, [(voiceA.Id, "igual"), (voiceB.Id, "igual")])),
                new SharedAsset("/Game/Art/X", [g.Id, gr.Id], ContentComparer.OutcomeOf("/Game/Art/X", inGame: true, [(g.Id, "a"), (gr.Id, "b")])),
            ]);
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        await shell.StartAsync();
        var shared = shell.Pages.OfType<SharedViewModel>().Single();
        shell.Page = shared;
        await shared.ShowAsync();

        Assert.Equal("Hoje aparece a versão do Suit_P. Para usar a do Suit(Type2)_P, desligue o Suit_P.", shared.Groups.Single(x => x.Title.StartsWith("Suit_P")).Verdict);
        Assert.Equal("Trazem exatamente o mesmo conteúdo: hoje tanto faz qual deles vale. Se você trocar o VoiceB_P por outra versão, a cópia do VoiceA_P continua valendo.", shared.Groups.Single(x => x.Title.StartsWith("VoiceA_P")).Verdict);
        var unsure = shared.Groups.Single(x => x.Title.StartsWith("MR09G_P"));
        Assert.Equal("Só a versão de um deles aparece no jogo. Para escolher qual, desligue o outro.", unsure.Verdict);
        Assert.StartsWith("Não dá para saber qual deles vale hoje: os nomes diferem num caractere", unsure.Doubt);
    }

    private static ModPackage Blueprints(ModPackage mod, IEnumerable<string> paths) =>
        mod with { Assets = [.. paths.Select(p => new ProvidedAsset(p, p, 1, "Blueprint", false, 1000, false, "h-" + p))] };
}

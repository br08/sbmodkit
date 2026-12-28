using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SbModKit.App.Services;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Merge;
using SbModKit.Workspace;

namespace SbModKit.App.ViewModels;

/// <summary>Um arquivo que mais de um mod traz, e o que acontece se eles forem juntados.</summary>
public sealed record SharedFile(string Path, string Summary, bool HasConflicts)
{
    public SharedFile(string path, MergeOutcome outcome)
        : this(new SharedAsset(path, [], outcome))
    {
    }

    public SharedFile(SharedAsset asset)
        : this(asset.GamePath, Describe(asset), asset.Outcome.Conflicts.Count > 0)
    {
    }

    public string Name => GamePath.ShortName(Path);

    private static string Describe(SharedAsset asset)
    {
        switch (asset.Content)
        {
            case ContentMatch.Identical: return Tr("identical in the mods");
            case ContentMatch.Different: return Tr("each one has its own version of the file");
            case ContentMatch.Unknown: return Tr("couldn't compare the content");
        }
        var outcome = asset.Outcome;
        var parts = new List<string>();
        if (outcome.Automatic > 0) parts.Add(Plural(outcome.Automatic, "{0} change merges by itself", "{0} changes merge by themselves"));
        if (outcome.Identical > 0) parts.Add(Plural(outcome.Identical, "{0} is the same in the mods", "{0} are the same in the mods"));
        parts.Add(outcome.Conflicts.Count == 0 ? Tr("no conflicts") : Plural(outcome.Conflicts.Count, "{0} conflict", "{0} conflicts"));
        return string.Join(", ", parts);
    }
}

/// <summary>Os mesmos mods costumam ter vários arquivos em comum; eles aparecem juntos.</summary>
public sealed partial class SharedGroup(IShell shell, IReadOnlyList<ModPackage> mods, IReadOnlyList<SharedAsset> assets) : ObservableObject
{
    private const int Visible = 6;

    /// <summary>Os de LogicMods levam a marca: eles só podem ser comparados, nunca juntados.</summary>
    public string Title { get; } = string.Join(" × ", mods.Select(m => m.Kind == ModKind.LogicMod ? $"{m.Label} (LogicMods)" : m.Label));

    public IReadOnlyList<SharedFile> Files { get; } = [.. assets.Take(Visible).Select(a => new SharedFile(a))];

    public string? More { get; } = assets.Count > Visible ? Plural(assets.Count - Visible, "and {0} more file", "and {0} more files") : null;

    /// <summary>Todos os mods podem ir para um pacote e mudam valores, e não só arquivos inteiros, então um merge aproveita todos.</summary>
    public bool CanMerge { get; } = mods.All(m => m.IsMergeable)
        && assets.Any(a => a.Outcome.Accepted.Any(c => c.Change.Path.Export is not null) || a.Outcome.Conflicts.Any(c => c.Path.Export is not null));

    public string Verdict { get; } = Judge(assets, mods, PrecedenceOf(mods, assets));

    /// <summary>Por que a frase não diz qual deles vale; nulo quando diz.</summary>
    public string? Doubt { get; } = PrecedenceOf(mods, assets).Doubt is { } doubt ? Tr($"There's no way to know which of them wins now: {doubt}.") : null;

    /// <summary>Por que não há como juntar: algum dos mods fica em LogicMods. Nulo se nenhum fica.</summary>
    public string? Note { get; } = mods.Any(m => m.Kind == ModKind.LogicMod)
        ? Tr("LogicMods mods are loaded by UE4SS and don't go into packages: here they're only compared by their content.")
        : null;

    /// <summary>O mod que a frase diz para desligar, se o programa pode desligá-lo; nulo se não há um.</summary>
    private readonly ModPackage? _inTheWay = IsSettledByTurningOff(assets) && PrecedenceOf(mods, assets).Winner is { CanToggle: true } winner ? winner : null;

    public bool CanTurnOff => _inTheWay is not null;

    public string? TurnOffText => _inTheWay is null ? null : Tr($"Turn off {_inTheWay.Label}…");

    [RelayCommand]
    private Task MergeAsync() => shell.MergeAsync(mods);

    [RelayCommand(CanExecute = nameof(CanTurnOff))]
    private Task TurnOffAsync() => shell.ToggleModAsync(_inTheWay!, isOn: false);

    /// <summary>Cada mod tem a sua versão de arquivos que não se juntam: para ver a de outro, só desligando o que vale.</summary>
    private static bool IsSettledByTurningOff(IReadOnlyList<SharedAsset> assets) =>
        assets.SelectMany(a => a.Outcome.Conflicts).ToList() is { Count: > 0 } conflicts && conflicts.TrueForAll(c => c.Path.Export is null);

    private static Precedence PrecedenceOf(IReadOnlyList<ModPackage> mods, IReadOnlyList<SharedAsset> assets) =>
        LoadOrder.Of(mods, [.. assets.Select(a => a.GamePath)]);

    /// <summary>Diz qual deles vale hoje quando a regra medida no jogo responde (docs/tasks/F0_FERRAMENTAS.md).</summary>
    private static string Judge(IReadOnlyList<SharedAsset> assets, IReadOnlyList<ModPackage> mods, Precedence precedence)
    {
        var winner = precedence.Winner;
        var only = winner is null ? Tr("only one of them") : Tr($"only {winner.Label}");
        var others = winner is null ? [] : mods.Where(m => m.Id != winner.Id).ToList();
        var conflicts = assets.SelectMany(a => a.Outcome.Conflicts).ToList();
        if (conflicts.Count == 0)
        {
            if (assets.Any(a => a.Outcome.Automatic > 0)) return Tr($"For now, {only} has an effect on these files. The mods can be merged without any conflict.");
            return winner is null
                ? Tr("They have exactly the same content, so for now it doesn't matter which of them wins. If you replace one of them with another version, the other one's copy may still win.")
                : others.Count == 1
                    ? Tr($"They have exactly the same content, so for now it doesn't matter which of them wins. If you replace {others[0].Label} with another version, the copy in {winner.Label} still wins.")
                    : Tr($"They have exactly the same content, so for now it doesn't matter which of them wins. If you replace one of the others with another version, the copy in {winner.Label} still wins.");
        }
        if (conflicts.Any(c => c.Path.Export is not null))
        {
            return Plural(conflicts.Count, "For now, {1} has an effect on these files. The mods can be merged by deciding {0} conflict.", "For now, {1} has an effect on these files. The mods can be merged by deciding {0} conflicts.", only);
        }
        var unknown = assets.Any(a => a.Content == ContentMatch.Unknown);
        if (winner is null)
        {
            return unknown
                ? Tr("Only the version from one of them appears in the game, and the content of some files couldn't be compared. To choose which one wins, turn off the other.")
                : Tr("Only the version from one of them appears in the game. To choose which one, turn off the other.");
        }
        var now = unknown
            ? Tr($"The game now shows the version from {winner.Label}, and the content of some files couldn't be compared.")
            : Tr($"The game now shows the version from {winner.Label}.");
        return now + " " + (others.Count == 1 ? Tr($"To use the one from {others[0].Label}, turn off {winner.Label}.") : Tr($"To use another one, turn off {winner.Label}."));
    }
}

/// <summary>A matriz de sobreposição: que arquivos mais de um mod ligado traz, e de que mods.</summary>
public sealed partial class SharedViewModel(IShell shell, IModKit kit) : PageViewModel(shell, kit)
{
    public override string Title => Tr("Files in common");

    public ObservableCollection<SharedGroup> Groups { get; } = [];

    [ObservableProperty]
    public partial string Summary { get; set; } = "";

    protected override Task<bool> LoadAsync(bool refresh) => Shell.RunAsync(Tr("Comparing the mods that share files…"), async cancellation =>
    {
        if (refresh) await Kit.ScanAsync(true, cancellation);
        var report = await Kit.FindSharedAsync(cancellation);
        var mods = report.Mods.ToDictionary(m => m.Id, StringComparer.OrdinalIgnoreCase);
        var groups = report.Assets.GroupBy(a => string.Join('|', a.Mods.Order(StringComparer.OrdinalIgnoreCase)), StringComparer.OrdinalIgnoreCase)
            .Select(g => new SharedGroup(Shell, [.. g.First().Mods.Select(m => mods[m])], [.. g]))
            .OrderByDescending(g => g.CanMerge);
        Groups.Clear();
        foreach (var group in groups) Groups.Add(group);
        Summary = Groups.Count == 0
            ? Tr("No file is in more than one active mod.")
            : Plural(report.Assets.Count, "{0} file is in more than one mod. The game only uses the version from one of the mods and ignores the others: {1}.",
                "{0} files are in more than one mod. For each of them, the game only uses the version from one of the mods and ignores the others: {1}.", LoadOrder.Rule);
    });
}

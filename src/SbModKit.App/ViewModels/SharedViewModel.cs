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
        Note = asset.Content switch
        {
            ContentMatch.Identical => Tr("identical"),
            ContentMatch.Different => Tr("each has its own"),
            ContentMatch.Unknown => Tr("couldn't compare"),
            _ when HasConflicts => Plural(asset.Outcome.Conflicts.Count, "{0} conflict", "{0} conflicts"),
            _ => Tr("no conflicts"),
        };
        // O que se compara linha por linha é uma tabela ou um show; o resto, arquivo por arquivo.
        Icon = asset.Content is null ? "TableIcon" : "BoxIcon";
    }

    public string Icon { get; init; } = "BoxIcon";

    public string Name => GamePath.ShortName(Path);

    /// <summary>O mesmo que <see cref="Summary"/>, em poucas palavras, para o desenho.</summary>
    public string Note { get; init; } = "";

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

/// <summary>O título de uma parte da lista de conjuntos. Ele não se escolhe.</summary>
public sealed record SharedHeading(string Text);

/// <summary>Os mesmos mods costumam ter vários arquivos em comum; eles aparecem juntos.</summary>
public sealed partial class SharedGroup : ObservableObject
{
    private const int Visible = Diagram.Limit;

    private readonly IShell _shell;
    private readonly IReadOnlyList<ModPackage> _mods;

    /// <summary>O mod que a frase diz para desligar, se o programa pode desligá-lo; nulo se não há um.</summary>
    private readonly ModPackage? _inTheWay;

    public SharedGroup(IShell shell, IReadOnlyList<ModPackage> mods, IReadOnlyList<SharedAsset> assets)
    {
        (_shell, _mods) = (shell, mods);
        var precedence = PrecedenceOf(mods, assets);
        var winner = precedence.Winner;
        Key = string.Join('|', mods.Select(m => m.Id).Order(StringComparer.OrdinalIgnoreCase)).ToUpperInvariant();
        Title = string.Join(" × ", mods.Select(m => Marked(m, m.Label)));
        Page = mods[0].PageName is { } page && mods.All(m => m.PageName == page) ? page : null;
        Files = [.. assets.Take(Visible).Select(a => new SharedFile(a))];
        More = assets.Count > Visible ? Plural(assets.Count - Visible, "and {0} more file", "and {0} more files") : null;
        Count = $"{assets.Count}";
        CountText = Plural(assets.Count, "{0} file in common", "{0} files in common");
        CanMerge = mods.All(m => m.IsMergeable)
            && assets.Any(a => a.Outcome.Accepted.Any(c => c.Change.Path.Export is not null) || a.Outcome.Conflicts.Any(c => c.Path.Export is not null));
        Verdict = Judge(assets, mods, precedence);
        Headline = CanMerge ? Tr("They can be merged") : assets.All(a => a.Content == ContentMatch.Identical) ? Tr("It's the same content") : Tr("Only one of them appears in the game");
        Doubt = precedence.Doubt is { } doubt ? Tr($"There's no way to know which of them wins now: {doubt}.") : null;
        Note = mods.Any(m => m.Kind == ModKind.LogicMod)
            ? Tr("LogicMods mods are loaded by UE4SS and don't go into packages: here they're only compared by their content.")
            : null;
        _inTheWay = IsSettledByTurningOff(assets) && winner is { CanToggle: true } ? winner : null;

        // O que vale vem primeiro, na lista e no desenho.
        IReadOnlyList<ModPackage> others = winner is null ? mods : [.. mods.Where(m => m.Id != winner.Id)];
        Name = NameOf(winner ?? mods[0]);
        Others = "× " + string.Join(" × ", (winner is null ? mods.Skip(1) : others).Select(NameOf));
        Diagram = Draw(winner, others, More);
        if (_inTheWay is not null && LoadOrder.Of(others, [.. assets.Select(a => a.GamePath)]).Winner is { } next)
        {
            Next = new DiagramNode(0, DiagramLook.Winner, new ModItem(next).Icon, NameOf(next), Plural(assets.Count, "starts to win for {0} file", "starts to win for {0} files"), next.Id);
        }
    }

    /// <summary>Os mods dele. O mesmo conjunto, lido de novo, tem a mesma chave.</summary>
    public string Key { get; }

    /// <summary>Os de LogicMods levam a marca: eles só podem ser comparados, nunca juntados.</summary>
    public string Title { get; }

    /// <summary>A página do Nexus de que todos eles vieram; nulo se são de mais de uma, ou se não se sabe.</summary>
    public string? Page { get; }

    /// <summary>Na lista, o que vale hoje; sem saber qual, o primeiro deles.</summary>
    public string Name { get; }

    /// <summary>"× B × C".</summary>
    public string Others { get; }

    /// <summary>O que o leitor de tela diz do item: os mods, na ordem em que a lista os mostra.</summary>
    public string Spoken => $"{Name} {Others}";

    public string Count { get; }

    public string CountText { get; }

    public IReadOnlyList<SharedFile> Files { get; }

    public string? More { get; }

    /// <summary>Todos os mods podem ir para um pacote e mudam valores, e não só arquivos inteiros, então um merge aproveita todos.</summary>
    public bool CanMerge { get; }

    /// <summary>O caso, em poucas palavras. O <see cref="Verdict"/> o explica.</summary>
    public string Headline { get; }

    public string Verdict { get; }

    /// <summary>Por que a frase não diz qual deles vale; nulo quando diz.</summary>
    public string? Doubt { get; }

    /// <summary>Por que não há como juntar: algum dos mods fica em LogicMods. Nulo se nenhum fica.</summary>
    public string? Note { get; }

    /// <summary>Quem vale, os arquivos e quem não vale.</summary>
    public Diagram Diagram { get; }

    /// <summary>O mod que passa a valer se o de hoje for desligado; nulo se não é o caso de desligá-lo ou se não dá para saber qual.</summary>
    public DiagramNode? Next { get; }

    public bool CanTurnOff => _inTheWay is not null;

    public string? TurnOffText => _inTheWay is null ? null : Tr($"Turn off {_inTheWay.Label}…");

    [RelayCommand]
    private Task MergeAsync() => _shell.MergeAsync(_mods);

    [RelayCommand(CanExecute = nameof(CanTurnOff))]
    private Task TurnOffAsync() => _shell.ToggleModAsync(_inTheWay!, isOn: false);

    private static string Marked(ModPackage mod, string name) => mod.Kind == ModKind.LogicMod ? $"{name} (LogicMods)" : name;

    /// <summary>Entre mods da mesma página, o nome dela não distingue nenhum.</summary>
    private string NameOf(ModPackage mod) => Marked(mod, Page is null ? mod.Label : mod.CustomName ?? mod.Name);

    private Diagram Draw(ModPackage? winner, IReadOnlyList<ModPackage> others, string? more)
    {
        var top = winner is null ? null : new DiagramNode(0, DiagramLook.Winner, new ModItem(winner).Icon, NameOf(winner), Tip: winner.Id) { Badge = Tr("Wins now") };
        var files = Files.Select(f => new DiagramNode(1, DiagramLook.File, f.Icon, f.Name, f.Note, f.Path) { IsDisputed = f.HasConflicts }).ToList();
        var shown = others.Count + (winner is null ? 0 : 1) > Diagram.Limit ? Diagram.Limit - (winner is null ? 0 : 1) : others.Count;
        var losers = others.Take(shown).Select(m => new DiagramNode(2, DiagramLook.Loser, new ModItem(m).Icon, NameOf(m), winner is null ? Tr("no way to know") : Tr("doesn't win"), m.Id)).ToList();
        List<DiagramNode> nodes = [.. top is null ? [] : new[] { top }, .. files];
        if (more is not null) nodes.Add(new DiagramNode(1, DiagramLook.File, null, more));
        nodes.AddRange(losers);
        if (shown < others.Count) nodes.Add(new DiagramNode(2, DiagramLook.Loser, null, Plural(others.Count - shown, "and {0} more mod", "and {0} more mods")));
        return new Diagram(nodes, [.. files.Where(_ => top is not null).Select(f => new DiagramLink(top!, f, true)), .. losers.SelectMany(l => files.Select(f => new DiagramLink(l, f, false)))]);
    }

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
    public override string Title => Tr("Common Files");

    public ObservableCollection<SharedGroup> Groups { get; } = [];

    /// <summary>O que a lista mostra: os conjuntos, com um <see cref="SharedHeading"/> antes de cada parte.</summary>
    public ObservableCollection<object> Rows { get; } = [];

    /// <summary>O conjunto aberto ao lado da lista. Sempre há um, se há algum.</summary>
    [ObservableProperty]
    public partial SharedGroup? Selected { get; set; }

    [ObservableProperty]
    public partial string Summary { get; set; } = "";

    /// <summary>"10 conjuntos"; nulo se não há nenhum.</summary>
    [ObservableProperty]
    public partial string? CountText { get; private set; }

    protected override Task<bool> LoadAsync(bool refresh) => Shell.RunAsync(Tr("Comparing the mods that share files…"), async cancellation =>
    {
        if (refresh) await Kit.ScanAsync(true, cancellation);
        var report = await Kit.FindSharedAsync(cancellation);
        var mods = report.Mods.ToDictionary(m => m.Id, StringComparer.OrdinalIgnoreCase);
        var before = Selected?.Key;
        var groups = report.Assets.GroupBy(a => string.Join('|', a.Mods.Order(StringComparer.OrdinalIgnoreCase)), StringComparer.OrdinalIgnoreCase)
            .Select(g => new SharedGroup(Shell, [.. g.First().Mods.Select(m => mods[m])], [.. g])).ToList();
        // Primeiro os que dá para juntar; depois os da mesma página do Nexus, e por fim os outros.
        var parts = groups.GroupBy(g => g.CanMerge ? (Order: 0, Page: null) : g.Page is null ? (Order: 2, Page: null) : (Order: 1, g.Page)).OrderBy(p => p.Key.Order).ToList();
        Groups.Clear();
        Rows.Clear();
        foreach (var part in parts)
        {
            if (parts.Count > 1 || part.Key.Page is not null) Rows.Add(new SharedHeading(part.Key switch { { Order: 0 } => Tr("Can be merged"), { Page: { } page } => page, _ => Tr("Other sets") }));
            foreach (var group in part)
            {
                Groups.Add(group);
                Rows.Add(group);
            }
        }
        Selected = Groups.FirstOrDefault(g => g.Key == before) ?? Groups.FirstOrDefault();
        CountText = Groups.Count == 0 ? null : Plural(Groups.Count, "{0} set", "{0} sets");
        Summary = Groups.Count == 0
            ? Tr("No file is in more than one active mod.")
            : Plural(report.Assets.Count, "{0} file is in more than one mod. The game only uses the version from one of the mods and ignores the others: {1}.",
                "{0} files are in more than one mod. For each of them, the game only uses the version from one of the mods and ignores the others: {1}.", LoadOrder.Rule);
    });
}

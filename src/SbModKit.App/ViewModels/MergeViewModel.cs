using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SbModKit.App.Services;
using SbModKit.Core.Domain;
using SbModKit.Merge;
using SbModKit.Workspace;

namespace SbModKit.App.ViewModels;

/// <summary>Um mod que pode entrar no merge.</summary>
public sealed partial class CandidateViewModel(ModItem item, Action changed) : ObservableObject
{
    public ModItem Item { get; } = item;

    [ObservableProperty]
    public partial bool IsChosen { get; set; }

    partial void OnIsChosenChanged(bool value) => changed();
}

/// <summary>Um mod do merge com mudanças que parecem não ser intenção do autor: tabela velha ou citação de algo que não existe.</summary>
/// <param name="mod">ID do mod.</param>
/// <param name="suspicions">Uma por mudança suspeita.</param>
/// <param name="names">Como chamar os mods; sem ela, pelo nome dos arquivos.</param>
public sealed partial class SuspectViewModel(string mod, IReadOnlyList<Suspicion> suspicions, bool isIgnored, Func<Task> changed, ModNames? names = null) : ObservableObject
{
    public string Mod { get; } = mod;

    public string Text { get; } = Describe((names ?? ModNames.None).Of(mod), suspicions);

    [ObservableProperty]
    public partial bool IsIgnored { get; set; } = isIgnored;

    partial void OnIsIgnoredChanged(bool value) => _ = changed();

    private static string Describe(string mod, IReadOnlyList<Suspicion> suspicions)
    {
        var stale = suspicions.Count(s => s.IsStale);
        var missing = suspicions.Count - stale;
        var shows = suspicions.Where(s => !s.IsStale).All(s => s.IsMissingShow);
        if (missing == 0)
        {
            return Plural(stale, "Ignore {0} change of {1} that seems to come only from an earlier version of the game",
                "Ignore {0} changes of {1} that seem to come only from an earlier version of the game", mod);
        }
        if (stale == 0)
        {
            return shows
                ? Plural(missing, "Ignore {0} change of {1} that mentions a show that doesn't exist", "Ignore {0} changes of {1} that mention shows that don't exist", mod)
                : Plural(missing, "Ignore {0} change of {1} that mentions a file that doesn't exist", "Ignore {0} changes of {1} that mention files that don't exist", mod);
        }
        var old = Plural(stale, "{0} that seems to come only from an earlier version of the game", "{0} that seem to come only from an earlier version of the game");
        var cites = shows
            ? Plural(missing, "{0} that mentions a show that doesn't exist", "{0} that mention shows that don't exist")
            : Plural(missing, "{0} that mentions a file that doesn't exist", "{0} that mention files that don't exist");
        return Tr($"Ignore {suspicions.Count} suspicious changes of {mod}: {old} and {cites}");
    }
}

/// <summary>Um botão que decide de uma vez os conflitos de que um mod participa.</summary>
public sealed partial class RivalChoice(string mod, ModNames names, Action<string> prefer)
{
    public string Text { get; } = Tr($"Use {names.Of(mod)} for the rest");

    [RelayCommand]
    private void Prefer() => prefer(mod);
}

/// <summary>Assistente de merge: escolher os mods, decidir os conflitos e gerar o pacote.</summary>
public sealed partial class MergeViewModel(IShell shell, IModKit kit) : PageViewModel(shell, kit)
{
    private List<CandidateViewModel> _all = [];
    private MergePlan? _plan;

    /// <summary>O idioma em que a revisão foi escrita.</summary>
    private Language? _language;

    /// <summary>Várias decisões estão mudando de uma vez; a conta é feita só no fim.</summary>
    private bool _isChangingAll;

    public override string Title => Tr("Merge Mods");

    /// <summary>Verdadeiro no segundo passo, em que os mods já foram comparados.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Shortcuts))]
    public partial bool IsReviewing { get; set; }

    /// <summary>Na revisão não há o que ler de novo: ela é dos mods como estavam ao serem comparados.</summary>
    public override IReadOnlyList<Shortcut> Shortcuts => IsReviewing ? [new("Escape", Tr("Choose other mods"), BackCommand)] : base.Shortcuts;

    // Passo 1: escolher os mods

    [ObservableProperty]
    public partial string Query { get; set; } = "";

    /// <summary>Mostra também os mods que só trocam arquivos inteiros, que raramente vale juntar.</summary>
    [ObservableProperty]
    public partial bool ShowAll { get; set; }

    public ObservableCollection<CandidateViewModel> Candidates { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CompareCommand))]
    [NotifyPropertyChangedFor(nameof(ChosenText))]
    public partial int Chosen { get; set; }

    public string ChosenText => Chosen switch
    {
        0 => Tr("Choose at least two mods"),
        _ => Plural(Chosen, "{0} mod chosen; at least one more is needed", "{0} mods chosen"),
    };

    // Passo 2: decidir os conflitos

    [ObservableProperty]
    public partial string Heading { get; set; } = "";

    public ObservableCollection<SharedFile> Files { get; } = [];

    public ObservableCollection<ConflictViewModel> Conflicts { get; } = [];

    public ObservableCollection<SuspectViewModel> Suspects { get; } = [];

    [ObservableProperty]
    public partial bool HasSuspects { get; set; }

    /// <summary>As células malformadas dos mods, que o pacote conserta; nulo se nenhum traz uma.</summary>
    [ObservableProperty]
    public partial FixedCellsViewModel? Fixes { get; set; }

    [ObservableProperty]
    public partial bool HasConflicts { get; set; }

    /// <summary>Algum conflito tem um lado que faz mais sentido que os outros.</summary>
    [ObservableProperty]
    public partial bool HasSuggestions { get; set; }

    /// <summary>Mods que participam de algum conflito, para decidir todos de uma vez.</summary>
    public ObservableCollection<RivalChoice> Rivals { get; } = [];

    public ObservableCollection<string> Warnings { get; } = [];

    [ObservableProperty]
    public partial bool HasWarnings { get; set; }

    [ObservableProperty]
    public partial string WarningsHeader { get; set; } = "";

    /// <summary>Conflitos ainda sem decisão.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GenerateCommand), nameof(AcceptSuggestionsCommand))]
    public partial int Remaining { get; set; }

    [ObservableProperty]
    public partial string Progress { get; set; } = "";

    [ObservableProperty]
    public partial string PackageName { get; set; } = Edit.PackageName.DefaultMerge;

    /// <summary>
    /// O que já está na pasta de saída com o nome do pacote e não junta estes mesmos mods; nulo se nada. Gerar só passa
    /// por cima disso com <see cref="Replaces"/>.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasClash))]
    [NotifyCanExecuteChangedFor(nameof(GenerateCommand))]
    public partial Message? Clash { get; set; }

    public bool HasClash => Clash is not null;

    /// <summary>O usuário aceitou passar por cima do pacote que já tem este nome.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GenerateCommand))]
    public partial bool Replaces { get; set; }

    partial void OnPackageNameChanged(string value) => CheckClash();

    /// <summary>Confere o nome de novo; um aceite dado para outro nome, ou outros mods, não vale para este.</summary>
    /// <returns>Verdadeiro se o aviso mudou.</returns>
    private bool CheckClash()
    {
        var clash = _plan is null ? null : ClashText.Of(Kit.FindPackageClash(PackageName, PackageKind.Merge, [.. _plan.Request.Mods.Select(m => m.Id)]), Kit.Names);
        if (clash == Clash) return false;
        Clash = clash;
        Replaces = false;
        return true;
    }

    /// <summary>Escolhe estes mods e já os compara.</summary>
    public async Task StartAsync(IReadOnlyList<ModPackage> mods)
    {
        await ShowAsync();
        var wanted = mods.Select(ModItem.KeyOf).ToHashSet();
        foreach (var candidate in _all) candidate.IsChosen = wanted.Contains(ModItem.KeyOf(candidate.Item.Mod));
        Filter();
        // As decisões de um merge anterior não valem para este.
        Conflicts.Clear();
        await CompareAsync();
    }

    /// <summary>Abre a revisão de um merge já comparado.</summary>
    public void Review(MergePlan plan, IReadOnlyDictionary<string, Choice> choices, string name)
    {
        PackageName = name;
        Show(plan, choices);
        IsReviewing = true;
    }

    protected override Task<bool> LoadAsync(bool refresh) => Shell.RunAsync(Tr("Reading the installed mods…"), async cancellation =>
    {
        var before = _all.Where(c => c.IsChosen).Select(c => c.Item.Mod).ToList();
        var chosen = before.Select(ModItem.KeyOf).ToHashSet();
        var inventory = await Kit.ScanAsync(refresh, cancellation);
        Shell.ForgetInstalled(inventory.Mods);
        _all =
        [
            .. Shell.LooseMods.Concat(inventory.Mods.Where(m => m.IsMergeable && m.Assets.Count > 0).OrderBy(m => m.Title, StringComparer.OrdinalIgnoreCase).ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase))
                .Select(m => new CandidateViewModel(new ModItem(m).Among(inventory.Mods, Kit.Names), Count) { IsChosen = chosen.Contains(ModItem.KeyOf(m)) }),
        ];
        // Um aberto de um arquivo que foi instalado continua escolhido, agora como o instalado.
        foreach (var mod in before.Where(m => m.EnabledSource == ModPackage.NotInstalled)) Choose(mod);
        Filter();
        // Uma instalação põe o pacote na pasta de saída, e ela pode ter sido trocada por outra.
        CheckClash();
        // Em outro idioma, a revisão é escrita de novo, com as mesmas decisões.
        if (_plan is not null && _language != Language.Current) await CompareAgainAsync(cancellation);
    });

    private void Count() => Chosen = _all.Count(c => c.IsChosen);

    partial void OnQueryChanged(string value) => Filter();

    partial void OnShowAllChanged(bool value) => Filter();

    private void Filter()
    {
        Candidates.Clear();
        foreach (var candidate in _all.Where(c => c.IsChosen || ((ShowAll || c.Item.HasValues) && c.Item.Matches(Query.Trim())))) Candidates.Add(candidate);
        Count();
    }

    /// <summary>Acrescenta um mod que não está instalado.</summary>
    [RelayCommand]
    private async Task AddFileAsync()
    {
        if (await Shell.OpenModAsync() is not { } mod) return;
        await ShowAsync();
        Choose(mod);
        Filter();
    }

    /// <summary>Escolhe um mod aberto de um arquivo ou, se ele já está no jogo com o mesmo conteúdo, o instalado.</summary>
    private void Choose(ModPackage mod) =>
        _all.Where(c => c.Item.Mod.Fingerprint == mod.Fingerprint).OrderByDescending(c => ModItem.KeyOf(c.Item.Mod) == ModItem.KeyOf(mod)).ThenByDescending(c => c.Item.Mod.Enabled).FirstOrDefault()?.IsChosen = true;

    private bool CanCompare => Chosen >= 2;

    [RelayCommand(CanExecute = nameof(CanCompare))]
    private Task CompareAsync() => Shell.RunAsync(Tr("Comparing the mods with the game and with each other…"), async cancellation =>
    {
        var plan = await Kit.PlanMergeAsync(new MergeRequest { Mods = [.. _all.Where(c => c.IsChosen).Select(c => c.Item.Mod)] }, cancellation);
        if (_plan is not null && !NamesOf(_plan).SetEquals(NamesOf(plan)))
        {
            // O nome, e o aceite de passar por cima do que está lá, foram dados para outro merge.
            PackageName = Edit.PackageName.DefaultMerge;
            Replaces = false;
        }
        Show(plan, Choices);
        IsReviewing = true;
    });

    /// <summary>Os mods de um merge, pelo nome, como no aviso de nome repetido: instalado o pacote, eles mudam de pasta.</summary>
    private static HashSet<string> NamesOf(MergePlan plan) => plan.Request.Mods.Select(m => m.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

    [RelayCommand]
    private void Back() => IsReviewing = false;

    private void Show(MergePlan plan, IReadOnlyDictionary<string, Choice> choices)
    {
        _plan = plan;
        _language = Language.Current;
        CheckClash();
        var outcome = plan.Outcome;
        var names = new ModNames(plan.Request.Mods);
        Heading = string.Join(" + ", plan.Request.Mods.Select(m => m.Label));

        var accepted = outcome.Accepted.ToLookup(a => a.Change.Path.Asset, StringComparer.OrdinalIgnoreCase);
        var conflicts = outcome.Conflicts.ToLookup(c => c.Path.Asset, StringComparer.OrdinalIgnoreCase);
        Replace(Files, accepted.Select(g => g.Key).Union(conflicts.Select(g => g.Key), StringComparer.OrdinalIgnoreCase).Select(path => new SharedFile(path, new MergeOutcome([.. accepted[path]], [.. conflicts[path]]))).OrderByDescending(f => f.HasConflicts));
        Replace(Warnings, plan.Warnings);
        HasWarnings = Warnings.Count > 0;
        WarningsHeader = Plural(Warnings.Count, "{0} warning about the mods' files", "{0} warnings about the mods' files");
        Replace(Suspects, plan.Diffs.Select(d => (d.ModId, Suspicions: d.Changes.Select(c => c.Suspicion).OfType<Suspicion>().ToList())).Where(d => d.Suspicions.Count > 0)
            .Select(d => new SuspectViewModel(d.ModId, d.Suspicions, plan.Request.IgnoreSuspect.Contains(d.ModId, StringComparer.OrdinalIgnoreCase), ReplanAsync, names)));
        var cells = plan.Diffs.SelectMany(d => d.FixedCells.Select(f => ((string?)d.ModId, f))).ToList();
        Fixes = cells.Count == 0 ? null : new FixedCellsViewModel(cells, isOn: !plan.Request.KeepBrokenJson, () => _ = ReplanAsync(), names);
        Replace(Rivals, outcome.Conflicts.SelectMany(c => c.Sides).SelectMany(s => s.Mods).Distinct(StringComparer.OrdinalIgnoreCase).Select(m => new RivalChoice(m, names, Prefer)));
        ChangeAll(() => Replace(Conflicts, outcome.Conflicts.Select(c => new ConflictViewModel(c, choices.GetValueOrDefault(c.Id), Recount, names))));
        HasSuspects = Suspects.Count > 0;
        HasConflicts = Conflicts.Count > 0;
        HasSuggestions = Conflicts.Any(c => c.Conflict.Suggestion is not null);
    }

    private static void Replace<T>(ObservableCollection<T> collection, IEnumerable<T> items)
    {
        var now = items.ToList();
        collection.Clear();
        foreach (var item in now) collection.Add(item);
    }

    private void ChangeAll(Action change)
    {
        _isChangingAll = true;
        change();
        _isChangingAll = false;
        Recount();
    }

    private void Recount()
    {
        if (_isChangingAll) return;
        Remaining = Conflicts.Count(c => !c.IsDecided);
        Progress = Conflicts.Count == 0 ? Tr("No conflicts: everything merges by itself.") : Remaining == 0 ? Tr("All the conflicts are decided.") : Plural(Remaining, "{0} of {1} left to decide.", "{0} of {1} left to decide.", Plural(Conflicts.Count, "{0} conflict", "{0} conflicts"));
        GenerateCommand.NotifyCanExecuteChanged();
        AcceptSuggestionsCommand.NotifyCanExecuteChanged();
    }

    private IReadOnlyDictionary<string, Choice> Choices => Conflicts.Where(c => c.IsDecided).ToDictionary(c => c.Conflict.Id, c => c.Choice!);

    /// <summary>As mudanças suspeitas de um mod foram ignoradas ou voltaram a valer, ou mudou o que fazer com as células malformadas.</summary>
    private async Task ReplanAsync()
    {
        // Sem um plano novo, as chaves voltam a mostrar o que o atual faz.
        if (!await Shell.RunAsync(Tr("Comparing again…"), CompareAgainAsync)) Show(_plan!, Choices);
    }

    /// <summary>Refaz o plano com o que as chaves da tela pedem.</summary>
    private async Task CompareAgainAsync(CancellationToken cancellation)
    {
        var ignored = Suspects.Where(s => s.IsIgnored).Select(s => s.Mod).ToList();
        Show(await Kit.ReplanMergeAsync(_plan!, ignored, keepBrokenJson: Fixes is { IsOn: false }, cancellation), Choices);
    }

    /// <summary>Nos conflitos sem decisão de que o mod participa, vale a versão dele.</summary>
    /// <param name="mod">ID do mod.</param>
    public void Prefer(string mod) => ChangeAll(() =>
    {
        foreach (var conflict in Conflicts.Where(c => !c.IsDecided)) conflict.Choose(mod);
    });

    private bool HasPendingSuggestions => Conflicts.Any(c => !c.IsDecided && c.Conflict.Suggestion is not null);

    [RelayCommand(CanExecute = nameof(HasPendingSuggestions))]
    private void AcceptSuggestions() => ChangeAll(() =>
    {
        foreach (var conflict in Conflicts.Where(c => !c.IsDecided && c.Conflict.Suggestion is not null)) conflict.Choose(conflict.Conflict.Suggestion!.Mods[0]);
    });

    private bool CanGenerate => _plan is not null && Remaining == 0 && (!HasClash || Replaces);

    [RelayCommand(CanExecute = nameof(CanGenerate))]
    private Task GenerateAsync() => Shell.RunAsync(Tr("Building the package and checking the result…"), async cancellation =>
    {
        // A pasta de saída pode ter mudado desde que o nome foi digitado: um aviso novo pede um aceite novo.
        if (CheckClash() && HasClash) return;
        // Nada foi gravado ainda: o pacote só vai para a pasta de saída se o usuário confirmar a instalação.
        var (merge, package) = await Kit.MergeAsync(_plan!, Choices, PackageName, Replaces, cancellation);
        await Shell.InstallAsync(package, merge.Dependents.Count == 0
            ? []
            : [Plural(merge.Dependents.Count, "{0} change was left out because it depends on what lost a conflict. The package's manifest.json says which one.",
                "{0} changes were left out because they depend on what lost a conflict. The package's manifest.json says which ones.")]);
    });
}

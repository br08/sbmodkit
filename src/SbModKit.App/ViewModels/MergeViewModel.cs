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
    public string Text { get; } = Tr($"Use {names.Of(mod)}");

    [RelayCommand]
    private void Prefer() => prefer(mod);
}

/// <summary>Assistente de merge: escolher os mods, decidir os conflitos e gerar o pacote.</summary>
public sealed partial class MergeViewModel(IShell shell, IModKit kit) : PageViewModel(shell, kit)
{
    private List<CandidateViewModel> _all = [];
    private MergePlan? _plan;
    private IReadOnlyList<Shortcut>? _reviewKeys;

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
    public override IReadOnlyList<Shortcut> Shortcuts => IsReviewing ? _reviewKeys ??= [.. ReviewKeys()] : base.Shortcuts;

    /// <summary>As da revisão. As que escolhem uma opção ou passam de roda estão escritas ao lado do que fazem, e as setas dispensam explicação.</summary>
    private IEnumerable<Shortcut> ReviewKeys()
    {
        if (HasOpen) yield return new("N", Tr("Next to decide"), NextOpenCommand);
        if (HasConflicts)
        {
            foreach (var (key, step) in new[] { ("Right", 1), ("Down", 1), ("Left", -1), ("Up", -1) }) yield return new(key, "", StepCommand) { Parameter = step, IsShownInPlace = true };
            yield return new("A", "", PreviousWheelCommand) { IsShownInPlace = true };
            yield return new("D", "", GoToNextWheelCommand) { IsShownInPlace = true };
            foreach (var key in new[] { "D", "NumPad" })
            {
                yield return new(key + "0", "", ClearDecisionCommand) { IsShownInPlace = true };
                for (var number = 1; number <= 9; number++) yield return new(key + number, "", ChooseCommand) { Parameter = number, IsShownInPlace = true };
            }
        }
        yield return new("Escape", Tr("Choose other mods"), BackCommand);
    }

    // Passo 1: escolher os mods

    [ObservableProperty]
    public partial string Query { get; set; } = "";

    /// <summary>Mostra também os mods que só trocam arquivos inteiros, que raramente vale juntar.</summary>
    [ObservableProperty]
    public partial bool ShowAll { get; set; }

    public ObservableCollection<CandidateViewModel> Candidates { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CompareCommand))]
    [NotifyPropertyChangedFor(nameof(ChosenText), nameof(HasChosen))]
    public partial int Chosen { get; set; }

    public bool HasChosen => Chosen > 0;

    public string ChosenText => Chosen switch
    {
        0 => Tr("Choose at least two mods"),
        _ => Plural(Chosen, "{0} mod chosen; at least one more is needed", "{0} mods chosen"),
    };

    /// <summary>Os mods escolhidos, os arquivos em que mexem e o pacote que sairia; nulo sem nenhum. Sai do inventário, sem comparar nada.</summary>
    [ObservableProperty]
    public partial Diagram? Diagram { get; set; }

    // Passo 2: decidir os conflitos

    [ObservableProperty]
    public partial string Heading { get; set; } = "";

    /// <summary>Os arquivos sem nada a decidir.</summary>
    public ObservableCollection<SharedFile> Files { get; } = [];

    [ObservableProperty]
    public partial string FilesHeader { get; set; } = "";

    [ObservableProperty]
    public partial bool HasFiles { get; set; }

    /// <summary>As rodas, na ordem em que A e D passam por elas.</summary>
    public ObservableCollection<WheelViewModel> Wheels { get; } = [];

    /// <summary>A roda à vista.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NextWheel), nameof(HasPreviousWheel))]
    [NotifyCanExecuteChangedFor(nameof(PreviousWheelCommand), nameof(GoToNextWheelCommand))]
    public partial WheelViewModel? Wheel { get; set; }

    /// <summary>A que aparece na borda; nula na última.</summary>
    public WheelViewModel? NextWheel => Wheels.ElementAtOrDefault(Place + 1);

    public bool HasPreviousWheel => Place > 0;

    private int Place => Wheel is null ? Wheels.Count : Wheels.IndexOf(Wheel);

    /// <summary>O conflito escolhido na roda à vista, com as opções à esquerda; nulo se não há nenhum conflito.</summary>
    [ObservableProperty]
    public partial ConflictViewModel? Current { get; set; }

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

    /// <summary>Em cima dos botões que decidem de uma vez o que falta.</summary>
    public string RestText => Plural(Remaining, "For the {0} left", "For the {0} left");

    /// <summary>Mods que participam de algum conflito, para decidir todos de uma vez.</summary>
    public ObservableCollection<RivalChoice> Rivals { get; } = [];

    public ObservableCollection<string> Warnings { get; } = [];

    [ObservableProperty]
    public partial bool HasWarnings { get; set; }

    [ObservableProperty]
    public partial string WarningsHeader { get; set; } = "";

    /// <summary>Conflitos ainda sem decisão.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GenerateCommand), nameof(AcceptSuggestionsCommand), nameof(NextOpenCommand))]
    [NotifyPropertyChangedFor(nameof(RestText))]
    public partial int Remaining { get; set; }

    /// <summary>Sem nada a decidir, a tecla que leva ao que falta sai do rodapé.</summary>
    partial void OnRemainingChanged(int oldValue, int newValue)
    {
        if (oldValue > 0 == newValue > 0) return;
        _reviewKeys = null;
        OnPropertyChanged(nameof(Shortcuts));
    }

    [ObservableProperty]
    public partial int Decided { get; set; }

    /// <summary>Há o que limpar: alguma opção marcada, em qualquer roda.</summary>
    [ObservableProperty]
    public partial bool HasAnswers { get; set; }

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
        // As decisões de um merge anterior não valem para este. Se este não chegar a ser comparado, elas continuam na tela, com ele.
        await CompareChosenAsync(keepsDecisions: false);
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

    /// <summary>Desmarca todos os mods. Nenhum sai da lista, nem os que a busca esconderia, como ao desmarcar um por um.</summary>
    [RelayCommand]
    private void UndoSelection()
    {
        foreach (var candidate in _all) candidate.IsChosen = false;
    }

    private void Count()
    {
        var chosen = _all.Where(c => c.IsChosen).Select(c => c.Item).ToList();
        Chosen = chosen.Count;
        Diagram = MergeDiagram.Of(chosen);
    }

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
    private Task CompareAsync() => CompareChosenAsync(keepsDecisions: true);

    private Task CompareChosenAsync(bool keepsDecisions) => Shell.RunAsync(Tr("Comparing the mods with the game and with each other…"), async cancellation =>
    {
        var plan = await Kit.PlanMergeAsync(new MergeRequest { Mods = [.. _all.Where(c => c.IsChosen).Select(c => c.Item.Mod)] }, cancellation);
        if (_plan is not null && !NamesOf(_plan).SetEquals(NamesOf(plan)))
        {
            // O nome, e o aceite de passar por cima do que está lá, foram dados para outro merge.
            PackageName = Edit.PackageName.DefaultMerge;
            Replaces = false;
        }
        Show(plan, keepsDecisions ? Choices : new Dictionary<string, Choice>());
        IsReviewing = true;
    });

    /// <summary>Os mods de um merge, pelo nome, como no aviso de nome repetido: instalado o pacote, eles mudam de pasta.</summary>
    private static HashSet<string> NamesOf(MergePlan plan) => plan.Request.Mods.Select(m => m.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

    [RelayCommand]
    private void Back() => IsReviewing = false;

    private void Show(MergePlan plan, IReadOnlyDictionary<string, Choice> choices)
    {
        // Os mesmos mods, comparados de novo, continuam no conflito em que o usuário estava.
        var open = Current?.Conflict.Id;
        _plan = plan;
        _language = Language.Current;
        CheckClash();
        var outcome = plan.Outcome;
        var names = new ModNames(plan.Request.Mods);
        Heading = string.Join(" + ", plan.Request.Mods.Select(m => m.Label));

        var accepted = outcome.Accepted.ToLookup(a => a.Change.Path.Asset, StringComparer.OrdinalIgnoreCase);
        var conflicts = outcome.Conflicts.ToLookup(c => c.Path.Asset, StringComparer.OrdinalIgnoreCase);
        var files = accepted.Select(g => g.Key).Union(conflicts.Select(g => g.Key), StringComparer.OrdinalIgnoreCase).Select(path => (Path: path, Outcome: new MergeOutcome([.. accepted[path]], [.. conflicts[path]]))).ToList();
        Replace(Files, files.Where(f => f.Outcome.Conflicts.Count == 0).Select(f => new SharedFile(f.Path, f.Outcome)));
        HasFiles = Files.Count > 0;
        FilesHeader = Plural(Files.Count, "{0} file merges by itself", "{0} files merge by themselves");
        Replace(Warnings, plan.Warnings);
        HasWarnings = Warnings.Count > 0;
        WarningsHeader = Plural(Warnings.Count, "{0} warning about the mods' files", "{0} warnings about the mods' files");
        Replace(Suspects, plan.Diffs.Select(d => (d.ModId, Suspicions: d.Changes.Select(c => c.Suspicion).OfType<Suspicion>().ToList())).Where(d => d.Suspicions.Count > 0)
            .Select(d => new SuspectViewModel(d.ModId, d.Suspicions, plan.Request.IgnoreSuspect.Contains(d.ModId, StringComparer.OrdinalIgnoreCase), ReplanAsync, names)));
        var cells = plan.Diffs.SelectMany(d => d.FixedCells.Select(f => ((string?)d.ModId, f))).ToList();
        Fixes = cells.Count == 0 ? null : new FixedCellsViewModel(cells, isOn: !plan.Request.KeepBrokenJson, () => _ = ReplanAsync(), names);
        Replace(Rivals, outcome.Conflicts.SelectMany(c => c.Sides).SelectMany(s => s.Mods).Distinct(StringComparer.OrdinalIgnoreCase).Select(m => new RivalChoice(m, names, Prefer)));
        ChangeAll(() => Replace(Conflicts, outcome.Conflicts.Select(c => new ConflictViewModel(c, choices.GetValueOrDefault(c.Id), Recount, names, Kit.Knowledge))));
        HasSuspects = Suspects.Count > 0;
        HasConflicts = Conflicts.Count > 0;
        HasSuggestions = Conflicts.Any(c => c.Conflict.Suggestion is not null);
        Wheel = null;
        Current = null;
        Replace(Wheels, WheelViewModel.Of(files, Conflicts, conflict => Current = conflict));
        if (Conflicts.FirstOrDefault(c => c.Conflict.Id == open) is { } same) GoTo(same);
        else ShowWheel(Wheels[0]);
        _reviewKeys = null;
        OnPropertyChanged(nameof(Shortcuts));
    }

    private void GoTo(ConflictViewModel conflict)
    {
        var wheel = Wheels.First(w => w.Conflicts.Contains(conflict));
        wheel.Selected = conflict;
        ShowWheel(wheel);
    }

    private void ShowWheel(WheelViewModel wheel)
    {
        Wheel = wheel;
        Current = wheel.Selected;
    }

    [RelayCommand(CanExecute = nameof(HasPreviousWheel))]
    private void PreviousWheel() => ShowWheel(Wheels[Place - 1]);

    private bool HasNextWheel => NextWheel is not null;

    [RelayCommand(CanExecute = nameof(HasNextWheel))]
    private void GoToNextWheel() => ShowWheel(NextWheel!);

    /// <summary>Passa ao conflito vizinho na roda à vista; depois do último vem o primeiro.</summary>
    [RelayCommand]
    private void Step(int step)
    {
        if (Wheel is not { Conflicts: { Count: > 0 } conflicts } || Current is null) return;
        GoTo(conflicts[(conflicts.ToList().IndexOf(Current) + step + conflicts.Count) % conflicts.Count]);
    }

    private bool HasOpen => Remaining > 0;

    /// <summary>Passa ao próximo conflito sem decisão, na ordem das rodas, também em outra; depois do último, volta ao começo.</summary>
    [RelayCommand(CanExecute = nameof(HasOpen))]
    private void NextOpen()
    {
        var all = Wheels.SelectMany(w => w.Conflicts).ToList();
        var from = Current is null ? -1 : all.IndexOf(Current);
        GoTo(all.Skip(from + 1).Concat(all.Take(from + 1)).First(c => !c.IsDecided));
    }

    /// <summary>A opção de digitar o valor foi escolhida pela tecla: o cursor vai para o campo dela.</summary>
    public event Action? TypingStarted;

    /// <summary>Escolhe uma das opções do conflito aberto, pelo número.</summary>
    [RelayCommand]
    private void Choose(int number)
    {
        if (Current?.Options.ElementAtOrDefault(number - 1) is not { } option) return;
        option.IsChosen = true;
        if (option.IsTyped) TypingStarted?.Invoke();
    }

    /// <summary>O conflito aberto volta a ficar sem decisão.</summary>
    [RelayCommand]
    private void ClearDecision() => ChangeAll(() => Current?.Clear());

    /// <summary>Todos os conflitos, de todas as rodas, voltam a ficar sem decisão.</summary>
    [RelayCommand]
    private void ClearDecisions() => ChangeAll(() =>
    {
        foreach (var conflict in Conflicts) conflict.Clear();
    });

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
        Decided = Conflicts.Count - Remaining;
        HasAnswers = Conflicts.Any(c => c.IsAnswered);
        Progress = Conflicts.Count == 0 ? Tr("Everything merges by itself: just give the package a name.") : Plural(Conflicts.Count, "{1} of {0} conflict decided", "{1} of {0} conflicts decided", Decided);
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

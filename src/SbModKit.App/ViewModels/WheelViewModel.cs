using CommunityToolkit.Mvvm.ComponentModel;
using SbModKit.Merge;

namespace SbModKit.App.ViewModels;

/// <summary>Uma roda: os conflitos de uma tabela, ou parte deles, com o que se junta sozinho nela.</summary>
public sealed class WheelViewModel : ObservableObject
{
    private readonly Action<ConflictViewModel> _selected;
    private ConflictViewModel? _current;

    /// <param name="title">O nome da tabela.</param>
    /// <param name="tip">O caminho dela no jogo; nulo se a roda não é de uma tabela só.</param>
    /// <param name="part">Que roda é esta, numa tabela que não cabe numa só; nulo se cabe.</param>
    /// <param name="outcome">Tudo o que acontece com a tabela.</param>
    /// <param name="selected">Avisa que outro conflito foi escolhido.</param>
    private WheelViewModel(string title, string? tip, string icon, string? part, MergeOutcome outcome, IReadOnlyList<ConflictViewModel> conflicts, Action<ConflictViewModel> selected)
    {
        (Title, Tip, Icon, Part, Conflicts, _selected) = (title, tip, icon, part, conflicts, selected);
        Dots = Math.Min(outcome.Automatic, WheelLayout.MostDots);
        AloneText = outcome.Automatic == 0 ? null : Plural(outcome.Automatic, "{0} merges alone", "{0} merge alone");
        SameText = outcome.Identical == 0 ? null : Plural(outcome.Identical, "{0} identical##in the mods", "{0} identical##in the mods");
        // De uma tabela em várias rodas, o número é o dela inteira, em todas.
        ConflictsText = conflicts.Count == 0 ? null : Plural(outcome.Conflicts.Count, "{0} conflict", "{0} conflicts");
        _current = conflicts.FirstOrDefault(c => !c.IsDecided) ?? conflicts.FirstOrDefault();
    }

    public string Title { get; }

    public string? Tip { get; }

    public string Icon { get; }

    /// <summary>"1 de 3".</summary>
    public string? Part { get; }

    public string? AloneText { get; }

    public string? SameText { get; }

    public string? ConflictsText { get; }

    /// <summary>Quantos pontos ela mostra, um por mudança que se junta sozinha, até o limite.</summary>
    public int Dots { get; }

    public IReadOnlyList<ConflictViewModel> Conflicts { get; }

    /// <summary>O conflito escolhido. Uma roda que os tem nunca fica sem um: a lista, ao trocar de roda, pede nenhum ou o da outra.</summary>
    public ConflictViewModel? Selected
    {
        get => _current;
        set
        {
            if (value is null || value == _current || !Conflicts.Contains(value)) return;
            _current = value;
            OnPropertyChanged();
            _selected(value);
        }
    }

    /// <summary>As rodas de uma junção: uma por tabela com conflito, mais de uma se não couberem, e uma para os arquivos inteiros.</summary>
    /// <param name="files">Cada arquivo da junção e o que acontece com ele, na ordem em que aparecem.</param>
    public static IReadOnlyList<WheelViewModel> Of(IReadOnlyList<(string Path, MergeOutcome Outcome)> files, IReadOnlyList<ConflictViewModel> conflicts, Action<ConflictViewModel> selected)
    {
        if (conflicts.Count == 0)
        {
            var all = new MergeOutcome([.. files.SelectMany(f => f.Outcome.Accepted)], []);
            return [new WheelViewModel(Tr("No conflicts"), null, "JoinIcon", null, all, [], selected)];
        }
        var tables = conflicts.Where(c => !c.IsWholeFile).ToLookup(c => c.Conflict.Path.Asset, StringComparer.OrdinalIgnoreCase);
        var whole = conflicts.Where(c => c.IsWholeFile).ToList();
        return
        [
            .. files.Where(f => tables.Contains(f.Path)).SelectMany(f => Split(SbModKit.Core.GamePath.ShortName(f.Path), f.Path, "TableIcon", f.Outcome, [.. tables[f.Path]])),
            .. whole.Count == 0 ? [] : Split(Tr("Whole files"), null, "BoxIcon", new MergeOutcome([], [.. whole.Select(c => c.Conflict)]), whole),
        ];

        IEnumerable<WheelViewModel> Split(string title, string? tip, string icon, MergeOutcome outcome, IReadOnlyList<ConflictViewModel> its)
        {
            var parts = WheelLayout.Split(its, c => c.Title);
            return parts.Select((part, i) => new WheelViewModel(title, tip, icon, parts.Count == 1 ? null : Tr($"{i + 1} of {parts.Count}"), outcome, part, selected));
        }
    }
}

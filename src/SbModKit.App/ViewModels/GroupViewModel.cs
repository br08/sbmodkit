using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SbModKit.Core.Domain;
using SbModKit.Core.Values;
using SbModKit.Diff;
using SbModKit.Knowledge.Grouping;

namespace SbModKit.App.ViewModels;

/// <summary>Um grupo de mudanças que se liga ou desliga junto.</summary>
/// <param name="switched">Avisa que o grupo foi ligado ou desligado.</param>
/// <param name="edited">Avisa que um valor foi trocado.</param>
public sealed partial class GroupViewModel(int number, ChangeGroup group, Action switched, Action edited) : ObservableObject
{
    private const int Page = 50;

    /// <summary>A linha da última mudança mostrada: as seguintes da mesma linha não a repetem.</summary>
    private string? _lastPlace;

    public int Number { get; } = number;

    public ChangeGroup Group { get; } = group;

    public string Title => Group.Title;

    public IReadOnlyList<string> Tags => Group.Tags;

    public bool IsSuspect => Group.IsSuspect;

    /// <summary>Por que o grupo parece não ser intenção do autor; nulo se ele não é suspeito.</summary>
    public string? SuspectText => !Group.IsSuspect ? null : Group.Changes switch
    {
        var all when all.All(c => c.Suspicion!.IsStale) => Tr("Seems to be just an old table, and not what the author meant. Turn it off to keep the game's current content."),
        var all when all.Any(c => c.Suspicion!.IsStale) => Tr("Doesn't seem to be what the author meant. Turn it off to keep the game's current content."),
        var all when all.All(c => c.Suspicion!.IsMissingShow) => Tr("Points to shows that don't exist in the game or in the mod: the game doesn't find them. Turn it off to keep the game's current content."),
        _ => Tr("Points to files that don't exist in the game or in the mod: the game doesn't find them. Turn it off to keep the game's current content."),
    };

    public string CountText => Plural(Group.Changes.Count, "{0} change", "{0} changes");

    /// <summary>O mesmo sem a palavra, para a linha do grupo: em cima da lista está escrito o que se conta.</summary>
    public string Count => Group.Changes.Count.ToString(CultureInfo.InvariantCulture);

    /// <summary>O que o grupo faz.</summary>
    public OutlineViewModel Explanation { get; } = new(group.Explanation);

    /// <summary>As que já foram mostradas. Só são criadas quando o usuário abre a lista: um mod pode ter milhares.</summary>
    public ObservableCollection<ChangeViewModel> Changes { get; } = [];

    [ObservableProperty]
    public partial bool IsOn { get; set; } = true;

    /// <summary>O cartão começa recolhido, só com o título: a lista de grupos cabe na tela.</summary>
    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    /// <summary>Numa janela larga, o que ele faz aparece ao lado da lista de grupos.</summary>
    [ObservableProperty]
    public partial bool IsShown { get; set; }

    /// <summary>Dentro do cartão aberto, a lista das mudanças, uma a uma.</summary>
    [ObservableProperty]
    public partial bool ShowsChanges { get; set; }

    public string ChangesHeader => Plural(Group.Changes.Count, "See the change in the table", "See the {0} changes, one by one");

    /// <summary>Quantas das mudanças ainda não foram mostradas.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MoreText))]
    public partial int Hidden { get; set; } = group.Changes.Count;

    public string? MoreText => Hidden == 0 ? null : Tr($"Show {Math.Min(Page, Hidden)} more of {Hidden}");

    /// <summary>Quantas das mudanças saem por dependerem de outro grupo, que está desligado.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UndoneText))]
    public partial int Undone { get; set; }

    public string? UndoneText => Undone == 0 ? null : Plural(Undone, "{0} of {1} undone by what was turned off", "{0} of {1} undone by what was turned off", Group.Changes.Count);

    /// <summary>Este é o mesmo grupo, escrito em outro idioma: continua como o usuário o deixou.</summary>
    public void ContinueFrom(GroupViewModel before)
    {
        while (Changes.Count < before.Changes.Count) ShowMore();
        var changes = before.Changes.ToDictionary(c => c.Change.Id);
        foreach (var change in Changes)
        {
            if (!changes.TryGetValue(change.Change.Id, out var same)) continue;
            change.Text = same.Text;
            change.IsEditing = same.IsEditing;
        }
        IsOpen = before.IsOpen;
        ShowsChanges = before.ShowsChanges;
        IsOn = before.IsOn;
    }

    partial void OnIsOnChanged(bool value) => switched();

    partial void OnShowsChangesChanged(bool value)
    {
        if (value && Changes.Count == 0) ShowMore();
    }

    [RelayCommand]
    private void ShowMore()
    {
        foreach (var change in Group.Changes.Skip(Changes.Count).Take(Page).ToList())
        {
            var place = ChangeText.Address(change.Path.WithField(ValuePath.Empty));
            Changes.Add(new ChangeViewModel(change, place == _lastPlace ? null : place, edited));
            _lastPlace = place;
        }
        Hidden = Group.Changes.Count - Changes.Count;
    }
}

/// <summary>Uma mudança na lista de um grupo, com o valor editável quando é simples.</summary>
/// <param name="place">A tabela e a linha; nulo se são as mesmas da mudança de cima.</param>
/// <param name="edited">Avisa que o valor foi trocado.</param>
public sealed partial class ChangeViewModel(Change change, string? place, Action edited) : ObservableObject
{
    private readonly string _original = (change.Value as ScalarNode)?.Text ?? "";

    public Change Change { get; } = change;

    public string? Place { get; } = place;

    /// <summary>O campo com o valor antes e depois; numa linha nova, tudo o que ela traz.</summary>
    public OutlineViewModel Outline { get; } = new([ChangeText.Outline(change)], room: 1);

    public string? Suspicion => Change.Suspicion?.Detail;

    /// <summary>Linhas inteiras, listas e o que o mod tira não têm um texto só para trocar.</summary>
    public bool CanEdit { get; } = !change.Path.Field.IsEmpty && change.Value is ScalarNode
    {
        Type: ScalarType.Str or ScalarType.Name or ScalarType.Enum or ScalarType.Bool or ScalarType.Int or ScalarType.Float or ScalarType.JsonString or ScalarType.JsonNumber or ScalarType.JsonBool,
    };

    /// <summary>O campo de digitar está aberto.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEditButton))]
    public partial bool IsEditing { get; set; }

    public bool ShowEditButton => CanEdit && !IsEditing;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEdited))]
    public partial string Text { get; set; } = (change.Value as ScalarNode)?.Text ?? "";

    public bool IsEdited => CanEdit && Text != _original;

    partial void OnTextChanged(string value) => edited();

    [RelayCommand]
    private void Edit() => IsEditing = true;

    /// <summary>Volta ao valor do mod.</summary>
    [RelayCommand]
    public void Reset()
    {
        Text = _original;
        IsEditing = false;
    }
}

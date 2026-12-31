using CommunityToolkit.Mvvm.ComponentModel;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Core.Values;
using SbModKit.Diff;
using SbModKit.Knowledge;
using SbModKit.Merge;

namespace SbModKit.App.ViewModels;

/// <summary>Uma das respostas possíveis para um conflito.</summary>
/// <param name="who">Os mods que a querem, ou de onde mais ela vem.</param>
/// <param name="choice">Nula na opção de digitar o valor.</param>
/// <param name="note">Por que ela é, ou não, a melhor escolha.</param>
/// <param name="group">O conflito a que a opção pertence: só uma opção de cada um fica marcada.</param>
/// <param name="number">A posição dela, a partir de 1.</param>
public sealed partial class OptionViewModel(int number, string group, string who, string text, Choice? choice, string? note, Action<OptionViewModel> changed) : ObservableObject
{
    /// <summary>A tecla que a escolhe; nula depois da nona.</summary>
    public string? Key { get; } = number > 9 ? null : $"{number}";

    public string Group { get; } = group;

    public string Who { get; } = who;

    public string Text { get; } = text;

    public string? Note { get; } = note;

    public bool IsTyped => choice is null;

    [ObservableProperty]
    public partial bool IsChosen { get; set; }

    [ObservableProperty]
    public partial string Typed { get; set; } = "";

    /// <summary>Nula enquanto o valor não foi digitado.</summary>
    public Choice? Choice => choice ?? (Typed.Length == 0 ? null : Merge.Choice.Typed(Typed));

    partial void OnIsChosenChanged(bool value) => changed(this);

    partial void OnTypedChanged(string value)
    {
        // Começar a digitar já é escolher esta opção.
        if (value.Length > 0) IsChosen = true;
        changed(this);
    }
}

/// <summary>Um conflito à espera de uma decisão.</summary>
public sealed partial class ConflictViewModel : ObservableObject
{
    private readonly Action _changed;

    /// <param name="choice">Decisão já tomada antes; deixa de valer se o mod escolhido não está mais no conflito.</param>
    /// <param name="names">Como chamar os mods.</param>
    public ConflictViewModel(Conflict conflict, Choice? choice, Action changed, ModNames names, KnowledgeBase knowledge)
    {
        _changed = changed;
        Conflict = conflict;
        Address = ChangeText.Address(conflict.Path);
        Title = conflict.Path.Container is { } row ? knowledge.MoveOf(conflict.Path.Scope, row) ?? row : GamePath.ShortName(conflict.Path.Asset);
        About = conflict.Sides.SelectMany(s => s.Changes).Select(knowledge.TitleOf).FirstOrDefault(t => t is not null);
        var options = conflict.Sides.Zip(ConflictText.Sides(conflict, 240), (side, text) => (Side: side, Text: text)).Select((s, i) => new OptionViewModel(
            i + 1, conflict.Id, ListOf(s.Side.Mods.Select(names.Of)), s.Text, Choice.Of(s.Side.Mods[0]), s.Side == conflict.Suggestion ? Tr("suggested") : ChangeText.Suspicion(s.Side.Changes), OnOptionChanged)).ToList();
        if (ConflictText.Vanilla(conflict, 240) is { } vanilla) options.Add(new OptionViewModel(options.Count + 1, conflict.Id, Tr("Keep the game's version"), vanilla, Choice.Vanilla, null, OnOptionChanged));
        // Uma lista ou estrutura teria de ser digitada no formato interno do jogo.
        if (!conflict.Path.Field.IsEmpty && conflict.Sides.All(s => s.Value is ScalarNode)) options.Add(new OptionViewModel(options.Count + 1, conflict.Id, Tr("Another value"), "", null, null, OnOptionChanged));
        Options = options;
        if (choice is not null) Choose(choice);
    }

    public Conflict Conflict { get; }

    /// <summary>O nome do golpe no jogo ou, se ele não o nomeia, o da linha; o do arquivo, se é ele inteiro que está em disputa.</summary>
    public string Title { get; }

    /// <summary>O que está em disputa, como "Dano de equilíbrio das habilidades"; nulo se não se sabe dizer.</summary>
    public string? About { get; }

    /// <summary>O endereço técnico.</summary>
    public string Address { get; }

    /// <summary>Os mods trocam o mesmo arquivo, que não se compara por dentro.</summary>
    public bool IsWholeFile => Conflict.Path.Export is null;

    /// <summary>Como o leitor de tela o chama na roda, em que o resto só se vê.</summary>
    public string Spoken => IsDecided ? Tr($"{Title}, decided") : Tr($"{Title}, still to decide");

    public string Tip => $"{Title}\n{Address}";

    public IReadOnlyList<OptionViewModel> Options { get; }

    /// <summary>Nula enquanto o conflito não foi decidido.</summary>
    public Choice? Choice => Options.FirstOrDefault(o => o.IsChosen)?.Choice;

    public bool IsDecided => Choice is not null;

    /// <summary>Uma opção está marcada, mesmo a de digitar o valor, ainda sem ele.</summary>
    public bool IsAnswered => Options.Any(o => o.IsChosen);

    /// <summary>Volta a ficar sem decisão, e sem o valor digitado.</summary>
    public void Clear()
    {
        foreach (var option in Options)
        {
            option.IsChosen = false;
            option.Typed = "";
        }
    }

    /// <summary>Escolhe a versão de um mod, se ele participa deste conflito.</summary>
    /// <param name="mod">ID do mod.</param>
    public void Choose(string mod) => Choose(Choice.Of(mod));

    private void Choose(Choice choice)
    {
        var index = choice.Kind == ChoiceKind.Mod ? Conflict.Sides.ToList().FindIndex(s => s.Mods.Contains(choice.Value!, StringComparer.OrdinalIgnoreCase)) : -1;
        var option = choice.Kind switch
        {
            ChoiceKind.Mod => Options.ElementAtOrDefault(index),
            ChoiceKind.Custom => Options.FirstOrDefault(o => o.IsTyped),
            _ => Options.FirstOrDefault(o => o.Choice?.Kind == ChoiceKind.Vanilla),
        };
        if (option is null) return;
        if (option.IsTyped) option.Typed = choice.Value ?? "";
        option.IsChosen = true;
    }

    private void OnOptionChanged(OptionViewModel option)
    {
        if (option.IsChosen)
        {
            foreach (var other in Options.Where(o => o != option)) other.IsChosen = false;
        }
        OnPropertyChanged(nameof(IsDecided));
        OnPropertyChanged(nameof(IsAnswered));
        OnPropertyChanged(nameof(Spoken));
        _changed();
    }
}

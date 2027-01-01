using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SbModKit.Core;
using SbModKit.Install;
using SbModKit.Workspace;

namespace SbModKit.App.ViewModels;

/// <summary>Um arquivo que sai do disco, ou uma pasta que fica vazia.</summary>
public sealed record DeletedPlace(string Name, string? Note);

/// <summary>
/// O plano de apagar um mod. Nada sai da pasta do jogo até o usuário confirmar (§4.2, regra 1) e, se o mod se perderia, até
/// ele guardar uma cópia ou aceitar a perda. Escolher onde guardar abre a janela de novo, com outro plano.
/// </summary>
/// <param name="game">A pasta do jogo, para encurtar os caminhos.</param>
/// <param name="turnOff">Fecha esta janela e abre a de desligar o mod.</param>
/// <param name="chooseBackup">Pede uma pasta ao usuário e refaz o plano guardando lá uma cópia.</param>
/// <param name="clearBackup">Refaz o plano sem guardar a cópia.</param>
public sealed partial class DeleteViewModel(DeletePreview preview, GameLayout game, Func<Task> confirm, Func<Task> turnOff, Func<Task> chooseBackup, Func<Task> clearBackup, Action close) : ObservableObject, IConfirmation
{
    private readonly DeletePlan _plan = preview.Plan;

    public string Title => Tr($"Delete {_plan.Label}");

    /// <summary>"Os 3 arquivos dele saem de ~mods/Golpes. Isso não pode ser desfeito."</summary>
    public string Subtitle => Plural(_plan.Files.Count(), "Its file is removed from {1}.", "Its {0} files are removed from {1}.", Place(Folder)) + " " + Tr("This can't be undone.");

    public string HoldText => Tr("Hold to delete");

    public bool IsFinal => true;

    /// <summary>O mod está ligado e dá para desligá-lo: talvez baste isso.</summary>
    public bool CanTurnOff => preview.Mod is { Enabled: true, CanToggle: true };

    /// <summary>A chave da dica. Ela só desliga, e isso fecha esta janela.</summary>
    public bool IsOn
    {
        get => true;
        set
        {
            if (!value) _ = turnOff();
        }
    }

    /// <summary>O que muda em outros mods, nos perfis e no que podia ser desfeito.</summary>
    public IReadOnlyList<string> Notes => preview.Notes;

    /// <summary>Onde o mod continua depois de apagado; nulo se não fica nenhuma cópia.</summary>
    public string? CopyText => _plan switch
    {
        { BackupDirectory: { } backup } => Tr($"Before that, a copy of the mod goes to {backup}."),
        { Copy: { } copy } when GameLayout.IsArchive(copy) => Tr($"The mod is still in {copy}, and can be installed again on the Downloads screen."),
        { Copy: { } copy } => Tr($"The package is still in {copy}, and can be installed again on the Packages screen."),
        _ => null,
    };

    public bool HasBackup => _plan.BackupDirectory is not null;

    /// <summary>Não se achou outra cópia, e o usuário não pediu uma.</summary>
    public bool WarnsLoss => _plan.IsLost;

    /// <summary>O usuário aceitou que o mod se perca. Sem isto, ou sem uma cópia, não dá para confirmar.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NeedsChoice), nameof(MissingChoice))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    public partial bool AcceptsLoss { get; set; }

    /// <summary>Falta dizer o que fazer com o mod que se perderia.</summary>
    public bool NeedsChoice => WarnsLoss && !AcceptsLoss;

    public string? MissingChoice => NeedsChoice ? Tr("Choose where to save a copy, or check \"Delete without saving a copy\".") : null;

    /// <summary>Cada arquivo, a partir da pasta que o título diz, e cada pasta que fica vazia.</summary>
    public IReadOnlyList<DeletedPlace> Places =>
    [
        .. _plan.Files.Select(f => new DeletedPlace(GameLayout.RelativeTo(Folder, f), null)),
        .. _plan.EmptyFolders.Select(f => new DeletedPlace(Place(f), Tr("the folder, which is left empty"))),
    ];

    /// <summary>O recado que chegou com a janela aberta: a faixa do alto da tela fica apagada atrás dela.</summary>
    [ObservableProperty]
    public partial Notice? Notice { get; set; }

    [ObservableProperty]
    public partial Notice? GameNotice { get; set; }

    private bool CanConfirm => !NeedsChoice;

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private Task ConfirmAsync() => confirm();

    [RelayCommand]
    private Task ChooseBackupAsync() => chooseBackup();

    [RelayCommand]
    private Task ClearBackupAsync() => clearBackup();

    [RelayCommand]
    private void Cancel() => close();

    /// <summary>A pasta de que os arquivos saem.</summary>
    private string Folder => InstallPlan.FolderOf(_plan.Files);

    /// <summary>Dentro de Paks, o caminho a partir dela, que é como o usuário conhece ~mods.</summary>
    private string Place(string path) => GameLayout.RelativeTo(GameLayout.IsBelow(game.Paks, path) ? game.Paks : game.Root, path);
}

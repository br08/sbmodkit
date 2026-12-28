using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SbModKit.Core;
using SbModKit.Install;
using SbModKit.Workspace;

namespace SbModKit.App.ViewModels;

/// <summary>
/// O plano de apagar um mod. Nada sai da pasta do jogo até o usuário confirmar (§4.2, regra 1) e, se o mod se perderia, até
/// ele guardar uma cópia ou aceitar a perda. Escolher onde guardar abre a janela de novo, com outro plano.
/// </summary>
/// <param name="game">A pasta do jogo, para encurtar os caminhos.</param>
/// <param name="chooseBackup">Pede uma pasta ao usuário e refaz o plano guardando lá uma cópia.</param>
/// <param name="clearBackup">Refaz o plano sem guardar a cópia.</param>
public sealed partial class DeleteViewModel(DeletePreview preview, GameLayout game, Func<Task> confirm, Func<Task> chooseBackup, Func<Task> clearBackup, Action close) : ObservableObject
{
    private readonly DeletePlan _plan = preview.Plan;

    public string Title => $"Apagar o {_plan.Label}";

    /// <summary>"Os 3 arquivos dele saem de ~mods/Golpes. Isso não pode ser desfeito…"</summary>
    public string Text => $"{(_plan.Files.Count() == 1 ? "O arquivo dele sai" : $"Os {_plan.Files.Count()} arquivos dele saem")} de {Place(InstallPlan.FolderOf(_plan.Files))}. "
        + "Isso não pode ser desfeito" + (preview.Mod is { Enabled: true, CanToggle: true } ? ": para só tirar o mod do jogo, desligue-o." : ".");

    /// <summary>O que muda em outros mods, nos perfis e no que podia ser desfeito.</summary>
    public IReadOnlyList<string> Notes => preview.Notes;

    /// <summary>Onde o mod continua depois de apagado; nulo se não fica nenhuma cópia.</summary>
    public string? CopyText => _plan switch
    {
        { BackupDirectory: { } backup } => $"Antes de o mod sair, uma cópia dele vai para {backup}.",
        { Copy: { } copy } when GameLayout.IsArchive(copy) => $"O mod continua em {copy}, e dá para instalá-lo de novo na tela Downloads.",
        { Copy: { } copy } => $"O pacote continua em {copy}, e dá para instalá-lo de novo na tela Pacotes.",
        _ => null,
    };

    public bool HasBackup => _plan.BackupDirectory is not null;

    /// <summary>Não se achou outra cópia, e o usuário não pediu uma.</summary>
    public bool WarnsLoss => _plan.IsLost;

    /// <summary>O usuário aceitou que o mod se perca. Sem isto, ou sem uma cópia, não dá para confirmar.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NeedsChoice))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    public partial bool AcceptsLoss { get; set; }

    /// <summary>Falta dizer o que fazer com o mod que se perderia.</summary>
    public bool NeedsChoice => WarnsLoss && !AcceptsLoss;

    public string FilesHeader => _plan.EmptyFolders.Count == 0 ? $"Ver cada arquivo ({_plan.Files.Count()})" : $"Ver cada arquivo ({_plan.Files.Count()}) e cada pasta que fica vazia ({_plan.EmptyFolders.Count})";

    public string FilesText => string.Join('\n', _plan.Files.Select(f => $"apaga {Place(f)}").Concat(_plan.EmptyFolders.Select(f => $"tira a pasta vazia {Place(f)}")));

    /// <summary>O recado que chegou com a janela aberta: a faixa do alto da tela fica apagada atrás dela.</summary>
    [ObservableProperty]
    public partial Notice? Notice { get; set; }

    private bool CanConfirm => !NeedsChoice;

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private Task ConfirmAsync() => confirm();

    [RelayCommand]
    private Task ChooseBackupAsync() => chooseBackup();

    [RelayCommand]
    private Task ClearBackupAsync() => clearBackup();

    [RelayCommand]
    private void Cancel() => close();

    /// <summary>Dentro de Paks, o caminho a partir dela, que é como o usuário conhece ~mods.</summary>
    private string Place(string path) => GameLayout.RelativeTo(GameLayout.IsBelow(game.Paks, path) ? game.Paks : game.Root, path);
}

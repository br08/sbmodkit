using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SbModKit.App.Services;
using SbModKit.Workspace;

namespace SbModKit.App.ViewModels;

/// <summary>A troca do nome com que um mod, ou um pacote gerado, aparece no programa. Os arquivos dele não mudam.</summary>
/// <param name="file">O nome dos arquivos dele, sem extensão.</param>
/// <param name="current">O nome com que ele aparece agora.</param>
/// <param name="given">O nome que o usuário deu; nulo se ele não deu nenhum.</param>
/// <param name="page">O nome na página do Nexus; nulo se ela não é conhecida.</param>
public sealed partial class RenameViewModel(IShell shell, string file, string current, string? given, string? page = null) : ObservableObject
{
    public static int MaxLength => GivenNameStore.MaxLength;

    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string NewName { get; set; } = "";

    public string Hint => $"Muda só o nome que aparece no programa. O arquivo continua {file}: é o nome dele que decide qual mod vale no jogo.";

    /// <summary>Há um nome dado antes, e dá para voltar ao que o mod teria sem ele.</summary>
    public bool CanRestore => given is not null;

    public string RestoreText => page is null ? "Usar o nome do arquivo" : "Usar o nome do Nexus";

    public string RestoreTip => $"Voltar a chamá-lo de {page ?? file}";

    private bool CanSave => !string.IsNullOrWhiteSpace(NewName);

    [RelayCommand]
    private void Start()
    {
        NewName = current;
        IsOpen = true;
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (NewName.Trim() == current || await shell.RenameAsync(file, NewName)) IsOpen = false;
    }

    [RelayCommand]
    private async Task RestoreAsync()
    {
        if (await shell.RenameAsync(file, null)) IsOpen = false;
    }

    [RelayCommand]
    private void GoBack() => IsOpen = false;
}

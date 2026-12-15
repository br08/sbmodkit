using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SbModKit.App.Services;

namespace SbModKit.App.ViewModels;

/// <summary>Uma das telas do menu lateral.</summary>
public abstract partial class PageViewModel(IShell shell, IModKit kit) : ObservableObject
{
    /// <summary>A última leitura, ou a que está em andamento; nula se o conteúdo não vale mais.</summary>
    private Task<bool>? _load;

    protected IShell Shell { get; } = shell;

    protected IModKit Kit { get; } = kit;

    public abstract string Title { get; }

    /// <summary>É a tela que está aparecendo.</summary>
    [ObservableProperty]
    public partial bool IsCurrent { get; set; }

    /// <summary>Chamado quando a tela aparece; só carrega de novo se algo mudou desde a última vez.</summary>
    public async Task ShowAsync()
    {
        var load = _load ??= LoadAsync(refresh: false);
        // Se não deu certo, tenta de novo na próxima vez em que a tela aparecer.
        if (!await load && _load == load) _load = null;
    }

    /// <summary>O conteúdo não vale mais e será lido de novo quando a tela aparecer.</summary>
    public void Invalidate() => _load = null;

    [RelayCommand]
    private Task ReloadAsync()
    {
        _load = LoadAsync(refresh: true);
        return ShowAsync();
    }

    /// <param name="refresh">Lê de novo a pasta do jogo.</param>
    /// <returns>Verdadeiro se conseguiu.</returns>
    protected abstract Task<bool> LoadAsync(bool refresh);
}

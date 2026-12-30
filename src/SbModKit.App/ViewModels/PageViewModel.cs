using Avalonia.Data.Converters;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SbModKit.App.Services;
using SbModKit.Workspace;

namespace SbModKit.App.ViewModels;

/// <summary>Uma das telas, cada uma numa aba do topo da janela.</summary>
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

    /// <summary>O que, nesta tela, pede a atenção do usuário, mesmo que ela não esteja aberta; nulo se nada. A aba ganha um ponto laranja.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FullTitle))]
    public partial string? Attention { get; set; }

    /// <summary>O nome da aba para o leitor de tela, que não vê o ponto.</summary>
    public string FullTitle => Attention is null ? Title : $"{Title}: {Attention}";

    /// <summary>As teclas que valem nesta tela, como ela está agora, na ordem do rodapé.</summary>
    public virtual IReadOnlyList<Shortcut> Shortcuts => [new("F5", Tr("Read again"), ReloadCommand)];

    /// <summary>As que o rodapé mostra, a partir de <see cref="Shortcuts"/>.</summary>
    public static readonly IValueConverter InFooter = new FuncValueConverter<IReadOnlyList<Shortcut>?, IReadOnlyList<Shortcut>>(keys => [.. (keys ?? []).Where(k => !k.IsShownInPlace)]);

    /// <summary>Chamado quando a tela aparece; só carrega de novo se algo mudou desde a última vez.</summary>
    public async Task ShowAsync()
    {
        var load = _load ??= ReadAsync(refresh: false);
        // Se não deu certo, tenta de novo na próxima vez em que a tela aparecer.
        if (!await load && _load == load) _load = null;
    }

    /// <summary>O conteúdo não vale mais e será lido de novo quando a tela aparecer.</summary>
    public void Invalidate() => _load = null;

    [RelayCommand]
    private Task ReloadAsync()
    {
        _load = ReadAsync(refresh: true);
        return ShowAsync();
    }

    /// <summary>Lê a tela e, junto com ela, o que o topo da janela diz.</summary>
    private async Task<bool> ReadAsync(bool refresh)
    {
        var isRead = await LoadAsync(refresh);
        await Shell.PageReadAsync(isRead, refresh, LastRead);
        return isRead;
    }

    /// <summary>Os perfis, como a última leitura desta tela os viu; nulo numa tela que não os lê.</summary>
    protected virtual ProfileOverview? LastRead => null;

    /// <param name="refresh">Lê de novo a pasta do jogo.</param>
    /// <returns>Verdadeiro se conseguiu.</returns>
    protected abstract Task<bool> LoadAsync(bool refresh);
}

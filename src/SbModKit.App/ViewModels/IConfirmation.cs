using System.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace SbModKit.App.ViewModels;

/// <summary>O que toda confirmação de uma mudança na pasta do jogo tem. A moldura (<c>ConfirmationFrame</c>) o mostra; o resto é de cada uma.</summary>
public interface IConfirmation : INotifyPropertyChanged
{
    string Title { get; }

    string Subtitle => Tr("Nothing changes in the game folder until you confirm.");

    /// <summary>O recado que chegou com a janela aberta, como o de uma pasta recusada: a tela de trás fica coberta, e ali ele não seria visto.</summary>
    Notice? Notice { get; }

    /// <summary>O jogo está aberto, e confirmar não mudaria nada; nulo com ele fechado. Separado do <see cref="Notice"/>: um não tira o outro da tela.</summary>
    Notice? GameNotice { get; set; }

    /// <summary>O que mais confirmar faz, em cima do botão; nulo se nada.</summary>
    string? Remark => null;

    /// <summary>A escolha que falta para o botão valer; nula se nenhuma.</summary>
    string? MissingChoice => null;

    /// <summary>"Segure para…"</summary>
    string HoldText { get; }

    /// <summary>A mudança não pode ser desfeita: o botão é vermelho.</summary>
    bool IsFinal => false;

    IAsyncRelayCommand ConfirmCommand { get; }

    IRelayCommand CancelCommand { get; }
}

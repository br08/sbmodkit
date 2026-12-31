using Avalonia;
using Avalonia.Controls;

namespace SbModKit.App.Views;

/// <summary>
/// A janela inteira de uma confirmação: o título, o que há para escolher e ler, à esquerda, e, à direita, o resumo e o cartão com o
/// botão de segurar. O desenho está no <c>Styles.axaml</c>, e o conteúdo da esquerda é o do controle.
/// </summary>
public sealed class ConfirmationFrame : ContentControl
{
    public static readonly StyledProperty<object?> SideProperty = AvaloniaProperty.Register<ConfirmationFrame, object?>(nameof(Side));

    /// <summary>O resumo, à direita, em cima do cartão.</summary>
    public object? Side
    {
        get => GetValue(SideProperty);
        set => SetValue(SideProperty, value);
    }
}

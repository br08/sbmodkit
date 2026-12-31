using System.Windows.Input;

namespace SbModKit.App.ViewModels;

/// <summary>Uma tecla que vale numa tela. O rodapé a mostra num botão, que faz o mesmo com um clique.</summary>
/// <param name="Key">O nome dela no Avalonia, como <c>F5</c> ou <c>Escape</c>.</param>
/// <param name="Text">O que ela faz.</param>
public sealed record Shortcut(string Key, string Text, ICommand Command)
{
    /// <summary>O que o comando recebe, numa tecla como o 2, que escolhe a segunda opção.</summary>
    public object? Parameter { get; init; }

    /// <summary>Ela já está escrita ao lado do que faz, e o rodapé não a repete.</summary>
    public bool IsShownInPlace { get; init; }

    /// <summary>O que está escrito na tecla.</summary>
    public string Label => Key == "Escape" ? "Esc" : Key;
}

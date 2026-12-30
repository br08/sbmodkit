using System.Globalization;
using Avalonia.Data.Converters;

namespace SbModKit.App.Views;

/// <summary>
/// O valor de uma mudança que é um número tem letra própria: na árvore de um mod, o de antes e o novo, e nas opções de um
/// conflito. Uma contagem no meio de uma frase e o que se digita num campo ficam na letra do texto.
/// </summary>
public static class Numbers
{
    public static readonly IValueConverter IsNumber = new FuncValueConverter<string?, bool>(Reads);

    /// <summary>O que não é número, como uma lista, e pode ser comprido.</summary>
    public static readonly IValueConverter IsWords = new FuncValueConverter<string?, bool>(value => !string.IsNullOrEmpty(value) && !Reads(value));

    private static bool Reads(string? value) => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _);
}

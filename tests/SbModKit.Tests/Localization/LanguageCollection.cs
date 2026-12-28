using System.Runtime.CompilerServices;

namespace SbModKit.Tests.Localization;

/// <summary>
/// Os testes que trocam o idioma, que é um só para o programa inteiro. Por isso eles rodam sozinhos, depois dos outros.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class LanguageCollection
{
    public const string Name = "Idioma";

    /// <summary>O inglês e os idiomas de <c>translations/</c>, como eles vão com o programa.</summary>
    public static Languages All { get; } = Languages.Load();

    /// <summary>
    /// Os outros testes rodam em português, e é isso que confere a tradução: cada texto que eles esperam só aparece se ela for
    /// igual ao que o programa dizia antes de falar inglês.
    /// </summary>
    [ModuleInitializer]
    internal static void SpeakPortuguese() => Language.Current = All.Find("pt-BR") ?? throw new InvalidOperationException("Falta translations/pt-BR.json junto dos testes.");

    /// <summary>Troca o idioma até o fim do teste.</summary>
    public static IDisposable Use(Language language)
    {
        var before = Language.Current;
        Language.Current = language;
        return new Restore(before);
    }

    private sealed class Restore(Language language) : IDisposable
    {
        public void Dispose() => Language.Current = language;
    }
}

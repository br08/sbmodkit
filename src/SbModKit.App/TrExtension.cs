namespace SbModKit.App;

/// <summary>
/// Um texto de um layout no idioma em uso: <c>{l:Tr 'Open the folder'}</c>, com o texto em inglês, como em
/// <see cref="Texts.Tr(string)"/>. Ele é lido quando o layout é criado: por isso trocar de idioma recria as telas.
/// </summary>
public sealed class TrExtension(string text)
{
    public string ProvideValue() => Language.Current.Translate(text);
}

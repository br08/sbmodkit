namespace SbModKit.Core.Domain;

/// <summary>
/// Os nomes de classe que não são da Unreal, usados quando só se conhece o caminho do arquivo. Nos dados eles ficam em
/// inglês, sem mudar com o idioma, e é aqui que viram o que o usuário lê.
/// </summary>
public static class AssetClassText
{
    public const string VisualEffect = "VisualEffect";
    public const string MeshOrTexture = "MeshOrTexture";
    public const string Settings = "Config (ini)";

    /// <summary>"DataTable", "Efeito visual", "Arquivo .txt".</summary>
    /// <param name="assetClass">A classe da Unreal, uma das daqui ou, num arquivo solto, a extensão dele.</param>
    public static string Of(string assetClass) => assetClass switch
    {
        VisualEffect => Tr("Visual effect"),
        MeshOrTexture => Tr("Mesh or texture"),
        ['.', ..] => Tr($"{assetClass} file"),
        _ => assetClass,
    };

    /// <summary>O mesmo, e "Efeito visual (pelo nome)" se a classe é só um palpite.</summary>
    public static string Of(string assetClass, bool isGuess) => isGuess ? Tr($"{Of(assetClass)} (by the name)") : Of(assetClass);
}

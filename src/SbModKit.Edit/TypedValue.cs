using System.Globalization;
using SbModKit.Core.Json;
using SbModKit.Core.Values;
using SbModKit.Toolchain;
using UAssetAPI;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.UnrealTypes;

namespace SbModKit.Edit;

/// <summary>Interpreta um valor digitado pelo usuário. O tipo é o do valor que já está lá; não há como trocá-lo.</summary>
internal static class TypedValue
{
    /// <param name="current">Valor atual, lido de um asset.</param>
    /// <exception cref="EditException">O texto não serve para este tipo.</exception>
    public static ValueNode Parse(ValueNode current, string text) => current.Source switch
    {
        JsonValue json => ParseJson(json, text).ToValueNode(),
        PropertyData property => ParseProperty(property, current, text),
        _ => throw new EditException("Não há valor aqui para servir de modelo: a coluna está ausente no asset."),
    };

    private static JsonValue ParseJson(JsonValue current, string text) => current switch
    {
        JsonScalar { Kind: JsonScalarKind.String } => JsonScalar.FromString(text),
        JsonScalar { Kind: JsonScalarKind.Number } => JsonScalar.FromNumber(Decimal(text).ToString("R", CultureInfo.InvariantCulture)),
        JsonScalar { Kind: JsonScalarKind.Bool } => JsonScalar.FromBool(Bool(text)),
        JsonScalar => throw new EditException("O valor atual é nulo, então não dá para saber o tipo do novo. Mude o elemento que o contém."),
        _ => ParseJsonText(text).Root,
    };

    private static JsonText ParseJsonText(string text) =>
        JsonText.TryParse(text, out var error) ?? throw new EditException($"\"{text}\" não é um JSON válido: {error ?? "precisa começar com [ ou {"}.");

    private static ValueNode ParseProperty(PropertyData current, ValueNode node, string text)
    {
        var asset = (UAsset)current.Name.Asset;
        var value = new PropertyCopier(asset).Copy(current);
        switch (value)
        {
            case StrPropertyData p:
                // Um texto comum pode começar com "["; numa célula de JSON, isso é um JSON com erro.
                if (node is JsonCellNode or ScalarNode { IsEmptyString: true } && JsonText.LooksLikeJson(text)) ParseJsonText(text);
                p.Value = text.Length == 0 ? null : new FString(text);
                break;
            case NamePropertyData p:
                p.Value = text is "" or "None" ? null : FName.FromString(asset, text);
                break;
            case EnumPropertyData p:
                p.Value = FName.DefineDummy(asset, EnumName(asset, p, text));
                break;
            case BoolPropertyData p:
                p.Value = Bool(text);
                break;
            case FloatPropertyData p:
                p.Value = (float)Decimal(text);
                break;
            case IntPropertyData p:
                p.Value = (int)Integer(text, int.MinValue, int.MaxValue);
                break;
            case UInt32PropertyData p:
                p.Value = (uint)Integer(text, uint.MinValue, uint.MaxValue);
                break;
            default:
                throw new EditException($"Não sei interpretar um valor digitado para este campo ({value.PropertyType.Value}).");
        }
        // O UAssetAPI só usa a marca quando o conteúdo é mesmo zero.
        value.IsZero = true;
        return AssetTreeReader.ReadProperty(value);
    }

    private static string EnumName(UAsset asset, EnumPropertyData property, string text)
    {
        var type = property.EnumType?.Value.Value;
        if (type is null || !asset.Mappings.EnumMap.TryGetValue(type, out var known)) throw new EditException("Não sei quais valores este campo aceita.");
        if (known.Values.Values.FirstOrDefault(v => v.Equals(text, StringComparison.OrdinalIgnoreCase)) is { } exact) return exact;
        var similar = known.Values.Values.Where(v => text.Length > 2 && v.Contains(text, StringComparison.OrdinalIgnoreCase)).ToList();
        var shown = similar.Count > 0 ? similar : [.. known.Values.Values];
        throw new EditException($"{type} não tem o valor \"{text}\". {(similar.Count > 0 ? "Parecidos" : "Aceitos")}: {string.Join(", ", shown.Take(12))}{(shown.Count > 12 ? $" e mais {shown.Count - 12}" : "")}.");
    }

    private static bool Bool(string text) => text.Trim().ToLowerInvariant() switch
    {
        "true" or "sim" => true,
        "false" or "não" or "nao" => false,
        _ => throw new EditException($"\"{text}\" não é sim nem não (True ou False)."),
    };

    /// <summary>Aceita vírgula decimal, que é como se escreve em português.</summary>
    private static double Decimal(string text) =>
        double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number)
            ? number
            : throw new EditException($"\"{text}\" não é um número.");

    private static long Integer(string text, long min, long max) =>
        long.TryParse(text.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) && number >= min && number <= max
            ? number
            : throw new EditException($"\"{text}\" não é um número inteiro entre {min} e {max}.");
}

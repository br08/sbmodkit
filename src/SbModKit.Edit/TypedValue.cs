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
        _ => throw new EditException(Tr("There's no value here to use as a model: the column is missing from the asset.")),
    };

    private static JsonValue ParseJson(JsonValue current, string text) => current switch
    {
        JsonScalar { Kind: JsonScalarKind.String } => JsonScalar.FromString(text),
        JsonScalar { Kind: JsonScalarKind.Number } => JsonScalar.FromNumber(Decimal(text).ToString("R", CultureInfo.InvariantCulture)),
        JsonScalar { Kind: JsonScalarKind.Bool } => JsonScalar.FromBool(Bool(text)),
        JsonScalar => throw new EditException(Tr("The current value is null, so there's no way to know the type of the new one. Change the element that contains it.")),
        _ => ParseJsonText(text).Root,
    };

    private static JsonText ParseJsonText(string text) =>
        JsonText.TryParse(text, out var error) ?? throw new EditException(Tr($"\"{text}\" isn't valid JSON: {error ?? Message.Of("it has to start with [ or {")}."));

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
                throw new EditException(Tr($"Couldn't interpret the value typed for this field ({value.PropertyType.Value})."));
        }
        // O UAssetAPI só usa a marca quando o conteúdo é mesmo zero.
        value.IsZero = true;
        return AssetTreeReader.ReadProperty(value);
    }

    private static string EnumName(UAsset asset, EnumPropertyData property, string text)
    {
        var type = property.EnumType?.Value.Value;
        if (type is null || !asset.Mappings.EnumMap.TryGetValue(type, out var known)) throw new EditException(Tr("Couldn't find out which values this field accepts."));
        if (known.Values.Values.FirstOrDefault(v => v.Equals(text, StringComparison.OrdinalIgnoreCase)) is { } exact) return exact;
        var similar = known.Values.Values.Where(v => text.Length > 2 && v.Contains(text, StringComparison.OrdinalIgnoreCase)).ToList();
        var shown = similar.Count > 0 ? similar : [.. known.Values.Values];
        var names = string.Join(", ", shown.Take(12));
        if (shown.Count > 12) names = Tr($"{names} and {shown.Count - 12} more");
        throw new EditException(similar.Count > 0
            ? Tr($"{type} doesn't have the value \"{text}\". Similar ones: {names}.")
            : Tr($"{type} doesn't have the value \"{text}\". Accepted ones: {names}."));
    }

    /// <summary>Aceita as palavras dos dois idiomas em qualquer um deles.</summary>
    private static bool Bool(string text) => text.Trim().ToLowerInvariant() switch
    {
        "true" or "yes" or "sim" => true,
        "false" or "no" or "não" or "nao" => false,
        _ => throw new EditException(Tr($"\"{text}\" is neither yes nor no (True or False).")),
    };

    /// <summary>Aceita vírgula decimal, que é como se escreve em português.</summary>
    private static double Decimal(string text) =>
        double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number)
            ? number
            : throw new EditException(Tr($"\"{text}\" isn't a number."));

    private static long Integer(string text, long min, long max) =>
        long.TryParse(text.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) && number >= min && number <= max
            ? number
            : throw new EditException(Tr($"\"{text}\" isn't a whole number between {min} and {max}."));
}

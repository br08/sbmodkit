using SbModKit.Core.Domain;
using SbModKit.Core.Values;

namespace SbModKit.Knowledge.Grouping;

/// <summary>
/// O que mudou num texto, sem as partes iguais: "Stand" → "StandNoTimeScale" é acrescentar
/// "NoTimeScale". Serve para reconhecer a mesma troca feita em textos diferentes.
/// </summary>
internal sealed record TextEdit(string Before, string After)
{
    /// <summary>Com menos letras em comum que isto, os dois textos não têm relação.</summary>
    private const int MinCommon = 4;

    /// <summary>Nulo se a mudança não é de texto ou se os textos não se parecem.</summary>
    public static TextEdit? Of(Change change)
    {
        if (change is not { Kind: ChangeKind.Modified, Vanilla: ScalarNode { Text: var before } a, Value: ScalarNode { Text: var after } b }) return null;
        if (a.Type is not (ScalarType.Str or ScalarType.Name) || b.Type != a.Type) return null;
        var start = before.Zip(after).TakeWhile(p => p.First == p.Second).Count();
        var end = before.Skip(start).Reverse().Zip(after.Skip(start).Reverse()).TakeWhile(p => p.First == p.Second).Count();
        return start + end < MinCommon ? null : new TextEdit(before[start..^end], after[start..^end]);
    }

    /// <summary>A troca em palavras.</summary>
    /// <param name="count">Em quantos textos ela foi feita.</param>
    public string Describe(int count) => (Before, After) switch
    {
        ("", _) => Plural(count, "adds \"{1}\" to {0} text", "adds \"{1}\" to {0} texts", After),
        (_, "") => Plural(count, "removes \"{1}\" from {0} text", "removes \"{1}\" from {0} texts", Before),
        _ => Plural(count, "replaces \"{1}\" with \"{2}\" in {0} text", "replaces \"{1}\" with \"{2}\" in {0} texts", Before, After),
    };
}

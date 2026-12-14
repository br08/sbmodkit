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

    /// <summary>A troca em palavras; completa-se com a quantidade de textos.</summary>
    public string Describe(string count) => (Before, After) switch
    {
        ("", _) => $"acrescenta \"{After}\" a {count}",
        (_, "") => $"tira \"{Before}\" de {count}",
        _ => $"troca \"{Before}\" por \"{After}\" em {count}",
    };
}

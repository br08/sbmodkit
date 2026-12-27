using System.Text.RegularExpressions;

namespace SbModKit.Core.Domain;

/// <summary>A pasta de um mod em <c>~mods</c>: ela tem o nome com que ele aparece no programa.</summary>
public static partial class ModFolder
{
    /// <summary>O que o Windows não aceita num nome de arquivo ou de pasta.</summary>
    private const string Invalid = "<>:\"/\\|?*";

    /// <summary>Estes nomes são de dispositivos: o Windows não cria uma pasta com um deles, nem com um ponto e mais texto depois.</summary>
    private static readonly string[] Reserved = ["CON", "PRN", "AUX", "NUL", .. Enumerable.Range(1, 9).SelectMany(n => new[] { $"COM{n}", $"LPT{n}" })];

    /// <summary>
    /// A pasta de um mod com este nome. O Windows não aceita alguns caracteres, e tira os pontos e os espaços do fim.
    /// </summary>
    public static string NameFor(string name)
    {
        var folder = string.Concat(name.Select(c => char.IsControl(c) || Invalid.Contains(c) ? '_' : c)).Trim().TrimEnd('.', ' ');
        if (folder.Length == 0) return "Mod";
        return Reserved.Contains(folder.Split('.')[0].Trim(), StringComparer.OrdinalIgnoreCase) ? "_" + folder : folder;
    }

    /// <summary>O nome da n-ésima pasta com o mesmo nome: a primeira o tem inteiro, e as outras, um número no fim.</summary>
    public static string Numbered(string folder, int n) => n == 1 ? folder : $"{folder} ({n})";

    /// <summary>A primeira pasta do caminho já é a de um mod com este nome, ainda que com um número no fim.</summary>
    /// <param name="path">Um arquivo do mod ou o ID dele, a partir de <c>~mods</c>, com <c>/</c>.</param>
    public static bool Is(string path, string name)
    {
        if (TopOf(path) is not { } top) return false;
        var folder = NameFor(name);
        return top.StartsWith(folder, StringComparison.OrdinalIgnoreCase) && (top.Length == folder.Length || Number().IsMatch(top[folder.Length..]));
    }

    /// <summary>A primeira pasta do caminho; nula se o arquivo está solto em <c>~mods</c>.</summary>
    public static string? TopOf(string path) => path.IndexOf('/') is > 0 and var end ? path[..end] : null;

    [GeneratedRegex(@"^ \(\d+\)$")]
    private static partial Regex Number();
}

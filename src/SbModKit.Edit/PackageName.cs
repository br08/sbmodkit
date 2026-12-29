namespace SbModKit.Edit;

public static class PackageName
{
    /// <summary>O jogo só dá prioridade sobre os próprios arquivos a pacotes com este final (§2.1).</summary>
    public const string Suffix = "_P";

    /// <summary>
    /// Nome padrão do pacote de um merge. De cada arquivo, o jogo usa a versão do mod que vem primeiro em ordem alfabética
    /// (teste 1 do roteiro). Com algarismos no começo, o pacote vem antes dos outros mods e vale nos arquivos que eles
    /// também trazem.
    /// </summary>
    public const string DefaultMerge = "00_Merged_P";

    /// <summary><c>Mod_P</c> → <c>Mod_edited_P</c>.</summary>
    public static string ForEdit(string mod) => (mod.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase) ? mod[..^Suffix.Length] : mod) + "_edited" + Suffix;

    /// <summary>Acrescenta o final que falta e recusa o que não serve para nome de arquivo no Windows.</summary>
    public static string Normalize(string name)
    {
        name = name.Trim();
        if (name.Length == 0 || name.IndexOfAny([.. "<>:\"/\\|?*", .. Enumerable.Range(0, 32).Select(c => (char)c)]) >= 0)
        {
            throw new EditException(Tr($"\"{name}\" can't be a package name: use only the name, without a folder or the characters < > : \" / \\ | ? *."));
        }
        if (name.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase)) name = name[..^Suffix.Length];
        return name + Suffix;
    }

    /// <summary>
    /// O nome como o usuário o digitou, sem o final que <see cref="Normalize"/> acrescenta aos arquivos: é com ele que o
    /// pacote aparece no programa. Nulo se ele já digitou o final, e o nome do arquivo é o que ele quis.
    /// </summary>
    public static string? TitleOf(string name) => name.Trim() is { Length: > 0 } typed && !typed.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase) ? typed : null;
}

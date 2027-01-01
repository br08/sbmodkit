namespace SbModKit.Core;

/// <summary>Caminhos da instalação do jogo (§2.3). Só calcula caminhos; não lê nem escreve nada.</summary>
public sealed record GameLayout(string Root)
{
    public string Paks => Path.Combine(Root, "SB", "Content", "Paks");

    public string GlobalUtoc => Path.Combine(Paks, "global.utoc");

    public string Mods => Path.Combine(Paks, "~mods");

    /// <summary>
    /// Acrescentado ao nome dos arquivos de um mod desativado. A Unreal procura arquivos <c>.pak</c> em todas
    /// as subpastas de <c>Paks</c>, então mudar de pasta não basta para o jogo deixar de vê-los.
    /// </summary>
    public const string DisabledSuffix = ".disabled";

    /// <summary>O nome que um arquivo de mod tem, ou teria, com o mod ligado.</summary>
    public static string ActiveName(string path) => IsDisabledName(path) ? path[..^DisabledSuffix.Length] : path;

    public static bool IsDisabledName(string path) => path.EndsWith(DisabledSuffix, StringComparison.OrdinalIgnoreCase);

    /// <summary>Arquivo compactado. O jogo não lê o que está dentro, e quem joga costuma desativar mods assim.</summary>
    public static bool IsArchive(string path) => Path.GetExtension(path).ToLowerInvariant() is ".zip" or ".7z" or ".rar";

    /// <summary>Para onde vão os mods desativados, com <see cref="DisabledSuffix"/> no nome.</summary>
    public string DisabledMods => Path.Combine(Paks, "~mods_disabled");

    public string LogicMods => Path.Combine(Paks, "LogicMods");

    public string Binaries => Path.Combine(Root, "SB", "Binaries", "Win64");

    public string Executable => Path.Combine(Binaries, ExecutableName);

    /// <summary>O programa que fica aberto enquanto se joga. O <c>SB.exe</c> da pasta do jogo só o inicia.</summary>
    public const string ExecutableName = "SB-Win64-Shipping.exe";

    /// <summary>O que inicia o jogo, na pasta dele: é o que a loja abre.</summary>
    public string Starter => Path.Combine(Root, "SB.exe");

    public string Ue4ssMods => Path.Combine(Binaries, "ue4ss", "Mods");

    public string CpsPlugins => Path.Combine(Binaries, "CPS", "Plugins");

    public bool IsInstalled => File.Exists(GlobalUtoc);

    /// <summary>Verdadeiro se o caminho é a pasta do jogo ou está dentro dela.</summary>
    public bool Contains(string path) => IsIn(Root, path);

    /// <summary>Verdadeiro se o caminho é a pasta dada ou está dentro dela.</summary>
    public static bool IsIn(string folder, string path)
    {
        if (TextBelow(folder, path) is not null) return true;
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        // O disco do Windows não diferencia maiúsculas, nem quando é visto pelo WSL.
        return full.Equals(root, StringComparison.OrdinalIgnoreCase)
            || full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Verdadeiro se o caminho está dentro da pasta, e não é ela.</summary>
    public static bool IsBelow(string folder, string path) => TextBelow(folder, path) is not null || (IsIn(folder, path) && !IsIn(path, folder));

    /// <summary>O caminho a partir da pasta, como o <see cref="Path.GetRelativePath"/>, sem ir ao disco no caso comum.</summary>
    public static string RelativeTo(string folder, string path) => TextBelow(folder, path) ?? Path.GetRelativePath(folder, path);

    /// <summary>
    /// O resto do caminho, se ele começa pela pasta letra por letra e não volta atrás com <c>..</c>: aí está dentro dela com
    /// certeza. No Windows, normalizar um caminho com <c>~</c>, como o de <c>~mods</c>, vai ao disco, porque ele pode ser um
    /// nome curto; com centenas de arquivos, isso soma segundos. Nulo se só a normalização pode responder, como num nome que
    /// termina em ponto ou espaço: o Windows os tira, e <c>".. "</c> pode virar <c>..</c>.
    /// </summary>
    private static string? TextBelow(string folder, string path)
    {
        var root = Path.TrimEndingDirectorySeparator(folder);
        if (!Path.IsPathFullyQualified(root) || path.Length <= root.Length + 1 || path[root.Length] != Path.DirectorySeparatorChar || !path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return null;
        var rest = path[(root.Length + 1)..];
        return rest.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).All(p => p.Length > 0 && p[^1] is not ('.' or ' ')) ? rest : null;
    }

    /// <summary>
    /// Trava da regra 1 da §4.2: geração de pacotes, cache e relatórios nunca escrevem na pasta do
    /// jogo. Só o instalador escreve lá, depois de confirmação.
    /// </summary>
    public void EnsureOutside(string path)
    {
        if (Contains(path))
        {
            throw new InvalidOperationException(Tr($"\"{path}\" is inside the game folder. Choose another output folder; to install a package, use the install command."));
        }
    }
}

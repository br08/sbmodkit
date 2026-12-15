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

    public string Executable => Path.Combine(Binaries, "SB-Win64-Shipping.exe");

    public string Ue4ssMods => Path.Combine(Binaries, "ue4ss", "Mods");

    public string CpsPlugins => Path.Combine(Binaries, "CPS", "Plugins");

    public bool IsInstalled => File.Exists(GlobalUtoc);

    /// <summary>Verdadeiro se o caminho é a pasta do jogo ou está dentro dela.</summary>
    public bool Contains(string path) => IsIn(Root, path);

    /// <summary>Verdadeiro se o caminho é a pasta dada ou está dentro dela.</summary>
    public static bool IsIn(string folder, string path)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        // O disco do Windows não diferencia maiúsculas, nem quando é visto pelo WSL.
        return full.Equals(root, StringComparison.OrdinalIgnoreCase)
            || full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Trava da regra 1 da §4.2: geração de pacotes, cache e relatórios nunca escrevem na pasta do
    /// jogo. Só o instalador escreve lá, depois de confirmação.
    /// </summary>
    public void EnsureOutside(string path)
    {
        if (Contains(path))
        {
            throw new InvalidOperationException($"\"{path}\" fica dentro da pasta do jogo. Escolha outra pasta de saída; para instalar um pacote, use o comando install.");
        }
    }
}

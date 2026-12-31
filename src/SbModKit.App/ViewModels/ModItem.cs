using SbModKit.Core.Domain;

namespace SbModKit.App.ViewModels;

/// <summary>Um mod numa lista.</summary>
/// <param name="SharedFiles">Quantos arquivos dele outro mod ligado também traz.</param>
/// <param name="Losses">Em quais desses arquivos vale outro mod; nulo se nenhum outro mod ligado traz os mesmos.</param>
public sealed record ModItem(ModPackage Mod, int SharedFiles, IReadOnlyList<string> Warnings, ModLosses? Losses = null)
{
    public ModItem(ModPackage mod)
        : this(mod, 0, [])
    {
    }

    /// <summary>O nome que o usuário deu, o da página do Nexus ou, sem nenhum dos dois, o do arquivo.</summary>
    public string Name => Mod.Title;

    /// <summary>O nome do arquivo, embaixo do outro; nulo se o de cima já é ele.</summary>
    public string? FileName => Name == Mod.Name ? null : Mod.Name;

    /// <summary>O nome inteiro, que a lista corta se é longo, o da página, se o usuário deu outro, e a pasta em que ele está.</summary>
    public string Tip => string.Join('\n', new[] { FileName is null ? null : Name, Mod.PageName == Name ? null : Mod.PageName, Mod.Id }.OfType<string>());

    /// <summary>O trecho está no nome que aparece, no da página, no do arquivo ou no da pasta.</summary>
    public bool Matches(string query) => new[] { Mod.Id, Name, Mod.PageName }.Any(n => n?.Contains(query, StringComparison.OrdinalIgnoreCase) == true);

    /// <summary>Muda tabelas ou shows, então tem o que mostrar por dentro.</summary>
    public bool HasValues => Mod.Assets.Any(HasValuesIn);

    /// <summary>O arquivo é uma tabela ou um show, que se comparam por dentro.</summary>
    internal static bool HasValuesIn(ProvidedAsset asset) => IsTable(asset) || IsShow(asset);

    /// <summary>O desenho de um arquivo, pelo nome dele no <c>App.axaml</c>.</summary>
    internal static string IconOf(ProvidedAsset asset) => IsTable(asset) ? "TableIcon" : IsShow(asset) ? "ShowIcon" : "BoxIcon";

    public bool IsOff => !Mod.Enabled;

    /// <summary>Está na instalação, mas desligado. Um aberto de um arquivo baixado não é um deles.</summary>
    public bool IsTurnedOff => IsOff && Mod.EnabledSource != ModPackage.NotInstalled;

    /// <summary>Se ele está no jogo, para uma lista que mistura os ligados, os desligados e os abertos de um arquivo.</summary>
    public string State => IsTurnedOff ? Tr("off") : IsOff ? Tr("not installed") : Tr("on");

    /// <summary>Não está no jogo: o usuário o abriu de um arquivo, só para ver, editar ou juntar.</summary>
    public bool IsLoose => Mod.EnabledSource == ModPackage.NotInstalled;

    /// <summary>
    /// Há uma pasta com os arquivos dele. Um aberto de um arquivo baixado só tem o próprio arquivo e a cópia que o programa
    /// extrai para o cache, que não é para o usuário mexer.
    /// </summary>
    public bool HasFolder => Mod.EnabledSource != ModPackage.NotInstalled || Mod.Archive is null;

    /// <summary>É um pacote que o programa fez juntando outros mods.</summary>
    public bool IsMerge => Mod.GeneratedAs == PackageKind.Merge;

    /// <summary>De que mods ele foi feito; nulo se não é resultado de junção.</summary>
    public MergeDescription? Merge { get; init; }

    /// <summary>"Junção de A, B e C"; nulo se não é resultado de junção.</summary>
    public string? MergeText => Merge?.Text;

    /// <summary>O mesmo mod, com os que ele junta, se é resultado de junção.</summary>
    /// <param name="mods">Todos os mods da instalação.</param>
    public ModItem Among(IReadOnlyList<ModPackage> mods, ModNames names) => IsMerge && Mod.MadeFrom.Count > 0 ? this with { Merge = new MergeDescription(Mod, mods, names) } : this;

    public bool HasWarnings => Warnings.Count > 0;

    /// <summary>As teclas dos outros mods do UE4SS que estão ligados.</summary>
    public IReadOnlyList<(ScriptKey Key, ModPackage Mod)> OtherKeys { get; init; } = [];

    /// <summary>Dá para ligá-lo e desligá-lo pelo programa.</summary>
    public bool CanToggle => Mod.CanToggle;

    /// <summary>Dá para apagá-lo pelo programa.</summary>
    public bool CanDelete => Mod.CanDelete;

    /// <summary>Está em <c>~mods_disabled</c>, mas o jogo ainda o carrega: a chave já o mostra desligado, e falta desligá-lo de vez.</summary>
    public bool IsStillLoaded => Mod.CanToggle && Mod.IsStillLoaded;

    public string? Shared => SharedFiles == 0 ? null : Plural(SharedFiles, "{0} file in common", "{0} files in common");

    /// <summary>Em todos os arquivos dele vale outro mod ligado: hoje ele não muda nada no jogo.</summary>
    public bool HasNoEffect => Losses?.HasNoEffect == true;

    /// <summary>Em que arquivos dele vale outro mod, pela ordem medida no jogo; nulo se não há o que dizer.</summary>
    public string? Effect => Losses switch
    {
        null => null,
        { Lost: 0 } l => Plural(l.Unsure, "There's no way to know which mod wins for {0} file that another mod also has.", "There's no way to know which mod wins for {0} files that another mod also has."),
        var l when HasNoEffect => Plural(l.Lost, "Has no effect now: for its only file, the game uses {1}.", "Has no effect now: for all of its {0} files, the game uses {1}.", Winners(l)),
        var l => Tr($"For {l.Lost} of its {l.Files} files, the game uses {Winners(l)}.") + (l.Unsure > 0 ? " " + Tr($"For {l.Unsure} more, there's no way to know which one wins.") : ""),
    };

    public string Subtitle => string.Join(" · ", new[]
    {
        Kind,
        Mod.Assets.Count > 0 ? Plural(Mod.Assets.Count, "{0} file", "{0} files") : null,
        Mod.Archive?.PublishedAt is { } date ? Tr($"from {date:d}") : null,
        IsTurnedOff ? Tr($"off ({Mod.EnabledSource})") : IsOff ? Tr("not installed, only opened to view") : null,
    }.OfType<string>());

    /// <summary>O que o mod é, pelo que ele traz: "Tabelas", "Script (UE4SS)".</summary>
    public string Kind => Mod.Kind switch
    {
        ModKind.Zen or ModKind.LegacyPak when Mod.Assets.Any(IsTable) => Tr("Tables"),
        ModKind.Zen or ModKind.LegacyPak when Mod.Assets.Any(IsShow) => Tr("Skill shows"),
        ModKind.Zen or ModKind.LegacyPak => Tr("Appearance and other files"),
        ModKind.LogicMod => Tr("Blueprint (UE4SS)"),
        ModKind.Ue4ssLua => Tr("Script (UE4SS)"),
        ModKind.CpsPlugin => Tr("CPS plugin##start"),
        _ => Tr("Loader DLL"),
    };

    /// <summary>O desenho do <see cref="Kind"/> na lista, pelo nome dele no <c>App.axaml</c>.</summary>
    public string Icon => Mod.Kind switch
    {
        ModKind.Zen or ModKind.LegacyPak when Mod.Assets.Any(IsTable) => "TableIcon",
        ModKind.Zen or ModKind.LegacyPak when Mod.Assets.Any(IsShow) => "ShowIcon",
        ModKind.Zen or ModKind.LegacyPak => "LookIcon",
        ModKind.LogicMod => "NodeIcon",
        ModKind.Ue4ssLua => "ScriptIcon",
        ModKind.CpsPlugin => "PlugIcon",
        _ => "BoxIcon",
    };

    /// <summary>
    /// A linha embaixo do nome na lista: "desligado · 00_Merged_P", "winmm.dll · DLL carregadora". O que é um mod em pak, o desenho e a
    /// dica já dizem: por escrito, só quando não há outro nome para mostrar.
    /// </summary>
    public string Line => string.Join(" · ", new[] { IsTurnedOff ? Tr("off") : null, FileName, FileName is null || !Mod.IsMergeable ? Kind : null }.OfType<string>());

    /// <summary>
    /// Identifica o mod numa lista. Um ligado e uma cópia desativada dele têm o mesmo ID, e pode haver uma cópia em
    /// <c>~mods_disabled</c> e outra com <c>.disabled</c> no nome, dentro de <c>~mods</c>.
    /// </summary>
    internal static string KeyOf(ModPackage mod) => $"{mod.Id}|{mod.Enabled}|{mod.Folder}".ToUpperInvariant();

    private static string Winners(ModLosses losses) => losses.Winners.Count == 1 ? Tr($"{losses.Winners[0].Label}##the mod") : LoadOrder.NamesOf(losses.Winners);

    private static bool IsTable(ProvidedAsset asset) => asset.AssetClass == "DataTable";

    private static bool IsShow(ProvidedAsset asset) => asset.AssetClass.StartsWith("SB", StringComparison.Ordinal);
}

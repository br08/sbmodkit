namespace SbModKit.Core.Domain;

/// <summary>Como um mod de um download está na instalação.</summary>
public enum InstallState
{
    /// <summary>Não há nenhum mod com este conteúdo nem com este nome.</summary>
    Absent,
    /// <summary>O mesmo conteúdo está instalado e ligado.</summary>
    Installed,
    /// <summary>O mesmo conteúdo está instalado, mas desligado.</summary>
    Disabled,
    /// <summary>Há um mod com este nome e outro conteúdo: outra versão, ou esta com algum arquivo mudado.</summary>
    Different,
}

/// <summary>Um mod e quantos arquivos ele tem em comum com outro.</summary>
public sealed record SharedFiles(ModPackage Mod, int Count);

/// <summary>Um mod de um download, comparado com o que está instalado.</summary>
/// <param name="Installed">O mod instalado de mesmo conteúdo ou, se não há, de mesmo nome; nulo se não há nenhum dos dois.</param>
/// <param name="Rivals">
/// Os mods ligados que trazem algum dos arquivos dele. Vazio se ele já está ligado: aí a comparação é a da tela de mods. O
/// de mesmo nome não conta, porque instalar este o substituiria.
/// </param>
/// <param name="Siblings">Os outros mods do mesmo download que trazem algum dos arquivos dele.</param>
public sealed record InspectedMod(ModPackage Mod, InstallState State, ModPackage? Installed, IReadOnlyList<SharedFiles> Rivals, IReadOnlyList<SharedFiles> Siblings)
{
    public bool IsInstalled => State is InstallState.Installed or InstallState.Disabled;
}

/// <summary>O que há para fazer com um download.</summary>
public enum DownloadStatus
{
    /// <summary>Nenhum dos mods dele está instalado.</summary>
    Absent,
    /// <summary>Só alguns dos mods dele estão instalados, ou há algum instalado com outro conteúdo.</summary>
    Partial,
    /// <summary>Todos os mods dele estão instalados, com este conteúdo.</summary>
    Installed,
    /// <summary>Não há nenhum mod nele.</summary>
    NoMods,
    /// <summary>Não deu para ler.</summary>
    Unreadable,
}

/// <summary>Um arquivo baixado, com cada mod dele comparado com o que está instalado.</summary>
public sealed record InspectedDownload(Download Download, IReadOnlyList<InspectedMod> Mods)
{
    public DownloadStatus Status => this switch
    {
        { Download.Problem: not null } => DownloadStatus.Unreadable,
        { Mods.Count: 0 } => DownloadStatus.NoMods,
        _ when Mods.All(m => m.IsInstalled) => DownloadStatus.Installed,
        _ when Mods.All(m => m.State == InstallState.Absent) => DownloadStatus.Absent,
        _ => DownloadStatus.Partial,
    };

    /// <summary>Os mods ligados com que algum dos mods dele disputaria arquivos; primeiro os que têm mais arquivos em comum.</summary>
    public IReadOnlyList<SharedFiles> Rivals { get; } =
    [
        .. Mods.SelectMany(m => m.Rivals)
            .GroupBy<SharedFiles, ModPackage>(r => r.Mod, ReferenceEqualityComparer.Instance)
            .Select(g => new SharedFiles(g.Key, g.Max(r => r.Count)))
            .OrderByDescending(r => r.Count)
            .ThenBy(r => r.Mod.Name, StringComparer.OrdinalIgnoreCase),
    ];
}

/// <summary>Tudo o que há na pasta de downloads.</summary>
/// <param name="Ignored">
/// O que há na pasta e ninguém olhou: subpastas, com a barra no fim, e arquivos que não são zip, 7z nem rar. Os ocultos não
/// entram.
/// </param>
public sealed record DownloadReport(string Folder, IReadOnlyList<InspectedDownload> Downloads, IReadOnlyList<string> Ignored)
{
    /// <summary>Diz, de cada mod baixado, se ele está instalado e com que mods ligados ele disputaria arquivos.</summary>
    public static IReadOnlyList<InspectedDownload> Compare(IReadOnlyList<Download> downloads, Inventory inventory)
    {
        var byContent = inventory.Mods.ToLookup(m => m.Fingerprint, StringComparer.Ordinal);
        var byName = inventory.Mods.ToLookup(m => (FamilyOf(m.Kind), m.Name.ToUpperInvariant()));
        var enabled = OwnersOf(inventory.Mods.Where(m => m.Enabled));
        return [.. downloads.Select(d =>
        {
            var siblings = OwnersOf(d.Mods);
            return new InspectedDownload(d, [.. d.Mods.Select(m =>
            {
                var same = byContent[m.Fingerprint].OrderByDescending(i => i.Enabled).FirstOrDefault();
                var installed = same ?? byName[(FamilyOf(m.Kind), m.Name.ToUpperInvariant())].OrderByDescending(i => i.Enabled).FirstOrDefault();
                var state = (same, installed) switch
                {
                    ({ Enabled: true }, _) => InstallState.Installed,
                    (not null, _) => InstallState.Disabled,
                    (_, not null) => InstallState.Different,
                    _ => InstallState.Absent,
                };
                return new InspectedMod(m, state, installed, state == InstallState.Installed ? [] : SharedWith(m, enabled, installed), SharedWith(m, siblings, m));
            })]);
        })];
    }

    private static ILookup<string, ModPackage> OwnersOf(IEnumerable<ModPackage> mods) => mods
        .SelectMany(m => m.Assets.Select(a => a.GamePath).Distinct(StringComparer.OrdinalIgnoreCase).Select(path => (Path: path, Mod: m)))
        .ToLookup(x => x.Path, x => x.Mod, StringComparer.OrdinalIgnoreCase);

    private static IReadOnlyList<SharedFiles> SharedWith(ModPackage mod, ILookup<string, ModPackage> owners, ModPackage? except) =>
    [
        .. mod.Assets.Select(a => a.GamePath).Distinct(StringComparer.OrdinalIgnoreCase)
            .SelectMany(path => owners[path])
            .Where(o => !ReferenceEquals(o, except))
            .CountBy<ModPackage, ModPackage>(o => o, ReferenceEqualityComparer.Instance)
            .Select(o => new SharedFiles(o.Key, o.Value))
            .OrderByDescending(s => s.Count)
            .ThenBy(s => s.Mod.Name, StringComparer.OrdinalIgnoreCase),
    ];

    /// <summary>Um pak só substitui outro pak: o mesmo nome num script do UE4SS é outra coisa.</summary>
    private static ModKind FamilyOf(ModKind kind) => kind is ModKind.LegacyPak or ModKind.LogicMod ? ModKind.Zen : kind;
}

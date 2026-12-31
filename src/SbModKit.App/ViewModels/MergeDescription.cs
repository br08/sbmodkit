using SbModKit.Core.Domain;
using SbModKit.Workspace;

namespace SbModKit.App.ViewModels;

/// <summary>Um dos mods que um pacote junta, como ele está agora.</summary>
/// <param name="Mod">Ele, para abri-lo; nulo se não está mais no jogo.</param>
/// <param name="FileName">O nome do arquivo, embaixo do outro; nulo se o de cima já é ele.</param>
/// <param name="Detail">O que mais há a dizer dele: de onde veio, se mudou, ou de que ele próprio é feito; nulo se nada.</param>
public sealed record MergedMod(ModPackage? Mod, string Name, string? FileName, string State, bool IsOff, string? Detail)
{
    public bool IsMissing => Mod is null;

    public string? Tip => IsMissing ? null : Tr("Double-click to open this mod");
}

/// <summary>De que mods um resultado de junção foi feito, e se dá para voltar a eles.</summary>
public sealed class MergeDescription
{
    private readonly ModPackage _package;
    private readonly IReadOnlyList<PackageSource> _sources;

    /// <param name="mods">Todos os mods da instalação.</param>
    /// <param name="names">Como chamar os que não estão mais nela.</param>
    public MergeDescription(ModPackage package, IReadOnlyList<ModPackage> mods, ModNames names)
    {
        _package = package;
        _sources = PackageSource.Find(package, mods);
        Mods = Describe(_sources, mods, names);
        Text = Tr($"Merge of {NamesOf(_sources, names)}");
    }

    /// <summary>"Junção de 3 mods".</summary>
    public string Header => Plural(Mods.Count, "Merge of {0} mod", "Merge of {0} mods");

    /// <summary>Numa linha: "Junção de Azul, Cabelos (Curto_P, Longo_P) e Traje".</summary>
    public string Text { get; }

    public IReadOnlyList<MergedMod> Mods { get; }

    private IEnumerable<ModPackage> Found => _sources.Select(s => s.Mod).OfType<ModPackage>();

    private bool IsPackageOn => _package.Enabled || _package.IsStillLoaded;

    /// <summary>O pacote ou um dos mods ainda não está como antes da junção, e há pelo menos um mod para voltar.</summary>
    public bool CanUndo => _package.CanToggle && Found.Any() && (IsPackageOn || Found.Any(m => !m.Enabled));

    /// <summary>O que desfazer faz, ou por que não dá; nulo se o pacote não está na instalação.</summary>
    public string? UndoText
    {
        get
        {
            if (!_package.CanToggle) return null;
            if (!Found.Any()) return Tr("None of them is in ~mods or ~mods_disabled anymore, so there's nothing to restore.");
            if (!CanUndo) return Tr("The merge is undone: the package is off, and its mods that still exist are on.");
            var missing = _sources.Count(s => s.Mod is null);
            return (IsPackageOn ? Tr("Undoing turns off this package and turns the original mods back on.") : Tr("The package is off. Undoing turns the original mods back on."))
                + (missing == 0 ? "" : " " + Plural(missing, "One of them is no longer in the game and won't come back.", "{0} of them are no longer in the game and won't come back."));
        }
    }

    /// <param name="mods">Todos os mods da instalação.</param>
    /// <param name="names">Como chamar os que não estão mais nela.</param>
    public static IReadOnlyList<MergedMod> Describe(IEnumerable<PackageSource> sources, IReadOnlyList<ModPackage> mods, ModNames names) => [.. sources.Select(s => Describe(s, mods, names))];

    private static MergedMod Describe(PackageSource source, IReadOnlyList<ModPackage> mods, ModNames names)
    {
        if (source.Mod is not { } mod)
        {
            var file = source.Input.Mod[(source.Input.Mod.LastIndexOf('/') + 1)..];
            var name = names.OfPackage(file);
            return new MergedMod(null, name, name == file ? null : file, Tr("no longer in the game"), IsOff: false, source.Input.Archive is { } archive ? Tr($"Came from {archive}") : null);
        }
        var from = NamesOf(PackageSource.Find(mod, mods), names);
        var made = mod.MadeFrom.Count == 0 ? null : mod.GeneratedAs == PackageKind.Merge ? Tr($"Also a merge, of {from}") : Tr($"Edited version of {from}");
        var changed = source.IsSame ? null : Tr("Updated or replaced after the merge; this is the current one");
        var detail = string.Join(". ", new[] { made, changed }.OfType<string>());
        var item = new ModItem(mod);
        return new MergedMod(mod, item.Name, item.FileName, item.State, item.IsOff, detail.Length == 0 ? null : detail);
    }

    private static string NamesOf(IEnumerable<PackageSource> sources, ModNames names) => ListOf(names.ListOf(sources.Select(s => s.Mod?.Id ?? s.Input.Mod)));
}

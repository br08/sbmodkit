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

    public string? Tip => IsMissing ? null : "Clique duas vezes para abrir este mod";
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
        Mods = [.. _sources.Select(s => Describe(s, mods, names))];
        Text = "Junção de " + ListOf(_sources, names);
    }

    /// <summary>"Junção de 3 mods".</summary>
    public string Header => $"Junção de {Counted.Of(Mods.Count, "mod", "mods")}";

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
            if (!Found.Any()) return "Nenhum deles está mais em ~mods ou em ~mods_disabled, então não há o que restaurar.";
            if (!CanUndo) return "A junção está desfeita: o pacote está desligado, e os mods dele que ainda existem estão ligados.";
            var missing = _sources.Count(s => s.Mod is null);
            return (IsPackageOn ? "Desfazer desliga este pacote e liga de volta os mods originais." : "O pacote está desligado. Desfazer liga de volta os mods originais.")
                + (missing == 0 ? "" : missing == 1 ? " Um deles não está mais no jogo e não volta." : $" {missing} deles não estão mais no jogo e não voltam.");
        }
    }

    private static MergedMod Describe(PackageSource source, IReadOnlyList<ModPackage> mods, ModNames names)
    {
        if (source.Mod is not { } mod)
        {
            var file = source.Input.Mod[(source.Input.Mod.LastIndexOf('/') + 1)..];
            var name = names.OfPackage(file);
            return new MergedMod(null, name, name == file ? null : file, "não está mais no jogo", IsOff: false, source.Input.Archive is { } archive ? $"Veio de {archive}" : null);
        }
        var made = mod.MadeFrom.Count == 0 ? null : (mod.GeneratedAs == PackageKind.Merge ? "Também é uma junção, de " : "Versão editada de ") + ListOf(PackageSource.Find(mod, mods), names);
        var changed = source.IsSame ? null : "Foi atualizado ou trocado depois da junção; este é o de agora";
        var detail = string.Join(". ", new[] { made, changed }.OfType<string>());
        var item = new ModItem(mod);
        return new MergedMod(mod, item.Name, item.FileName, item.State, item.IsOff, detail.Length == 0 ? null : detail);
    }

    private static string ListOf(IEnumerable<PackageSource> sources, ModNames names) => ToggleText.List(names.ListOf(sources.Select(s => s.Mod?.Id ?? s.Input.Mod)), "e");
}

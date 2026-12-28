using System.Text.RegularExpressions;
using SbModKit.Core;
using SbModKit.Core.Domain;

namespace SbModKit.Install;

/// <summary>Um mod e como o usuário o quer.</summary>
public sealed record ModToggle(ModPackage Mod, bool IsOn);

/// <summary>
/// Ligar e desligar mods avulsos. É uma troca como a de perfil, sem perfil: um mod desligado vai para
/// <c>~mods_disabled</c> e, ligado de novo, volta para o lugar que tinha. O plano é executado por <see cref="Switch"/>, e
/// <see cref="PlanSwitchBack"/> desfaz a última mudança.
/// </summary>
public sealed partial class Installer
{
    /// <summary>O que é preciso mover para os mods dados ficarem como pedido. Não toca em nada.</summary>
    /// <param name="toggles">Mods do inventário, lidos agora. Os que já estão como pedido ficam como estão.</param>
    /// <exception cref="InstallException">
    /// Uma troca ou uma instalação foi interrompida, um dos mods não é um pak inteiro de <c>~mods</c> ou
    /// <c>~mods_disabled</c>, ou há outro arquivo no lugar de um dos que voltam.
    /// </exception>
    public SwitchPlan PlanToggle(IReadOnlyList<ModToggle> toggles)
    {
        EnsureNothingInterrupted();
        var present = FilesPresent();
        var units = toggles.Select(t => (Unit: UnitOf(t.Mod, present), t.IsOn)).DistinctBy(u => u.Unit.Files[".pak"], StringComparer.OrdinalIgnoreCase).ToList();

        var steps = new List<InstallStep>();
        var switched = new List<SwitchedMod>();
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Quem sai, sai antes: outra versão do mesmo mod pode ir para o lugar dele.
        foreach (var (unit, _) in units.Where(u => !u.IsOn && u.Unit.IsLoaded))
        {
            steps.AddRange(unit.IsInMods
                ? Disable(unit.Mod.Id, [.. unit.Files.Values], DisableMethod.Move, taken, hashes: null, present.Contains)
                // Já está em ~mods_disabled, mas sem .disabled no nome o jogo ainda o carrega. O .pak primeiro: sem ele, o
                // jogo não monta o resto.
                : unit.Files.OrderBy(f => f.Key != ".pak").Where(f => !GameLayout.IsDisabledName(f.Value)).Select(f => new InstallStep(StepKind.Move, unit.Mod.Id, f.Value, f.Value + GameLayout.DisabledSuffix)));
            switched.Add(new SwitchedMod(unit.Mod.Id, SwitchChange.Leaves));
        }
        foreach (var (unit, _) in units.Where(u => u.IsOn && !(u.Unit.IsInMods && u.Unit.IsLoaded)))
        {
            // O manifesto pode já estar no lugar, se o usuário renomeou à mão só os arquivos do jogo.
            steps.AddRange(unit.Files.OrderBy(f => f.Key == ".pak").Select(f => new InstallStep(StepKind.Move, unit.Mod.Id, f.Value, HomeOf(f.Value))).Where(s => s.Source != s.Target));
            switched.Add(new SwitchedMod(unit.Mod.Id, SwitchChange.Enters));
        }
        if (FirstOccupied(steps, present) is { } blocked)
        {
            var name = blocked.Mod[(blocked.Mod.LastIndexOf('/') + 1)..];
            throw new InstallException(GameLayout.IsDisabledName(blocked.Target)
                ? Tr($"Can't turn off {name}: there's already another file in {blocked.Target}. Move it out of there first, or also turn off the mod that's in that place.")
                : Tr($"Can't turn on {name}: there's already another file in {blocked.Target}. Move it out of there first, or also turn off the mod that's in that place."));
        }
        return new SwitchPlan { Profile = "", Steps = steps, Mods = switched, EmptyFolders = WillBeEmpty(FoldersLeftBy(steps), steps) };
    }

    private Unit UnitOf(ModPackage mod, HashSet<string> present)
    {
        if (!mod.IsMergeable || mod.Files.Count == 0 || !(GameLayout.IsIn(game.Mods, mod.Files[0]) || GameLayout.IsIn(game.DisabledMods, mod.Files[0])))
        {
            throw new InstallException(Tr($"{mod.Label} isn't a pak in ~mods. LogicMods, UE4SS and CPS mods are each turned on in their own way, and can't be turned on or off here."));
        }
        if (!mod.Files.All(present.Contains)) throw new InstallException(Tr($"{mod.Label} is no longer where it was. Read the mods again."));
        return UnitsOf([mod], present) is [var unit] ? unit : throw new InstallException(Tr($"{mod.Label} is incomplete, and the game doesn't load it: files are missing from the .pak, .utoc and .ucas trio."));
    }

    /// <summary>
    /// O lugar de um arquivo em <c>~mods</c> com o mod ligado: a mesma pasta, sem o <c>.disabled</c> e sem a pasta que separa
    /// as cópias em <c>~mods_disabled</c>.
    /// </summary>
    private string HomeOf(string file)
    {
        var active = GameLayout.ActiveName(file);
        if (!GameLayout.IsIn(game.DisabledMods, file)) return active;
        var path = GameLayout.RelativeTo(game.DisabledMods, active);
        return Path.Combine(game.Mods, IsCopyFolder(path) ? path[(path.IndexOfAny(['/', '\\']) + 1)..] : path);
    }

    /// <summary>O caminho começa por uma pasta com o nome das que <see cref="Another"/> cria.</summary>
    private static bool IsCopyFolder(string path) => CopyFolder().IsMatch(path);

    [GeneratedRegex(@"^outra cópia \d+[/\\]")]
    private static partial Regex CopyFolder();
}

using SbModKit.Core.Domain;
using SbModKit.Install;

namespace SbModKit.Workspace;

/// <summary>Um mod a apagar, antes da confirmação.</summary>
/// <param name="Mod">O mod como está agora.</param>
/// <param name="Notes">O que muda em outros mods, nos perfis e no que podia ser desfeito.</param>
public sealed record DeletePreview(ModPackage Mod, DeletePlan Plan, IReadOnlyList<string> Notes);

/// <summary>Apagar um mod do jogo, com o que o usuário precisa saber antes. Todo plano é feito com a pasta lida na hora.</summary>
/// <param name="scan">Todos os mods da instalação, lidos de novo.</param>
/// <param name="findCopy">Onde há uma cópia igual do mod, fora do jogo; nulo se nenhuma foi achada.</param>
public sealed class ModDeleter(
    Installer installer, ProfileStore profiles, Func<CancellationToken, Task<IReadOnlyList<ModPackage>>> scan, ToggleAdvisor advisor, Func<ModPackage, CancellationToken, Task<string?>> findCopy)
{
    /// <summary>O que apagar o mod faria. Não toca em nada.</summary>
    /// <param name="backupFolder">Pasta, fora do jogo, em que uma cópia fica antes; nula para não guardar.</param>
    /// <exception cref="InstallException">O mod não é um que o programa apaga, mudou de lugar, ou a pasta da cópia não serve.</exception>
    public async Task<DeletePreview> PlanAsync(ModPackage mod, string? backupFolder = null, CancellationToken cancellation = default)
    {
        var mods = await scan(cancellation);
        mod = ModProfiles.Now(mod, mods);
        var plan = installer.PlanDelete(mod, await findCopy(mod, cancellation), backupFolder);
        var notes = new List<string>();
        // Para os que ficam, apagar um mod ligado é o mesmo que desligá-lo.
        if (mod.Enabled) notes.AddRange(await advisor.FindInstallNotesAsync([], [mod], [], mods, cancellation));
        // Com outra cópia igual na instalação, é ela que os perfis e as junções acham.
        if (!mods.Any(m => m.Fingerprint == mod.Fingerprint && !m.Files.Intersect(mod.Files, StringComparer.OrdinalIgnoreCase).Any()))
        {
            var merges = mods.Where(m => m.GeneratedAs == PackageKind.Merge && m.MadeFrom.Any(i => i.Fingerprint == mod.Fingerprint)).Select(m => m.Label).ToList();
            if (merges.Count > 0)
            {
                notes.Add(Plural(
                    merges.Count, "{1} was made with it and still works, but undoing that merge no longer brings it back.",
                    "{0} packages were made with it and still work, but undoing those merges no longer brings it back: {1}.", ToggleText.Some(merges)));
            }
            var saved = profiles.All().Where(p => p.Mods.Any(m => m.IsOn && m.Fingerprint == mod.Fingerprint)).Select(p => p.Name).ToList();
            if (saved.Count > 0)
            {
                notes.Add(Plural(
                    saved.Count, "The profile {1} has this mod on. When you switch to that profile, it will be missing.",
                    "{0} profiles have this mod on: {1}. When you switch to one of them, it will be missing.", ToggleText.Some(saved)));
            }
        }
        if (IsInLastSwitch(mod)) notes.Add(Tr("This mod is part of the last change to the active mods. Without it, that change can no longer be undone on the Profiles screen."));
        return new DeletePreview(mod, plan, notes);
    }

    /// <summary>Executa um plano que o usuário viu e confirmou. Escreve na pasta do jogo.</summary>
    /// <inheritdoc cref="Installer.Delete"/>
    public IReadOnlyList<string> Execute(DeletePlan plan, string confirmation) => installer.Delete(plan, confirmation);

    /// <summary>A última mudança dos mods ligados ainda pode ser desfeita, e desfazê-la mexe neste mod.</summary>
    private bool IsInLastSwitch(ModPackage mod)
    {
        try
        {
            return installer.LastSwitch() is var (path, _) && installer.PlanSwitchBack(path).Steps.Any(s => mod.Files.Contains(s.Source, StringComparer.OrdinalIgnoreCase));
        }
        catch (InstallException)
        {
            return false;
        }
    }
}

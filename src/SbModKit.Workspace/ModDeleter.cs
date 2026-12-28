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
            if (merges.Count == 1) notes.Add($"O {merges[0]} foi feito com ele e continua funcionando, mas desfazer essa junção não o traz mais de volta.");
            if (merges.Count > 1) notes.Add($"{merges.Count} pacotes foram feitos com ele e continuam funcionando, mas desfazer essas junções não o traz mais de volta: {ToggleText.Some(merges)}.");
            var saved = profiles.All().Where(p => p.Mods.Any(m => m.IsOn && m.Fingerprint == mod.Fingerprint)).Select(p => p.Name).ToList();
            if (saved.Count == 1) notes.Add($"O perfil {saved[0]} tem este mod ligado. Ao trocar para esse perfil, ele vai faltar.");
            if (saved.Count > 1) notes.Add($"{saved.Count} perfis têm este mod ligado: {ToggleText.Some(saved)}. Ao trocar para um deles, ele vai faltar.");
        }
        if (IsInLastSwitch(mod)) notes.Add("Este mod faz parte da última mudança dos mods ligados. Sem ele, essa mudança não pode mais ser desfeita na tela Perfis.");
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

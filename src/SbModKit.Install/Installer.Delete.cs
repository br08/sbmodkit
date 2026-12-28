using SbModKit.Core;
using SbModKit.Core.Domain;

namespace SbModKit.Install;

/// <summary>
/// Apagar um mod do jogo, a pedido do usuário (§4.2). Ao contrário de desligar, não pode ser desfeito: o plano diz se
/// continua uma cópia igual em outro lugar, e o usuário pode guardar uma antes.
/// </summary>
public sealed partial class Installer
{
    /// <summary>O que apagar um mod faria. Não toca em nada.</summary>
    /// <param name="mod">Um mod do inventário, lido agora, ligado ou desligado.</param>
    /// <param name="copy">Onde há uma cópia igual, já conferida: o arquivo baixado ou a pasta do pacote; nulo se nenhuma foi achada.</param>
    /// <param name="backupFolder">Pasta, fora do jogo, em que uma cópia fica antes de o mod sair; nula para não guardar.</param>
    /// <exception cref="InstallException">Uma mudança foi interrompida, ou o mod não é um que o programa apaga ou mudou de lugar.</exception>
    public DeletePlan PlanDelete(ModPackage mod, string? copy = null, string? backupFolder = null)
    {
        EnsureNothingInterrupted();
        if (!mod.CanDelete || !mod.Files.All(f => IsDownloadPlace(f) || GameLayout.IsBelow(game.DisabledMods, f)))
        {
            throw new InstallException($"Não dá para apagar o {mod.Label} por aqui: ele não está numa das pastas de mods, ou faz parte do UE4SS ou do CPS, de que outros mods dependem.");
        }
        if (!mod.Files.All(File.Exists)) throw new InstallException($"O {mod.Label} não está mais onde estava. Leia os mods de novo.");

        var backup = backupFolder is null ? null : BackupDirectory(backupFolder, ModFolder.NameFor(mod.Title));
        var files = FilesLeaving(mod, DisableMethod.Move);
        // O .pak primeiro: sem ele, o jogo já não monta o resto do mod.
        var leaving = files.OrderBy(f => !IsPak(f)).ThenBy(f => f, StringComparer.Ordinal).Select(f => (File: f, Hash: Sha256(f), KeptAt: backup is null ? "" : Path.Combine(backup, NameInBackup(f)))).ToList();
        List<InstallStep> steps =
        [
            .. leaving.Where(f => f.KeptAt.Length > 0).Select(f => new InstallStep(StepKind.Copy, mod.Id, f.File, f.KeptAt, f.Hash)),
            .. leaving.Select(f => new InstallStep(StepKind.Delete, mod.Id, f.File, f.KeptAt, f.Hash)),
        ];
        return new DeletePlan
        {
            Mod = mod.Id, Label = mod.Label, Steps = steps, Copy = copy, BackupDirectory = backup,
            // LogicMods fica, ainda que vazia: o UE4SS procura os Blueprints nela.
            EmptyFolders = WillBeEmpty([.. FoldersLeftBy(steps).Where(f => GameLayout.IsBelow(game.LogicMods, f) || !GameLayout.IsIn(game.LogicMods, f))], steps),
        };

        static bool IsPak(string file) => GameLayout.ActiveName(file).EndsWith(".pak", StringComparison.OrdinalIgnoreCase);

        // A cópia de um mod desligado fica com os nomes de um ligado, pronta para voltar.
        string NameInBackup(string file)
        {
            var name = Path.GetRelativePath(mod.Folder, file);
            return mod.IsMergeable ? GameLayout.ActiveName(name) : name;
        }
    }

    /// <summary>Executa o plano. Se algo falhar no meio, devolve tudo ao lugar.</summary>
    /// <param name="confirmation">O código do plano (<see cref="DeletePlan.Code"/>), dado pelo usuário.</param>
    /// <returns>Os arquivos que o sistema não deixou apagar. Eles ficam com um nome que o jogo não lê.</returns>
    public IReadOnlyList<string> Delete(DeletePlan plan, string confirmation)
    {
        if (confirmation != plan.Code) throw new InstallException("A confirmação não corresponde a este plano. Confira o plano e confirme de novo.");
        EnsureNothingInterrupted();
        if (RunAll(plan.Steps) is ({ } e, var stuck))
        {
            if (stuck is not null) throw new InstallException($"Não consegui apagar o {plan.Label} ({e.Message}) nem devolver tudo ao lugar ({stuck.Message}). Os arquivos que faltam estão na mesma pasta, com {TempSuffix} no fim do nome.", e);
            // A cópia de um script tem subpastas; as de dentro saem primeiro.
            foreach (var folder in plan.Steps.Where(s => s.Kind == StepKind.Copy).Select(s => Path.GetDirectoryName(s.Target)!).Distinct().OrderByDescending(f => f.Length)) RemoveIfEmpty(folder);
            RemoveIfEmpty(plan.BackupDirectory);
            throw new InstallException($"Não consegui apagar o {plan.Label}, e nada mudou: {e.Message} Se o jogo estiver aberto, feche-o e tente de novo.", e);
        }
        var left = FinishDeletes(plan.Steps);
        RemoveEmptyFolders(plan.EmptyFolders);
        CloseInstallsOf(plan);
        return left;
    }

    /// <summary>
    /// Dá por desfeitas as instalações do mod em que não sobrou nada a desfazer, como a de um download só com ele: a tela
    /// Pacotes não as mostra mais. A de um pacote que tirou outros mods continua, porque desfazê-la ainda os traz de volta.
    /// </summary>
    private void CloseInstallsOf(DeletePlan plan)
    {
        var deleted = plan.Steps.Where(s => s.Kind == StepKind.Delete).Select(s => (Path.GetFileName(GameLayout.ActiveName(s.Source)).ToUpperInvariant(), s.Sha256)).ToHashSet();
        foreach (var (path, record) in Records().Where(r => r.Record.UndoneAt is null && Copies(r.Record).Any(c => deleted.Contains((Path.GetFileName(c.Target).ToUpperInvariant(), c.Sha256)))))
        {
            var now = Located(record);
            // Outro mod da mesma instalação pode estar só desligado.
            if (FindSwitchedOff(now) is not null || StepsToUndo(now, backup: null) is not { Steps.Count: 0, IsSame: false }) continue;
            try
            {
                (record with { UndoneAt = DateTimeOffset.Now }).Save(path);
            }
            catch (Exception e) when (IsFileProblem(e))
            {
                // O mod já saiu; o registro só continua na lista.
            }
        }
    }
}

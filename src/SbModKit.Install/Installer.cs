using System.Globalization;
using SbModKit.Core;
using SbModKit.Core.Domain;

namespace SbModKit.Install;

/// <summary>
/// Põe um pacote em <c>~mods</c> e tira os mods que ele substitui. É a única classe que escreve na pasta do
/// jogo. Regras da §4.2: só age com a confirmação do plano, e nunca apaga; o que sai de <c>~mods</c> vai para
/// <c>~mods_disabled</c>.
/// </summary>
public sealed class Installer(GameLayout game, IFileHasher hasher)
{
    /// <summary>Monta o plano sem tocar em nada.</summary>
    /// <param name="packageDirectory">Pasta do pacote gerado, com o manifesto.</param>
    /// <param name="disable">Mods instalados que devem sair.</param>
    public async Task<InstallPlan> PlanAsync(string packageDirectory, BuildManifest manifest, IReadOnlyList<ModPackage> disable, CancellationToken cancellation = default)
    {
        game.EnsureOutside(packageDirectory);
        foreach (var output in manifest.Outputs)
        {
            var file = Path.Combine(packageDirectory, output.Name);
            if (!File.Exists(file)) throw new InstallException($"Falta {file}. Gere o pacote de novo.");
            if (await hasher.Sha256Async(file, cancellation) != output.Sha256) throw new InstallException($"{file} não é o arquivo que o manifesto descreve. Gere o pacote de novo.");
        }

        var steps = new List<InstallStep>();
        // Os nomes já usados por este plano também contam como ocupados.
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var mod in disable)
        {
            if (mod.Files.Any(f => !GameLayout.IsIn(game.Mods, f))) throw new InstallException($"{mod.Id} não está em {game.Mods}; não há o que tirar.");
            steps.AddRange(Disable(mod.Id, mod.Files, taken));
        }

        var folder = Path.Combine(game.Mods, manifest.Package);
        var files = manifest.Outputs.Select(o => o.Name).Append(BuildManifest.FileName).ToList();
        // Uma versão anterior do mesmo pacote sai como qualquer outro mod.
        var leaving = steps.Select(s => s.Source).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var previous = Directory.Exists(folder) ? Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Where(f => !leaving.Contains(f)).ToList() : [];
        if (previous.Count > 0) steps.AddRange(Disable(manifest.Package, previous, taken));
        // O .utoc por último: sem ele, o jogo não carrega um pacote pela metade.
        steps.AddRange(files.OrderBy(f => f.EndsWith(".utoc", StringComparison.OrdinalIgnoreCase)).Select(f => new InstallStep(StepKind.Copy, manifest.Package, Path.Combine(packageDirectory, f), Path.Combine(folder, f))));
        return new InstallPlan { Package = manifest.Package, Steps = steps, Disabled = [.. disable.Select(m => m.Id)] };
    }

    /// <summary>Executa o plano. Se algo falhar no meio, devolve tudo ao lugar.</summary>
    /// <param name="confirmation">O código do plano (<see cref="InstallPlan.Code"/>), dado pelo usuário.</param>
    /// <returns>Caminho do registro, com que a instalação pode ser desfeita.</returns>
    public string Execute(InstallPlan plan, string confirmation)
    {
        if (confirmation != plan.Code) throw new InstallException("A confirmação não corresponde a este plano. Confira o plano e confirme de novo.");
        var started = DateTimeOffset.Now;
        Directory.CreateDirectory(game.DisabledMods);
        var path = Free(Path.Combine(game.DisabledMods, $"{started.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture)} {plan.Package}{InstallRecord.FileSuffix}"), []);
        var record = new InstallRecord { Package = plan.Package, StartedAt = started, Disabled = plan.Disabled, Steps = plan.Steps };
        // Antes do primeiro passo: se a energia cair no meio, o registro diz o que desfazer.
        record.Save(path);
        try
        {
            foreach (var step in plan.Steps) Run(step);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            try
            {
                foreach (var step in StepsToUndo(record)) Run(step);
            }
            catch (Exception undo) when (undo is IOException or UnauthorizedAccessException)
            {
                throw new InstallException($"A instalação falhou ({e.Message}) e não consegui devolver tudo ao lugar ({undo.Message}). Feche o jogo e desfaça com: sbmod rollback \"{path}\"", e);
            }
            (record with { UndoneAt = DateTimeOffset.Now }).Save(path);
            throw new InstallException($"A instalação falhou e foi desfeita: {e.Message} Se o jogo estiver aberto, feche-o e tente de novo.", e);
        }
        (record with { FinishedAt = DateTimeOffset.Now }).Save(path);
        return path;
    }

    /// <summary>O que desfazer uma instalação faria. O pacote instalado vai para <c>~mods_disabled</c>, e os mods voltam.</summary>
    public InstallPlan PlanRollback(string recordPath)
    {
        var record = InstallRecord.Load(recordPath);
        if (record.UndoneAt is not null) throw new InstallException($"Esta instalação já foi desfeita em {record.UndoneAt:yyyy-MM-dd HH:mm}.");
        var steps = StepsToUndo(record);
        if (steps.Count == 0) throw new InstallException("Não há nada a desfazer: nenhum dos arquivos desta instalação está onde ela os deixou.");
        var blocked = steps.Where(s => File.Exists(s.Target)).ToList();
        if (blocked.Count > 0) throw new InstallException($"Não dá para desfazer: já existe outro arquivo em {blocked[0].Target}. Tire-o de lá antes.");
        return new InstallPlan { Package = record.Package, Steps = steps, Disabled = [record.Package] };
    }

    /// <param name="confirmation">O código do plano de <see cref="PlanRollback"/>.</param>
    public void Rollback(string recordPath, string confirmation)
    {
        var plan = PlanRollback(recordPath);
        if (confirmation != plan.Code) throw new InstallException("A confirmação não corresponde a este plano. Confira o plano e confirme de novo.");
        var done = new Stack<InstallStep>();
        try
        {
            foreach (var step in plan.Steps)
            {
                Run(step);
                done.Push(step);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            foreach (var step in done) Run(step with { Source = step.Target, Target = step.Source });
            throw new InstallException($"Não consegui desfazer a instalação, e nada mudou: {e.Message} Se o jogo estiver aberto, feche-o e tente de novo.", e);
        }
        (InstallRecord.Load(recordPath) with { UndoneAt = DateTimeOffset.Now }).Save(recordPath);
    }

    /// <summary>Registros das instalações feitas, da mais nova para a mais antiga.</summary>
    public IReadOnlyList<(string Path, InstallRecord Record)> Records() => !Directory.Exists(game.DisabledMods)
        ? []
        : [.. Directory.GetFiles(game.DisabledMods, "*" + InstallRecord.FileSuffix).Select(f => (f, InstallRecord.Load(f))).OrderByDescending(r => r.Item2.StartedAt)];

    private List<InstallStep> Disable(string mod, IReadOnlyList<string> files, HashSet<string> taken)
    {
        // Os arquivos de um mod ficam juntos: se um dos nomes está ocupado, muda a pasta de todos.
        for (var n = 1; ; n++)
        {
            var root = n == 1 ? game.DisabledMods : Path.Combine(game.DisabledMods, $"outra cópia {n}");
            var steps = files.Order(StringComparer.Ordinal).Select(f => new InstallStep(StepKind.Move, mod, f, Path.Combine(root, Path.GetRelativePath(game.Mods, f)) + GameLayout.DisabledSuffix)).ToList();
            if (steps.Any(s => File.Exists(s.Target) || taken.Contains(s.Target))) continue;
            taken.UnionWith(steps.Select(s => s.Target));
            return steps;
        }
    }

    private static void Run(InstallStep step)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(step.Target)!);
        // Nenhum dos dois passa por cima de um arquivo que já exista.
        if (step.Kind == StepKind.Copy) File.Copy(step.Source, step.Target, overwrite: false);
        else File.Move(step.Source, step.Target, overwrite: false);
    }

    /// <summary>Os passos contrários, de trás para a frente, só para o que de fato foi feito.</summary>
    private List<InstallStep> StepsToUndo(InstallRecord record)
    {
        var steps = new List<InstallStep>();
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var copies = record.Steps.Where(s => s.Kind == StepKind.Copy && File.Exists(s.Target)).Select(s => s.Target).ToList();
        if (copies.Count > 0) steps.AddRange(Disable(record.Package, copies, taken));
        foreach (var step in record.Steps.Where(s => s.Kind == StepKind.Move).Reverse())
        {
            if (File.Exists(step.Target)) steps.Add(new InstallStep(StepKind.Move, step.Mod, step.Target, step.Source));
        }
        return steps;
    }

    private static string Free(string path, HashSet<string> taken)
    {
        var candidate = path;
        for (var n = 2; File.Exists(candidate) || taken.Contains(candidate); n++) candidate = $"{path[..^InstallRecord.FileSuffix.Length]} ({n}){InstallRecord.FileSuffix}";
        return candidate;
    }
}

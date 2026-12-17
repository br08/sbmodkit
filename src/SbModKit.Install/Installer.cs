using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using SbModKit.Core;
using SbModKit.Core.Domain;

namespace SbModKit.Install;

/// <summary>
/// Põe um pacote em <c>~mods</c> e tira os mods que ele substitui. É a única classe que escreve na pasta do jogo.
/// Regras da §4.2: só age com a confirmação do plano, e nunca apaga. Um mod que sai de <c>~mods</c> vai para
/// <c>~mods_disabled</c>, ganha <c>.disabled</c> no nome ou vira um zip, conforme o <see cref="DisableMethod"/>. As
/// exceções ao "nunca apagar" foram pedidas pelo usuário. A do zip: um arquivo só sai depois que está num zip relido e
/// conferido, e um zip só sai depois que todos os arquivos dele estão de volta, conferidos. A das pastas que a própria
/// instalação criou: ao desfazer, saem as que ficaram vazias. A do pacote: ao desfazer, a cópia instalada é apagada
/// quando a pasta de saída guarda outra igual; se não guarda, ela vai para <c>~mods_disabled</c>. Só uma coisa apaga
/// sem deixar cópia, e só quando o usuário pede ao desfazer: tirar o pacote também da pasta de saída.
/// </summary>
public sealed class Installer(GameLayout game, IFileHasher hasher)
{
    /// <summary>Final de um arquivo que ainda está sendo escrito. Ele some antes de o passo terminar.</summary>
    private const string TempSuffix = ".sbmodkit-tmp";

    /// <summary>Monta o plano sem tocar em nada.</summary>
    /// <param name="packageDirectory">Pasta do pacote gerado, com o manifesto.</param>
    /// <param name="disable">Mods instalados que devem sair.</param>
    /// <param name="method">Como eles deixam de valer.</param>
    public async Task<InstallPlan> PlanAsync(
        string packageDirectory, BuildManifest manifest, IReadOnlyList<ModPackage> disable, DisableMethod method = DisableMethod.Move, CancellationToken cancellation = default)
    {
        game.EnsureOutside(packageDirectory);
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var output in manifest.Outputs)
        {
            var file = Path.Combine(packageDirectory, output.Name);
            if (!File.Exists(file)) throw new InstallException($"Falta {file}. Gere o pacote de novo.");
            if (await hasher.Sha256Async(file, cancellation) != output.Sha256) throw new InstallException($"{file} não é o arquivo que o manifesto descreve. Gere o pacote de novo.");
            hashes[output.Name] = output.Sha256;
        }
        hashes[BuildManifest.FileName] = await FileHasher.Instance.Sha256Async(Path.Combine(packageDirectory, BuildManifest.FileName), cancellation);

        var steps = new List<InstallStep>();
        // Os nomes já usados por este plano também contam como ocupados.
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var mod in disable)
        {
            if (mod.Files.Any(f => !GameLayout.IsIn(game.Mods, f))) throw new InstallException($"{mod.Id} não está em {game.Mods}; não há o que tirar.");
            steps.AddRange(Disable(mod.Id, mod.Files, method, taken, await HashesAsync(mod.Files, method, cancellation)));
        }

        var folder = Path.Combine(game.Mods, manifest.Package);
        var files = manifest.Outputs.Select(o => o.Name).Append(BuildManifest.FileName).ToList();
        // Uma versão anterior do mesmo pacote vai para ~mods_disabled, qualquer que seja o método: ele é para os mods do
        // usuário, e um pacote do SBModKit não vira zip nem ganha .disabled em ~mods. Desfeita a instalação, ela volta.
        // O que já foi desativado ali fica como está.
        var leaving = steps.Select(s => s.Source).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var previous = Directory.Exists(folder) ? Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Where(f => !leaving.Contains(f) && IsActive(f)).ToList() : [];
        if (previous.Count > 0) steps.AddRange(Disable(manifest.Package, previous, DisableMethod.Move, taken, hashes: null));
        // O .utoc por último: sem ele, o jogo não carrega um pacote pela metade.
        steps.AddRange(files.OrderBy(f => f.EndsWith(".utoc", StringComparison.OrdinalIgnoreCase)).Select(f => new InstallStep(StepKind.Copy, manifest.Package, Path.Combine(packageDirectory, f), Path.Combine(folder, f), hashes[f])));
        return new InstallPlan { Package = manifest.Package, Steps = steps, Disabled = [.. disable.Select(m => m.Id)], Method = method };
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
        var record = new InstallRecord
        {
            Package = plan.Package, StartedAt = started, Disabled = plan.Disabled, Steps = plan.Steps, Method = plan.Method, CreatedFolders = FoldersCreatedBy(plan.Steps),
        };
        // Antes do primeiro passo: se a energia cair no meio, o registro diz o que desfazer.
        record.Save(path);
        try
        {
            foreach (var unit in Units(plan.Steps)) Run(unit);
        }
        catch (Exception e) when (IsFileProblem(e))
        {
            try
            {
                // O que já foi copiado sai de ~mods, qualquer que seja o método: é apagado, porque o pacote continua
                // inteiro na pasta de saída, ou, se ficou pela metade, vai para ~mods_disabled. Assim ~mods fica
                // exatamente como era.
                foreach (var unit in Units(StepsToUndo(record))) Run(unit);
            }
            catch (Exception undo) when (IsFileProblem(undo))
            {
                throw new InstallException($"A instalação falhou ({e.Message}) e não consegui devolver tudo ao lugar ({undo.Message}). Feche o jogo e desfaça com: {RollbackCommand(plan.Package)}", e);
            }
            (record with { UndoneAt = DateTimeOffset.Now }).Save(path);
            RemoveEmptyFolders(record.CreatedFolders);
            throw new InstallException($"A instalação falhou e foi desfeita: {e.Message} Se o jogo estiver aberto, feche-o e tente de novo.", e);
        }
        (record with { FinishedAt = DateTimeOffset.Now }).Save(path);
        return path;
    }

    /// <summary>
    /// O que desfazer uma instalação faria. Os mods voltam de onde ela os deixou: de <c>~mods_disabled</c>, do nome com
    /// <c>.disabled</c> ou do zip. A cópia instalada do pacote sai de <c>~mods</c>, qualquer que seja o método: é apagada
    /// quando a pasta de saída guarda os mesmos arquivos, porque desfazer não é desativar, e vai para
    /// <c>~mods_disabled</c> quando não guarda, para não se perder. Assim <c>~mods</c> volta exatamente ao que era. No
    /// fim, saem as pastas que a instalação criou e que ficaram vazias, como a do pacote em <c>~mods</c>.
    /// </summary>
    /// <param name="deletePackage">
    /// Tira o pacote também da pasta de saída. Só vale quando ela guarda exatamente o que foi instalado
    /// (<see cref="InstallPlan.PackageFolder"/>).
    /// </param>
    public InstallPlan PlanRollback(string recordPath, bool deletePackage = false)
    {
        var record = InstallRecord.Load(recordPath);
        if (record.UndoneAt is not null) throw new InstallException($"Esta instalação já foi desfeita em {record.UndoneAt:yyyy-MM-dd HH:mm}.");
        var steps = StepsToUndo(record);
        if (steps.Count == 0) throw new InstallException("Não há nada a desfazer: nenhum dos arquivos desta instalação está onde ela os deixou.");
        if (FirstBlocked(steps) is { } blocked) throw new InstallException($"Não dá para desfazer: já existe outro arquivo em {blocked.Target}. Tire-o de lá antes.");
        var folder = PackageFolder(record);
        if (deletePackage && folder is null)
        {
            throw new InstallException("A pasta de saída não guarda mais a versão instalada deste pacote, então não há o que apagar lá. Desfaça sem apagar o pacote.");
        }
        return new InstallPlan
        {
            Package = record.Package, Steps = steps, Disabled = [record.Package], Method = DisableMethod.Move, EmptyFolders = WillBeEmpty(record.CreatedFolders, steps),
            PackageFolder = folder, PackageFiles = deletePackage ? [.. Copies(record).Select(s => s.Source)] : [],
        };
    }

    /// <param name="confirmation">O código do plano de <see cref="PlanRollback"/>.</param>
    /// <param name="deletePackage">O mesmo pedido feito ao plano.</param>
    public RollbackResult Rollback(string recordPath, string confirmation, bool deletePackage = false)
    {
        var plan = PlanRollback(recordPath, deletePackage);
        if (confirmation != plan.Code) throw new InstallException("A confirmação não corresponde a este plano. Confira o plano e confirme de novo.");
        var done = new Stack<Action>();
        try
        {
            foreach (var unit in Units(plan.Steps)) done.Push(Run(unit));
        }
        catch (Exception e) when (IsFileProblem(e))
        {
            try
            {
                foreach (var undo in done) undo();
            }
            catch (Exception again) when (IsFileProblem(again))
            {
                throw new InstallException($"Não consegui desfazer a instalação ({e.Message}) nem voltar ao que era antes ({again.Message}). Feche o jogo e tente desfazer de novo.", e);
            }
            throw new InstallException($"Não consegui desfazer a instalação, e nada mudou: {e.Message} Se o jogo estiver aberto, feche-o e tente de novo.", e);
        }
        var record = InstallRecord.Load(recordPath);
        (record with { UndoneAt = DateTimeOffset.Now }).Save(recordPath);
        var removed = RemoveEmptyFolders(record.CreatedFolders);
        // Por último: a pasta do jogo já voltou ao que era, e o que acontecer aqui não a muda.
        return new RollbackResult(removed, DeletePackage(record, plan.PackageFiles));
    }

    /// <summary>Registros das instalações feitas, da mais nova para a mais antiga. Ficam em <c>~mods_disabled</c> em todos os métodos.</summary>
    public IReadOnlyList<(string Path, InstallRecord Record)> Records() => !Directory.Exists(game.DisabledMods)
        ? []
        : [.. Directory.GetFiles(game.DisabledMods, "*" + InstallRecord.FileSuffix).Select(f => (f, InstallRecord.Load(f))).OrderByDescending(r => r.Item2.StartedAt)];

    /// <summary>
    /// O registro que o usuário indicou: o caminho de um registro, ou o nome de um pacote. Pelo nome, vale a instalação
    /// mais recente do pacote que ainda não foi desfeita, inclusive uma interrompida.
    /// </summary>
    /// <exception cref="InstallException">Não há instalação desse pacote por desfazer.</exception>
    public string FindRecord(string packageOrPath)
    {
        // Num terminal estreito, um caminho longo sai quebrado em linhas; copiado assim, a quebra entra no argumento.
        if (packageOrPath.AsSpan().IndexOfAny('\r', '\n') >= 0)
        {
            throw new InstallException("O caminho tem uma quebra de linha, que entra quando o comando é copiado em mais de uma linha. Indique a instalação pelo nome do pacote, ou rode sbmod rollback sem nada para ver as instalações feitas.");
        }
        if (packageOrPath.EndsWith(InstallRecord.FileSuffix, StringComparison.OrdinalIgnoreCase)) return Path.GetFullPath(packageOrPath);
        return Records().Where(r => r.Record.UndoneAt is null && string.Equals(r.Record.Package, packageOrPath, StringComparison.OrdinalIgnoreCase)).Select(r => r.Path).FirstOrDefault()
            ?? throw new InstallException($"Não há instalação de {packageOrPath} por desfazer. Rode sbmod rollback sem nada para ver as instalações feitas.");
    }

    /// <summary>O comando que desfaz a instalação mais recente do pacote. É curto para não ser quebrado em linhas.</summary>
    public static string RollbackCommand(string package) =>
        "sbmod rollback " + (package.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.') ? package : $"\"{package}\"");

    /// <summary>
    /// Os passos que tiram um mod. Os arquivos de um mod ficam juntos: se um dos nomes está ocupado, todos mudam de
    /// pasta, ou o zip muda de nome.
    /// </summary>
    /// <param name="hashes">O hash de cada arquivo; só o zip precisa.</param>
    private List<InstallStep> Disable(string mod, IReadOnlyList<string> files, DisableMethod method, HashSet<string> taken, IReadOnlyDictionary<string, string>? hashes)
    {
        var ordered = files.Order(StringComparer.Ordinal).ToList();
        for (var n = 1; ; n++)
        {
            List<InstallStep> steps = method switch
            {
                DisableMethod.Move => [.. ordered.Select(f => new InstallStep(StepKind.Move, mod, f, Path.Combine(Another(game.DisabledMods, n), Path.GetRelativePath(game.Mods, f)) + GameLayout.DisabledSuffix))],
                DisableMethod.Rename => [.. ordered.Select(f => new InstallStep(StepKind.Move, mod, f, Path.Combine(Another(Path.GetDirectoryName(f)!, n), Path.GetFileName(f)) + GameLayout.DisabledSuffix))],
                _ => Zip(mod, ordered, n, hashes ?? throw new InvalidOperationException("O zip precisa do hash de cada arquivo.")),
            };
            if (steps.Any(s => File.Exists(s.Target) || taken.Contains(s.Target))) continue;
            taken.UnionWith(steps.Select(s => s.Target));
            return steps;
        }
    }

    /// <summary>A pasta da n-ésima cópia de um mod desativado: a própria pasta na primeira, e uma subpasta nas outras.</summary>
    private static string Another(string folder, int n) => n == 1 ? folder : Path.Combine(folder, $"outra cópia {n}");

    /// <summary>Um zip com o nome do mod, na pasta dos arquivos dele. Os arquivos ficam na raiz do zip.</summary>
    private static List<InstallStep> Zip(string mod, IReadOnlyList<string> files, int n, IReadOnlyDictionary<string, string> hashes)
    {
        var name = mod[(mod.LastIndexOfAny(['/', '\\']) + 1)..];
        var zip = Path.Combine(CommonFolder(files), (n == 1 ? name : $"{name} ({n})") + ".zip");
        return [.. files.Select(f => new InstallStep(StepKind.Compress, mod, f, zip, hashes[f]))];
    }

    /// <summary>O hash de cada arquivo, que só o zip usa. Vem do disco, e não do cache: é com ele que o zip é conferido.</summary>
    private static async Task<IReadOnlyDictionary<string, string>?> HashesAsync(IReadOnlyList<string> files, DisableMethod method, CancellationToken cancellation)
    {
        if (method != DisableMethod.Zip) return null;
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in files) hashes[file] = await FileHasher.Instance.Sha256Async(file, cancellation);
        return hashes;
    }

    /// <summary>
    /// Os passos contrários, de trás para a frente, só para o que de fato foi feito. O que a instalação copiou sai de
    /// <c>~mods</c>: é apagado se cada arquivo continua igual ao que foi copiado e a pasta de saída ainda guarda um igual;
    /// se algum não está assim, o pacote inteiro vai para <c>~mods_disabled</c>, e nada se perde.
    /// </summary>
    private List<InstallStep> StepsToUndo(InstallRecord record)
    {
        var steps = new List<InstallStep>();
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var copies = Copies(record).Where(s => File.Exists(s.Target)).ToList();
        if (copies.All(CanDelete))
        {
            // O .pak primeiro: sem ele, o jogo já não monta o resto do pacote.
            steps.AddRange(copies.OrderBy(s => !s.Target.EndsWith(".pak", StringComparison.OrdinalIgnoreCase)).Select(s => new InstallStep(StepKind.Delete, record.Package, s.Target, s.Source, s.Sha256)));
        }
        else
        {
            steps.AddRange(Disable(record.Package, [.. copies.Select(s => s.Target)], DisableMethod.Move, taken, hashes: null));
        }
        foreach (var unit in Units(record.Steps).Reverse())
        {
            switch (unit[0].Kind)
            {
                case StepKind.Move when File.Exists(unit[0].Target):
                    steps.Add(Reversed(unit[0]));
                    break;
                case StepKind.Compress when IsOurZip(unit):
                    steps.AddRange(unit.Select(Reversed));
                    break;
            }
        }
        return steps;
    }

    private static IEnumerable<InstallStep> Copies(InstallRecord record) => record.Steps.Where(s => s.Kind == StepKind.Copy);

    /// <summary>
    /// A cópia instalada pode ser apagada sem que nada se perca: continua igual ao que foi copiado, e a pasta de saída
    /// ainda guarda um arquivo igual. Os registros de formato 1 não têm o hash, e com eles nada é apagado.
    /// </summary>
    private static bool CanDelete(InstallStep copy)
    {
        try
        {
            return copy.Sha256 is not null && Sha256(copy.Target) == copy.Sha256 && File.Exists(copy.Source) && Sha256(copy.Source) == copy.Sha256;
        }
        catch (Exception e) when (IsFileProblem(e))
        {
            return false;
        }
    }

    /// <summary>
    /// A pasta do pacote na pasta de saída, se ela ainda guarda cada arquivo que a instalação copiou, com o mesmo hash.
    /// Fica fora da pasta do jogo e tem todos os arquivos: um registro editado à mão não consegue apontar outra coisa.
    /// </summary>
    private string? PackageFolder(InstallRecord record)
    {
        var copies = Copies(record).ToList();
        if (copies.Count == 0) return null;
        var folder = Path.GetDirectoryName(copies[0].Source)!;
        if (game.Contains(folder) || copies.Any(c => !string.Equals(Path.GetDirectoryName(c.Source), folder, StringComparison.OrdinalIgnoreCase))) return null;
        try
        {
            return copies.All(c => c.Sha256 is not null && File.Exists(c.Source) && Sha256(c.Source) == c.Sha256) ? folder : null;
        }
        catch (Exception e) when (IsFileProblem(e))
        {
            return null;
        }
    }

    /// <summary>
    /// Tira o pacote da pasta de saída: cada arquivo que a instalação copiou de lá, se ainda for o mesmo, e depois a
    /// pasta, se ficou vazia. Um arquivo que mudou depois do plano, ou que o sistema não deixa apagar, fica.
    /// </summary>
    /// <param name="files">Os arquivos do plano; vazio se o usuário não pediu.</param>
    /// <returns>Os arquivos que ficaram.</returns>
    private static List<string> DeletePackage(InstallRecord record, IReadOnlyList<string> files)
    {
        var kept = new List<string>();
        if (files.Count == 0) return kept;
        foreach (var copy in Copies(record).Where(c => files.Contains(c.Source, StringComparer.OrdinalIgnoreCase)))
        {
            try
            {
                if (File.Exists(copy.Source) && Sha256(copy.Source) != copy.Sha256) kept.Add(copy.Source);
                else File.Delete(copy.Source);
            }
            catch (Exception e) when (IsFileProblem(e))
            {
                kept.Add(copy.Source);
            }
        }
        var folder = Path.GetDirectoryName(files[0])!;
        try
        {
            // Sem recursive: o sistema se recusa a apagar uma pasta que não esteja vazia.
            if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder, recursive: false);
        }
        catch (Exception e) when (IsFileProblem(e))
        {
            // Fica onde está.
        }
        return kept;
    }

    /// <summary>
    /// O zip de um passo existe e guarda exatamente os arquivos que a instalação pôs nele, com o mesmo hash. Um zip que
    /// o usuário pôs com o mesmo nome depois do plano não é dela, e nada é feito com ele.
    /// </summary>
    private static bool IsOurZip(IReadOnlyList<InstallStep> unit)
    {
        var zip = unit[0].Target;
        if (!File.Exists(zip)) return false;
        try
        {
            Check(zip, zip, unit);
            return true;
        }
        catch (Exception e) when (IsFileProblem(e))
        {
            return false;
        }
    }

    /// <summary>
    /// As pastas que os passos vão criar: as que ainda faltam no caminho de cada destino, dentro de <c>~mods</c> ou de
    /// <c>~mods_disabled</c>. É calculado antes do primeiro passo, então uma pasta que já existia nunca entra.
    /// </summary>
    private List<string> FoldersCreatedBy(IReadOnlyList<InstallStep> steps)
    {
        var missing = new List<string>();
        foreach (var step in steps)
        {
            for (var folder = Path.GetDirectoryName(step.Target); folder is not null && IsBelowModFolders(folder) && !Directory.Exists(folder); folder = Path.GetDirectoryName(folder))
            {
                if (!missing.Contains(folder, StringComparer.OrdinalIgnoreCase)) missing.Add(folder);
            }
        }
        return missing;
    }

    /// <summary>
    /// As pastas criadas pela instalação que vão ficar vazias depois dos passos: tudo o que está nelas sai, nada entra,
    /// e cada subpasta também vai ficar vazia.
    /// </summary>
    private List<string> WillBeEmpty(IReadOnlyList<string>? created, IReadOnlyList<InstallStep> steps)
    {
        var leaving = steps.Select(s => s.Source).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var empty = new List<string>();
        foreach (var folder in Deepest(created))
        {
            if (!Directory.Exists(folder)) continue;
            var staying = Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Where(f => !leaving.Contains(f));
            var subfolders = Directory.GetDirectories(folder, "*", SearchOption.AllDirectories);
            if (!staying.Any() && !steps.Any(s => GameLayout.IsIn(folder, s.Target)) && subfolders.All(d => empty.Contains(d, StringComparer.OrdinalIgnoreCase))) empty.Add(folder);
        }
        return empty;
    }

    /// <summary>
    /// Tira as pastas que a instalação criou e que estão vazias, da mais funda para a mais rasa. Uma pasta com qualquer
    /// coisa dentro fica. Uma pasta que não sai não desfaz o que já foi feito: ela só fica onde está, sem atrapalhar o jogo.
    /// </summary>
    /// <returns>As pastas que saíram.</returns>
    private List<string> RemoveEmptyFolders(IReadOnlyList<string>? created)
    {
        var removed = new List<string>();
        foreach (var folder in Deepest(created))
        {
            if (!Directory.Exists(folder) || Directory.EnumerateFileSystemEntries(folder).Any()) continue;
            try
            {
                // Sem recursive: o sistema se recusa a apagar uma pasta que não esteja vazia.
                Directory.Delete(folder, recursive: false);
                removed.Add(folder);
            }
            catch (Exception e) when (IsFileProblem(e))
            {
                // Fica onde está.
            }
        }
        return removed;
    }

    /// <summary>
    /// Das pastas dadas, só as que ficam dentro de <c>~mods</c> ou de <c>~mods_disabled</c>, da mais funda para a mais
    /// rasa. Um registro editado à mão não consegue apontar outra pasta.
    /// </summary>
    private IEnumerable<string> Deepest(IReadOnlyList<string>? folders) =>
        (folders ?? []).Where(IsBelowModFolders).OrderByDescending(f => f.Count(c => c is '/' or '\\')).ThenBy(f => f, StringComparer.Ordinal);

    /// <summary>Dentro de <c>~mods</c> ou de <c>~mods_disabled</c>, e não uma delas.</summary>
    private bool IsBelowModFolders(string folder) =>
        (GameLayout.IsIn(game.Mods, folder) && !GameLayout.IsIn(folder, game.Mods)) || (GameLayout.IsIn(game.DisabledMods, folder) && !GameLayout.IsIn(folder, game.DisabledMods));

    /// <summary>
    /// O primeiro passo cujo destino já tem outra coisa. Um destino que um passo anterior do plano esvazia não conta: ao
    /// desfazer uma reinstalação, a cópia nova do pacote sai antes de a anterior voltar para o mesmo lugar.
    /// </summary>
    private static InstallStep? FirstBlocked(IReadOnlyList<InstallStep> steps)
    {
        var vacated = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var step in steps)
        {
            if (!vacated.Contains(step.Target) && IsBlocked(step)) return step;
            // Uma cópia deixa o original onde está; os outros passos tiram o arquivo de origem do lugar.
            if (step.Kind != StepKind.Copy) vacated.Add(step.Source);
        }
        return null;
    }

    /// <summary>
    /// O destino já tem outra coisa. Um arquivo que já voltou do zip, igual ao que saiu, não atrapalha, e apagar não
    /// escreve nada.
    /// </summary>
    private static bool IsBlocked(InstallStep step) => step.Kind switch
    {
        StepKind.Extract => File.Exists(step.Target) && Sha256(step.Target) != step.Sha256,
        StepKind.Delete => false,
        _ => File.Exists(step.Target),
    };

    /// <summary>Faz um passo, ou todos os passos de um mesmo zip, e devolve o que o desfaz.</summary>
    private static Action Run(IReadOnlyList<InstallStep> unit)
    {
        var step = unit[0];
        switch (step.Kind)
        {
            case StepKind.Copy:
                Directory.CreateDirectory(Path.GetDirectoryName(step.Target)!);
                File.Copy(step.Source, step.Target, overwrite: false);
                // Numa instalação que falha, quem tira a cópia é StepsToUndo, que só a apaga se a pasta de saída tiver uma igual.
                return () => { };
            case StepKind.Move:
                Move(step.Source, step.Target);
                return () => Move(step.Target, step.Source);
            case StepKind.Compress:
                Compress(unit);
                return () => Extract([.. unit.Select(Reversed)]);
            case StepKind.Delete:
                Delete(step);
                return () => Restore(step);
            default:
                var created = Extract(unit).ToHashSet(StringComparer.Ordinal);
                return () => Compress([.. unit.Select(Reversed)], created);
        }
    }

    /// <summary>
    /// Apaga a cópia instalada, depois de conferir de novo que ela é o arquivo que a instalação copiou e que a pasta de
    /// saída ainda guarda um igual.
    /// </summary>
    private static void Delete(InstallStep step)
    {
        if (Sha256(step.Source) != step.Sha256) throw new IOException($"{step.Source} mudou depois do plano; nada foi apagado.");
        if (!File.Exists(step.Target) || Sha256(step.Target) != step.Sha256) throw new IOException($"{step.Target} mudou depois do plano; nada foi apagado.");
        File.Delete(step.Source);
    }

    /// <summary>Põe de volta uma cópia apagada, a partir do arquivo igual da pasta de saída, com o hash conferido.</summary>
    private static void Restore(InstallStep step)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(step.Source)!);
        var temp = step.Source + TempSuffix;
        try
        {
            File.Copy(step.Target, temp, overwrite: true);
            if (Sha256(temp) != step.Sha256) throw new IOException($"{step.Target} não é mais o arquivo que foi instalado.");
            File.Move(temp, step.Source, overwrite: false);
        }
        finally
        {
            File.Delete(temp);
        }
    }

    private static void Move(string source, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        // Nunca passa por cima de um arquivo que já exista.
        File.Move(source, target, overwrite: false);
    }

    /// <summary>
    /// Põe os arquivos num zip novo, relê o zip e confere o hash de cada um; só então os originais saem. Se algo falhar,
    /// os originais ficam, ou voltam do zip, e o zip não fica.
    /// </summary>
    /// <param name="remove">Os arquivos que saem depois da conferência; nulo = todos.</param>
    private static void Compress(IReadOnlyList<InstallStep> unit, IReadOnlySet<string>? remove = null)
    {
        var zip = unit[0].Target;
        if (File.Exists(zip)) throw new IOException($"Já existe {zip}.");
        var temp = zip + TempSuffix;
        try
        {
            // Um zip pela metade, de uma tentativa interrompida: os arquivos dele continuam no lugar.
            File.Delete(temp);
            using (var archive = ZipFile.Open(temp, ZipArchiveMode.Create))
            {
                foreach (var step in unit) archive.CreateEntryFromFile(step.Source, EntryName(zip, step.Source), CompressionLevel.Fastest);
            }
            Check(temp, zip, unit);
            File.Move(temp, zip, overwrite: false);
        }
        finally
        {
            File.Delete(temp);
        }

        try
        {
            // O .pak primeiro: sem ele, o jogo já não monta o resto do mod.
            foreach (var step in unit.Where(s => remove?.Contains(s.Source) ?? true).OrderBy(s => !s.Source.EndsWith(".pak", StringComparison.OrdinalIgnoreCase)))
            {
                File.Delete(step.Source);
            }
        }
        catch (Exception e) when (IsFileProblem(e))
        {
            // O que já saiu volta do zip, conferido, e o zip sai: tudo fica como estava.
            Extract([.. unit.Select(Reversed)]);
            throw;
        }
    }

    /// <summary>
    /// Põe de volta cada arquivo do zip que falta, com o hash conferido; só então o zip sai. Um arquivo que já está no
    /// lugar, igual ao que saiu, fica como está. Se algo falhar, o zip fica, e o que foi tirado dele agora sai de novo.
    /// </summary>
    /// <returns>Os arquivos postos de volta.</returns>
    private static List<string> Extract(IReadOnlyList<InstallStep> unit)
    {
        var zip = unit[0].Source;
        var created = new List<string>();
        try
        {
            using (var archive = ZipFile.OpenRead(zip))
            {
                // O zip tem de ser exatamente o que a instalação fez: os mesmos arquivos, e nada mais.
                var names = unit.Select(s => EntryName(zip, s.Target)).ToHashSet(StringComparer.Ordinal);
                if (archive.Entries.Count != names.Count || archive.Entries.Any(e => !names.Contains(e.FullName))) throw new IOException($"{zip} não é o zip que a instalação fez; ele fica onde está.");
                foreach (var step in unit)
                {
                    var name = EntryName(zip, step.Target);
                    var entry = archive.GetEntry(name)!;
                    if (File.Exists(step.Target))
                    {
                        if (Sha256(step.Target) != step.Sha256) throw new IOException($"Já existe outro arquivo em {step.Target}.");
                        // Já está no lugar. Antes de o zip sair, falta conferir que ele guarda o mesmo arquivo.
                        if (Sha256(entry) != step.Sha256) throw new IOException($"{name}, em {zip}, não é o arquivo que saiu; o zip fica onde está.");
                        continue;
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(step.Target)!);
                    var temp = step.Target + TempSuffix;
                    try
                    {
                        entry.ExtractToFile(temp, overwrite: true);
                        if (Sha256(temp) != step.Sha256) throw new IOException($"{name}, em {zip}, não é o arquivo que saiu.");
                        File.Move(temp, step.Target, overwrite: false);
                    }
                    finally
                    {
                        File.Delete(temp);
                    }
                    created.Add(step.Target);
                }
            }
            File.Delete(zip);
        }
        catch (Exception e) when (IsFileProblem(e))
        {
            // Os mesmos bytes continuam no zip, que fica.
            foreach (var file in created) File.Delete(file);
            throw;
        }
        return created;
    }

    /// <summary>Relê o zip e confere que cada arquivo está lá, com o hash do plano, e que não há mais nada.</summary>
    private static void Check(string path, string zip, IReadOnlyList<InstallStep> unit)
    {
        var expected = unit.ToDictionary(s => EntryName(zip, s.Source), s => s.Sha256 ?? throw new InvalidOperationException($"Falta o hash de {s.Source}."), StringComparer.Ordinal);
        using var archive = ZipFile.OpenRead(path);
        if (archive.Entries.Count != expected.Count) throw new IOException($"O zip {zip} não saiu com os {expected.Count} arquivos do mod; nada foi apagado.");
        foreach (var entry in archive.Entries)
        {
            if (!expected.TryGetValue(entry.FullName, out var hash) || Sha256(entry) != hash)
            {
                throw new IOException($"{entry.FullName}, no zip {zip}, não confere com o arquivo do plano; nada foi apagado.");
            }
        }
    }

    /// <summary>Cada passo sozinho, menos os de um mesmo zip, que andam juntos.</summary>
    private static IEnumerable<IReadOnlyList<InstallStep>> Units(IReadOnlyList<InstallStep> steps)
    {
        for (var i = 0; i < steps.Count;)
        {
            var zip = ZipOf(steps[i]);
            var end = i + 1;
            while (zip is not null && end < steps.Count && steps[end].Kind == steps[i].Kind && string.Equals(ZipOf(steps[end]), zip, StringComparison.OrdinalIgnoreCase)) end++;
            yield return [.. steps.Skip(i).Take(end - i)];
            i = end;
        }
    }

    private static string? ZipOf(InstallStep step) => step.Kind switch
    {
        StepKind.Compress => step.Target,
        StepKind.Extract => step.Source,
        _ => null,
    };

    /// <summary>O passo que desfaz este: o mesmo arquivo, no sentido contrário.</summary>
    private static InstallStep Reversed(InstallStep step) => step with
    {
        Kind = step.Kind switch
        {
            StepKind.Compress => StepKind.Extract,
            StepKind.Extract => StepKind.Compress,
            var kind => kind,
        },
        Source = step.Target,
        Target = step.Source,
    };

    /// <summary>O nome de um arquivo dentro do zip: o caminho a partir da pasta do zip.</summary>
    private static string EntryName(string zip, string file) => Path.GetRelativePath(Path.GetDirectoryName(zip)!, file).Replace('\\', '/');

    private static string CommonFolder(IReadOnlyList<string> files)
    {
        var folder = Path.GetDirectoryName(files[0])!;
        while (!files.All(f => GameLayout.IsIn(folder, f))) folder = Path.GetDirectoryName(folder)!;
        return folder;
    }

    /// <summary>O arquivo ainda vale no jogo: não ganhou <c>.disabled</c> no nome nem é um zip.</summary>
    private static bool IsActive(string file) =>
        !GameLayout.IsDisabledName(file) && !GameLayout.IsArchive(file) && !file.EndsWith(TempSuffix, StringComparison.OrdinalIgnoreCase);

    private static string Sha256(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    private static string Sha256(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    private static bool IsFileProblem(Exception e) => e is IOException or UnauthorizedAccessException or InvalidDataException;

    private static string Free(string path, HashSet<string> taken)
    {
        var candidate = path;
        for (var n = 2; File.Exists(candidate) || taken.Contains(candidate); n++) candidate = $"{path[..^InstallRecord.FileSuffix.Length]} ({n}){InstallRecord.FileSuffix}";
        return candidate;
    }
}

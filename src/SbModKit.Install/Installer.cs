using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using SbModKit.Core;
using SbModKit.Core.Domain;

namespace SbModKit.Install;

/// <summary>
/// Põe um pacote em <c>~mods</c> e tira os mods que ele substitui, ou instala mods baixados (<see cref="PlanDownloadAsync"/>). É a única classe que escreve na pasta do jogo.
/// Regras da §4.2: só age com a confirmação do plano, e nunca apaga. Um mod que sai de <c>~mods</c> vai para
/// <c>~mods_disabled</c>, ganha <c>.disabled</c> no nome ou vira um zip, conforme o <see cref="DisableMethod"/>.
/// <c>~mods_disabled</c> é só para mods desativados: nada mais vai para lá. As exceções ao "nunca apagar" foram pedidas
/// pelo usuário. A do zip: um arquivo só sai depois que está num zip relido e conferido, e um zip só sai depois que
/// todos os arquivos dele estão de volta, conferidos. A das pastas que ficaram vazias: ao instalar, saem as dos mods que
/// saíram de <c>~mods</c>, e desfazer as cria de novo; ao desfazer, as que a própria instalação criou. A do pacote: ao
/// desfazer, a cópia instalada é apagada, e, numa reinstalação, a versão anterior também, porque reinstalar não é
/// desativar. Nos dois casos, o usuário pode mandar antes uma cópia para uma pasta que escolher, e o plano avisa quando
/// não há outra igual. A pedido, o pacote sai também da pasta de saída. A do mod que o usuário manda apagar
/// (<see cref="PlanDelete"/>), com o mesmo aviso e a mesma oferta. Trocar de perfil (<see cref="PlanSwitch"/>) só move
/// arquivos; se o usuário mandou buscar nos downloads os mods que faltavam, copia-os, e desfazer apaga só essas cópias,
/// enquanto o arquivo baixado ainda as guarda.
/// </summary>
/// <param name="recordsFolder">Onde ficam os registros das instalações, fora da pasta do jogo.</param>
public sealed partial class Installer(GameLayout game, IFileHasher hasher, string recordsFolder)
{
    /// <summary>
    /// Final de um arquivo que ainda está sendo escrito, ou que vai ser apagado no fim. O jogo não o lê, e ele some antes
    /// de o passo, ou a instalação, terminar.
    /// </summary>
    public const string TempSuffix = ".sbmodkit-tmp";

    /// <summary>
    /// O nome que um arquivo ganha quando vai ser apagado no fim. O jogo não o lê, e o hash no nome o distingue do
    /// arquivo temporário de uma cópia para o mesmo lugar e de outra versão escondida ali.
    /// </summary>
    public static string HiddenPath(string file, string? sha256) => $"{file}.{(sha256 is { Length: >= 12 } ? sha256[..12] : "apagar")}{TempSuffix}";

    /// <summary>O que <see cref="IsKnown"/> já conferiu: o arquivo, o tamanho, a data e o que se esperava dele.</summary>
    private readonly ConcurrentDictionary<(string File, long Length, DateTime Written, string? Expected), bool> _known = [];

    /// <summary>Monta o plano sem tocar em nada.</summary>
    /// <param name="packageDirectory">Pasta do pacote gerado, com o manifesto.</param>
    /// <param name="disable">Mods instalados que devem sair.</param>
    /// <param name="method">Como eles deixam de valer.</param>
    /// <param name="backupFolder">
    /// Pasta, fora do jogo, para onde vai a versão do pacote que já está instalada, antes de ela ser apagada; nula para
    /// não guardá-la.
    /// </param>
    /// <param name="name">O nome que o usuário deu ao pacote, que é o da pasta dele; nulo se nenhum.</param>
    /// <param name="destination">
    /// Onde o pacote vai estar quando o plano for executado, se ainda não está lá: é de onde os passos o copiam. O que há
    /// hoje nessa pasta com o nome dele vai dar lugar a ele, e não conta como cópia de nada. Nulo se ele já está no lugar.
    /// </param>
    public async Task<InstallPlan> PlanAsync(
        string packageDirectory, BuildManifest manifest, IReadOnlyList<ModPackage> disable, DisableMethod method = DisableMethod.Move, string? backupFolder = null,
        CancellationToken cancellation = default, string? name = null, string? destination = null)
    {
        destination ??= packageDirectory;
        game.EnsureOutside(packageDirectory);
        game.EnsureOutside(destination);
        EnsureNoInterruptedSwitch();
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var output in manifest.Outputs)
        {
            var file = Path.Combine(packageDirectory, output.Name);
            if (!File.Exists(file)) throw new InstallException(Tr($"{file} is missing. Build the package again."));
            if (await hasher.Sha256Async(file, cancellation) != output.Sha256) throw new InstallException(Tr($"{file} isn't the file that the manifest describes. Build the package again."));
            hashes[output.Name] = output.Sha256;
        }
        hashes[BuildManifest.FileName] = await FileHasher.Instance.Sha256Async(Path.Combine(packageDirectory, BuildManifest.FileName), cancellation);

        var folder = FolderOf(manifest.Package, name ?? manifest.Package);
        var previous = InstalledFiles(folder, manifest.Package);
        // A versão instalada do próprio pacote não é um mod a desativar, ainda que venha na lista: pedida pelo usuário, ou
        // porque o pacote novo é uma edição dela. Ela sai como versão anterior, mais abaixo.
        disable = [.. disable.Where(m => m.Files.Count == 0 || !m.Files.All(f => previous.Contains(f, StringComparer.OrdinalIgnoreCase)))];

        var steps = new List<InstallStep>();
        // Os nomes já usados por este plano também contam como ocupados.
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var mod in disable)
        {
            if (mod.Files.Any(f => !GameLayout.IsIn(game.Mods, f))) throw new InstallException(Tr($"{mod.Id} isn't in {game.Mods}, so there's nothing to remove."));
            var leaving = FilesLeaving(mod, method);
            steps.AddRange(Disable(mod.Id, leaving, method, taken, await HashesAsync(leaving, method, cancellation)));
        }

        var files = manifest.Outputs.Select(o => o.Name).Append(BuildManifest.FileName).ToList();
        // Uma versão anterior do mesmo pacote é apagada de ~mods: reinstalar não é desativar, e ~mods_disabled é só para
        // mods desativados. Antes, se o usuário pediu, ela vai para a pasta que ele escolheu; se não há outra igual em
        // lugar nenhum, o plano avisa. O que já foi desativado ali fica como está.
        var backup = backupFolder is not null && previous.Count > 0 ? BackupDirectory(backupFolder, manifest.Package, destination) : null;
        var from = InstalledFrom(manifest.Package);
        // O que a versão nova traz igual também não se perde.
        var installed = previous.Select(f =>
        {
            var arriving = Path.Combine(packageDirectory, Path.GetFileName(f));
            var source = from.GetValueOrDefault(f);
            var (file, hash, elsewhere) = Current(f, source is not null && IsSameFolder(Path.GetDirectoryName(source)!, destination) ? null : source, arriving);
            return (File: file, Hash: hash, Elsewhere: elsewhere == arriving ? Path.Combine(destination, Path.GetFileName(f)) : elsewhere);
        }).ToList();
        var (replaced, unique) = Remove(manifest.Package, folder, installed, backup);
        steps.AddRange(replaced);
        // O .utoc por último: sem ele, o jogo não carrega um pacote pela metade.
        steps.AddRange(files.OrderBy(f => f.EndsWith(".utoc", StringComparison.OrdinalIgnoreCase)).Select(f => new InstallStep(StepKind.Copy, manifest.Package, Path.Combine(destination, f), Path.Combine(folder, f), hashes[f])));
        return new InstallPlan
        {
            Package = manifest.Package, Folder = InMods(folder), Steps = steps, Disabled = [.. disable.Select(m => m.Id)], Method = method, EmptyFolders = WillBeEmpty(FoldersLeftBy(steps), steps),
            UniqueFiles = unique, BackupFolder = backup is null ? null : Path.GetFullPath(backupFolder!), BackupDirectory = backup,
            IsSameVersion = installed.Where(f => IsForGame(f.File)).Select(f => $"{Path.GetFileName(f.File).ToUpperInvariant()}|{f.Hash}").ToHashSet().SetEquals(manifest.Outputs.Select(o => $"{o.Name.ToUpperInvariant()}|{o.Sha256}")),
        };
    }

    /// <summary>
    /// Os arquivos do pacote que estão na pasta dele em <c>~mods</c>: os que têm o nome dele e o manifesto, se não é o de
    /// outro pacote. Outra coisa que o usuário tenha posto ali não é do pacote, e fica onde está.
    /// </summary>
    private static List<string> InstalledFiles(string folder, string package) => Directory.Exists(folder)
        ? [.. Directory.GetFiles(folder).Where(f => IsActive(f) && (!IsForGame(f) ? (PackageOf(f) ?? package).Equals(package, StringComparison.OrdinalIgnoreCase) : Path.GetFileNameWithoutExtension(f).Equals(package, StringComparison.OrdinalIgnoreCase)))]
        : [];

    /// <summary>O jogo lê este arquivo do pacote. O manifesto é o único que só o SBModKit lê.</summary>
    private static bool IsForGame(string file) => !Path.GetFileName(file).Equals(BuildManifest.FileName, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// De onde veio cada arquivo da versão do pacote que está instalada agora, segundo a instalação dela que ainda não
    /// foi desfeita: o caminho em <c>~mods</c> e o arquivo copiado.
    /// </summary>
    private Dictionary<string, string> InstalledFrom(string package) =>
        Records().Where(r => r.Record is { UndoneAt: null, Archive: null } && string.Equals(r.Record.Package, package, StringComparison.OrdinalIgnoreCase)).Select(r => Located(r.Record)).FirstOrDefault() is { } record
            ? Copies(record).GroupBy(s => s.Target, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Source, StringComparer.OrdinalIgnoreCase)
            : new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Um arquivo instalado, o hash dele agora e, se houver, um arquivo igual fora do jogo.</summary>
    /// <param name="candidates">Onde pode haver um igual, como o arquivo de que ele foi copiado.</param>
    private static (string File, string Hash, string? Elsewhere) Current(string file, params IEnumerable<string?> candidates)
    {
        var hash = Sha256(file);
        return (file, hash, candidates.FirstOrDefault(c => c is not null && IsSame(c, hash)));
    }

    /// <summary>
    /// Os passos que tiram de <c>~mods</c> os arquivos de um pacote: antes, se o usuário pediu, a cópia para a pasta que
    /// ele escolheu; depois, apagar. Cada passo que apaga diz onde fica um arquivo igual, se houver.
    /// </summary>
    /// <param name="folder">A pasta do pacote em <c>~mods</c>; a cópia repete o que está dentro dela.</param>
    /// <param name="stays">
    /// Os que vão para a cópia, mas não saem de <c>~mods</c>: ao desfazer uma reinstalação, os que a versão anterior tem
    /// iguais. A cópia leva o pacote inteiro.
    /// </param>
    /// <returns>
    /// Os passos, e os arquivos que saem e não existem iguais em nenhum outro lugar. Só o manifesto não conta: o jogo não o
    /// lê, e ele muda a cada vez que o pacote é gerado, mesmo que nada mais mude.
    /// </returns>
    private static (List<InstallStep> Steps, List<string> Unique) Remove(
        string package, string folder, IReadOnlyList<(string File, string Hash, string? Elsewhere)> files, string? backup, IReadOnlySet<string>? stays = null)
    {
        // O .pak primeiro: sem ele, o jogo já não monta o resto do pacote.
        var ordered = files.OrderBy(f => !f.File.EndsWith(".pak", StringComparison.OrdinalIgnoreCase)).ToList();
        string KeptAt((string File, string Hash, string? Elsewhere) f) => backup is not null ? Path.Combine(backup, Path.GetRelativePath(folder, f.File)) : f.Elsewhere ?? "";
        var steps = new List<InstallStep>();
        if (backup is not null) steps.AddRange(ordered.Select(f => new InstallStep(StepKind.Copy, package, f.File, KeptAt(f), f.Hash)));
        var leaving = ordered.Where(f => stays is null || !stays.Contains(f.File)).ToList();
        steps.AddRange(leaving.Select(f => new InstallStep(StepKind.Delete, package, f.File, KeptAt(f), f.Hash)));
        var unique = leaving.Where(f => f.Elsewhere is null).Select(f => f.File).ToList();
        return (steps, backup is null && unique.Any(IsForGame) ? unique : []);
    }

    /// <summary>Executa o plano. Se algo falhar no meio, devolve tudo ao lugar.</summary>
    /// <param name="confirmation">O código do plano (<see cref="InstallPlan.Code"/>), dado pelo usuário.</param>
    /// <returns>Caminho do registro, com que a instalação pode ser desfeita.</returns>
    public string Execute(InstallPlan plan, string confirmation)
    {
        if (confirmation != plan.Code) throw new InstallException(Tr("The confirmation doesn't match this plan. Check the plan and confirm again."));
        var started = DateTimeOffset.Now;
        Directory.CreateDirectory(recordsFolder);
        var path = Free(Path.Combine(recordsFolder, $"{started.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture)} {plan.Package}"), InstallRecord.FileSuffix);
        var record = new InstallRecord
        {
            Package = plan.Package, StartedAt = started, Disabled = plan.Disabled, Steps = plan.Steps, Method = plan.Method, CreatedFolders = FoldersCreatedBy(plan.Steps),
            Archive = plan.Archive, ArchiveSha256 = plan.ArchiveSha256,
        };
        // Antes do primeiro passo: se a energia cair no meio, o registro diz o que desfazer.
        record.Save(path);
        if (RunAll(plan.Steps) is ({ } e, var stuck))
        {
            if (stuck is not null) throw new InstallException(Tr($"The installation failed ({e.Message}), and not everything could be put back ({stuck.Message}). Close the game and undo it with: {RollbackCommand(plan.Package)}"), e);
            (record with { UndoneAt = DateTimeOffset.Now }).Save(path);
            RemoveEmptyFolders(record.CreatedFolders);
            RemoveIfEmpty(plan.BackupDirectory);
            throw new InstallException(Tr($"The installation failed and was undone: {e.Message} If the game is open, close it and try again."), e);
        }
        // Só agora sai de vez a versão anterior do pacote, que até aqui estava escondida, e saem as pastas que os mods
        // deixaram vazias: até aqui, uma falha ainda os traria de volta para elas.
        FinishDeletes(plan.Steps);
        RemoveEmptyFolders(plan.EmptyFolders);
        (record with { FinishedAt = DateTimeOffset.Now }).Save(path);
        return path;
    }

    /// <summary>
    /// O que desfazer uma instalação faria. Os mods voltam de onde ela os deixou: de <c>~mods_disabled</c>, do nome com
    /// <c>.disabled</c> ou do zip. A cópia instalada do pacote é apagada de <c>~mods</c>, qualquer que seja o método,
    /// porque desfazer não é desativar; nada dela vai para <c>~mods_disabled</c>. Se ela não existe igual em nenhum outro
    /// lugar, o plano diz quais arquivos (<see cref="InstallPlan.UniqueFiles"/>), e o usuário pode pedir que uma cópia
    /// seja guardada antes. Numa reinstalação, a versão anterior volta inteira da cópia que ficou dela, e o que ela tem
    /// igual à versão nova, como o .pak, fica onde está. Se falta a cópia de algum arquivo de jogo dela, nada dela volta, o
    /// pacote sai do jogo, e o plano diz o que falta (<see cref="InstallPlan.MissingFiles"/>). O manifesto, que o jogo não
    /// lê, não impede nada: sem a cópia dele, ela volta sem ele, e, se os arquivos de jogo são os mesmos, fica o de agora.
    /// No fim, saem as pastas que a instalação criou e que ficaram vazias, como a do pacote em <c>~mods</c>.
    /// </summary>
    /// <param name="deletePackage">
    /// Tira o pacote também da pasta de saída. Só vale quando ela guarda exatamente o que foi instalado
    /// (<see cref="InstallPlan.PackageFolder"/>).
    /// </param>
    /// <param name="backupFolder">Pasta, fora do jogo, em que uma cópia da versão instalada fica antes de ela ser apagada.</param>
    public InstallPlan PlanRollback(string recordPath, bool deletePackage = false, string? backupFolder = null)
    {
        var record = InstallRecord.Load(recordPath);
        if (record.UndoneAt is not null) throw new InstallException(Tr($"This installation was already undone on {record.UndoneAt:yyyy-MM-dd HH:mm}."));
        EnsureNoInterruptedSwitch();
        // Um registro editado à mão não consegue apontar outra pasta.
        if (record.Archive is not null && Copies(record).Any(s => !IsDownloadPlace(s.Target))) throw new InstallException(Tr($"{recordPath} points outside the mod folders."));
        record = Located(record);
        if (FindSwitchedOff(record) is var (mod, off))
        {
            if (record.Archive is not null) throw new InstallException(Tr($"{mod[(mod.LastIndexOf('/') + 1)..]}, from this installation, is off, in {off}. Undoing now would leave it stranded there. Turn it on first, or go back to a profile where it's on."));
            throw new InstallException(Tr($"{record.Package} is off, in {off}. Undoing now would bring back the mods that the installation removed and leave the package stranded there. Turn it on first, or go back to a profile where it's on."));
        }
        var backup = backupFolder is null ? null : BackupDirectory(backupFolder, record.Package);
        var (steps, unique, missing, isSame) = StepsToUndo(record, backup);
        if (FindRefusal(steps, isSame) is { } refusal) throw new InstallException(refusal);
        // Se o pacote continua no jogo, apagá-lo da pasta de saída não faz parte de desfazer.
        var folder = isSame ? null : PackageFolder(record);
        if (deletePackage && folder is null)
        {
            if (record.Archive is not null) throw new InstallException(Tr("This installation came from a downloaded file, not from a package: nothing in the downloads folder is deleted. Undo it without deleting the package."));
            throw new InstallException(isSame
                ? Tr("The package stays in the game, because the previous version has the same game files. Undo it without deleting the package from the output folder.")
                : Tr("The output folder no longer has the installed version of this package, so there's nothing to delete there. Undo it without deleting the package."));
        }
        return new InstallPlan
        {
            Package = record.Package, Steps = steps, Disabled = [record.Package], Method = DisableMethod.Move, IsUndo = true, IsSameVersion = isSame, EmptyFolders = WillBeEmpty(FoldersToRemove(record), steps),
            PackageFolder = folder, PackageFiles = deletePackage ? [.. Copies(record).Select(s => s.Source)] : [],
            UniqueFiles = unique, MissingFiles = missing, BackupFolder = backupFolder is null ? null : Path.GetFullPath(backupFolder), BackupDirectory = backup,
            Archive = record.Archive, ArchiveSha256 = record.ArchiveSha256,
        };
    }

    /// <param name="confirmation">O código do plano de <see cref="PlanRollback"/>.</param>
    /// <param name="deletePackage">O mesmo pedido feito ao plano.</param>
    /// <param name="backupFolder">A mesma pasta dada ao plano.</param>
    public RollbackResult Rollback(string recordPath, string confirmation, bool deletePackage = false, string? backupFolder = null)
    {
        var plan = PlanRollback(recordPath, deletePackage, backupFolder);
        if (confirmation != plan.Code) throw new InstallException(Tr("The confirmation doesn't match this plan. Check the plan and confirm again."));
        var record = InstallRecord.Load(recordPath);
        var leaving = FoldersToRemove(Located(record));
        // A pasta de um mod que volta, se a instalação a tirou.
        var created = FoldersCreatedBy(plan.Steps);
        if (RunAll(plan.Steps) is ({ } e, var stuck))
        {
            if (stuck is not null) throw new InstallException(Tr($"Couldn't undo the installation ({e.Message}) or go back to how things were before ({stuck.Message}). Close the game and try to undo it again."), e);
            RemoveEmptyFolders(created);
            RemoveIfEmpty(plan.BackupDirectory);
            throw new InstallException(Tr($"Couldn't undo the installation, and nothing changed: {e.Message} If the game is open, close it and try again."), e);
        }
        (record with { UndoneAt = DateTimeOffset.Now, UndoSteps = plan.Steps }).Save(recordPath);
        var undeleted = FinishDeletes(plan.Steps);
        var removed = RemoveEmptyFolders(leaving);
        // Por último: a pasta do jogo já voltou ao que era, e o que acontecer aqui não a muda.
        undeleted.AddRange(DeletePackage(record, plan.PackageFiles));
        return new RollbackResult(removed, undeleted);
    }

    /// <summary>
    /// Registros das instalações feitas neste jogo, da mais nova para a mais antiga. Ficam na pasta de registros do
    /// programa; os das versões anteriores, que ficavam em <c>~mods_disabled</c>, continuam sendo lidos.
    /// </summary>
    public IReadOnlyList<(string Path, InstallRecord Record)> Records()
    {
        var found = new List<(string Path, InstallRecord Record)>();
        // A pasta de registros é uma só, mesmo que o usuário tenha o jogo em mais de um lugar.
        if (Directory.Exists(recordsFolder)) found.AddRange(Load(recordsFolder).Where(r => r.Record.Steps.Any(s => s.Target.Length > 0 && game.Contains(s.Target))));
        if (Directory.Exists(game.DisabledMods)) found.AddRange(Load(game.DisabledMods));
        return [.. found.OrderByDescending(r => r.Record.StartedAt)];

        static IEnumerable<(string Path, InstallRecord Record)> Load(string folder) =>
            Directory.GetFiles(folder, "*" + InstallRecord.FileSuffix).Select(f => (f, InstallRecord.Load(f)));
    }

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
            throw new InstallException(Tr("The path has a line break, which gets in when the command is copied across more than one line. Give the package name instead, or run sbmod rollback on its own to see the installations made."));
        }
        if (packageOrPath.EndsWith(InstallRecord.FileSuffix, StringComparison.OrdinalIgnoreCase)) return Path.GetFullPath(packageOrPath);
        return Records().Where(r => r.Record.UndoneAt is null && string.Equals(r.Record.Package, packageOrPath, StringComparison.OrdinalIgnoreCase)).Select(r => r.Path).FirstOrDefault()
            ?? throw new InstallException(Tr($"There's no installation of {packageOrPath} left to undo. Run sbmod rollback on its own to see the installations made."));
    }

    /// <summary>O comando que desfaz a instalação mais recente do pacote. É curto para não ser quebrado em linhas.</summary>
    public static string RollbackCommand(string package) =>
        "sbmod rollback " + (package.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.') ? package : $"\"{package}\"");

    /// <summary>
    /// Os arquivos que saem com um mod desativado: os dele e, se ele é um pacote do SBModKit, o manifesto. Sozinho em
    /// <c>~mods</c>, o manifesto faria o pacote parecer instalado, e a pasta dele não sairia. Renomeando, um manifesto que
    /// já tem <c>.disabled</c> no nome fica como está.
    /// </summary>
    private static IReadOnlyList<string> FilesLeaving(ModPackage mod, DisableMethod method) =>
        ManifestOf(mod, File.Exists) is { } manifest && !(method == DisableMethod.Rename && GameLayout.IsDisabledName(manifest)) && !mod.Files.Contains(manifest, StringComparer.OrdinalIgnoreCase)
            ? [.. mod.Files, manifest]
            : mod.Files;

    /// <summary>
    /// Os passos que tiram um mod. Os arquivos de um mod ficam juntos: se um dos nomes está ocupado, todos mudam de
    /// pasta, ou o zip muda de nome.
    /// </summary>
    /// <param name="hashes">O hash de cada arquivo; só o zip precisa.</param>
    private List<InstallStep> Disable(string mod, IReadOnlyList<string> files, DisableMethod method, HashSet<string> taken, IReadOnlyDictionary<string, string>? hashes, Func<string, bool>? exists = null)
    {
        exists ??= File.Exists;
        var ordered = files.Order(StringComparer.Ordinal).ToList();
        // Se a pasta do mod já se chama "outra cópia 2", a dele em ~mods_disabled vai para dentro de mais uma: ao ligá-lo, só
        // a de fora é tirada.
        for (var n = method == DisableMethod.Move && IsCopyFolder(GameLayout.RelativeTo(game.Mods, ordered[0])) ? 2 : 1; ; n++)
        {
            List<InstallStep> steps = method switch
            {
                DisableMethod.Move => [.. ordered.Select(f => new InstallStep(StepKind.Move, mod, f, Path.Combine(Another(game.DisabledMods, n), GameLayout.RelativeTo(game.Mods, GameLayout.ActiveName(f))) + GameLayout.DisabledSuffix))],
                DisableMethod.Rename => [.. ordered.Select(f => new InstallStep(StepKind.Move, mod, f, Path.Combine(Another(Path.GetDirectoryName(f)!, n), Path.GetFileName(f)) + GameLayout.DisabledSuffix))],
                _ => Zip(mod, ordered, n, hashes ?? throw new InvalidOperationException(Tr("The zip needs the hash of each file."))),
            };
            if (steps.Any(s => exists(s.Target) || taken.Contains(s.Target))) continue;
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
    /// Os passos contrários, de trás para a frente, só para o que de fato foi feito. A cópia do pacote é apagada de
    /// <c>~mods</c>; antes, se o usuário pediu, uma cópia dela vai para a pasta que ele escolheu. Os mods voltam de onde
    /// estão. A versão anterior do pacote, numa reinstalação, volta inteira, da cópia que ficou dela, ou não volta nada
    /// dela, e o pacote sai do jogo.
    /// </summary>
    /// <param name="backup">A pasta da cópia da versão instalada; nula se o usuário não pediu.</param>
    /// <returns>
    /// Os passos; os arquivos da cópia instalada que não existem iguais em nenhum outro lugar; os de jogo da versão
    /// anterior que não podem voltar, porque não ficou uma cópia deles; e se a versão anterior já está no lugar, porque os
    /// arquivos de jogo dela são os que estão lá.
    /// </returns>
    private (List<InstallStep> Steps, List<string> Unique, List<string> Missing, bool IsSame) StepsToUndo(InstallRecord record, string? backup)
    {
        var (back, stays, missing, isSame) = FindPrevious(record, IsSame);
        // Um arquivo que mudou depois da instalação também sai, mas não é mais igual ao que foi copiado, e o plano avisa.
        // De um download, a origem é uma cópia no cache, que não dura: quem guarda os mods é o arquivo baixado.
        var installed = Copies(record).Where(s => File.Exists(s.Target)).Select(s => Current(s.Target, record.Archive is null ? s.Source : null)).ToList();
        // Os mods de um download podem estar em mais de uma pasta do jogo, e a cópia guardada repete o caminho inteiro.
        var (steps, unique) = Remove(record.Package, record.Archive is null ? PackagePlace(record) : game.Root, installed, backup, stays);
        if (record.Archive is not null) (steps, unique) = OfDownload(record, steps, unique);
        // A versão anterior volta depois que a nova saiu, porque os caminhos são os mesmos; os mods, por último.
        return ([.. steps, .. back, .. Returning(record, IsOurZip)], unique, missing, isSame);
    }

    /// <summary>Os passos que devolvem os mods que a instalação tirou, só para os que ainda estão onde ela os deixou.</summary>
    /// <param name="isOurZip"><see cref="IsOurZip"/>, ou uma versão dele que lembra o que já conferiu.</param>
    private static List<InstallStep> Returning(InstallRecord record, Func<IReadOnlyList<InstallStep>, bool> isOurZip)
    {
        var steps = new List<InstallStep>();
        foreach (var unit in Units(record.Steps).Reverse())
        {
            var step = unit[0];
            if (step.Kind == StepKind.Move && File.Exists(step.Target)) steps.Add(Reversed(step));
            else if (step.Kind == StepKind.Compress && isOurZip(unit)) steps.AddRange(unit.Select(Reversed));
        }
        return steps;
    }

    /// <summary>Por que estes passos não podem desfazer a instalação; nulo se podem.</summary>
    /// <param name="isSame">A versão anterior já está no lugar, e não haver passos não é um problema.</param>
    private static string? FindRefusal(IReadOnlyList<InstallStep> steps, bool isSame) =>
        steps.Count == 0 && !isSame ? Tr("There's nothing to undo: none of this installation's files are where it left them.")
        : FirstBlocked(steps) is { } blocked ? Tr($"Can't undo: there's already another file in {blocked.Target}. Move it out of there first.") : null;

    /// <summary>
    /// O que desfazer cada instalação faria com cada mod, pelas mesmas regras de <see cref="PlanRollback"/>. Só lê, e não confere o que
    /// só o plano diz, como o arquivo baixado e as cópias iguais em outros lugares, que podem ser grandes.
    /// </summary>
    public IReadOnlyList<UndoOutlook> ForeseeUndo(IReadOnlyList<InstallRecord> records)
    {
        try
        {
            EnsureNoInterruptedSwitch();
            var switches = Switches();
            return [.. records.Select(r => Foresee(Located(r, switches)))];
        }
        catch (InstallException e)
        {
            return [.. records.Select(_ => new UndoOutlook { Refusal = e.Message })];
        }
    }

    private UndoOutlook Foresee(InstallRecord record)
    {
        try
        {
            var off = FindAllSwitchedOff(record).Select(f => f.Mod).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (off.Count > 0) return new UndoOutlook { Off = off };
            var (back, stays, missing, isSame) = FindPrevious(record, (file, hash) => IsKnown(file, hash, () => IsSame(file, hash)));
            var leaving = Copies(record).Where(s => File.Exists(s.Target) && !stays.Contains(s.Target)).Select(s => new InstallStep(StepKind.Delete, s.Mod, s.Target, "")).ToList();
            var returning = Returning(record, unit => IsKnown(unit[0].Target, string.Join(' ', unit.Select(s => $"{s.Source}|{s.Sha256}")), () => IsOurZip(unit)));
            return new UndoOutlook
            {
                Refusal = FindRefusal([.. leaving, .. back, .. returning], isSame),
                Leaving = ModsOf(leaving.Where(s => IsForGame(s.Source))),
                // Um arquivo que já voltou do zip, igual ao que saiu, continua no plano, mas não muda nada.
                Returning = ModsOf(returning.Where(s => !File.Exists(s.Target))),
                Previous = isSame ? PreviousVersion.Same : missing.Count > 0 ? PreviousVersion.Missing : back.Count > 0 ? PreviousVersion.Returns : PreviousVersion.None,
            };
        }
        catch (Exception e) when (IsFileProblem(e))
        {
            return new UndoOutlook { Refusal = e.Message };
        }

        static HashSet<string> ModsOf(IEnumerable<InstallStep> steps) => steps.Select(s => s.Mod).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// O mesmo que a conferência responde, sem repeti-la enquanto o arquivo tem o mesmo tamanho e a mesma data: a tela pergunta a cada vez
    /// que é lida, e um pacote ou um zip pode ser grande. Só o que confere é lembrado, porque um arquivo em uso parece não conferir.
    /// </summary>
    private bool IsKnown(string file, string? expected, Func<bool> check)
    {
        var info = new FileInfo(file);
        if (!info.Exists) return false;
        var key = (file, info.Length, info.LastWriteTimeUtc, expected);
        if (_known.ContainsKey(key)) return true;
        return check() && (_known[key] = true);
    }

    /// <summary>O que há da versão anterior do pacote, numa reinstalação.</summary>
    /// <param name="isSame"><see cref="IsSame"/>, ou uma versão dele que lembra o que já conferiu.</param>
    /// <returns>
    /// Os passos que a trazem de volta; os arquivos dela que já estão no lugar; os de jogo que não podem voltar; e se ela já está no lugar.
    /// </returns>
    private static (List<InstallStep> Back, HashSet<string> Stays, List<string> Missing, bool IsSame) FindPrevious(InstallRecord record, Func<string, string?, bool> isSame)
    {
        // A versão anterior do pacote, arquivo por arquivo: escondido por uma instalação interrompida, volta ao nome de
        // antes; no lugar e igual, fica, porque a instalação parou antes de chegar a ele ou porque a versão nova trouxe o
        // mesmo arquivo, como o .pak, que sai igual em todo pacote; já apagado, volta da cópia que ficou, conferida; sem
        // cópia, não há como voltar. O manifesto, que o jogo não lê, não faz falta.
        var back = new List<InstallStep>();
        var stays = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var missing = new List<string>();
        var lost = new List<string>();
        var previous = record.Steps.Where(s => s.Kind == StepKind.Delete).Reverse().ToList();
        foreach (var step in previous)
        {
            var hidden = HiddenPath(step.Source, step.Sha256);
            if (File.Exists(hidden)) back.Add(new InstallStep(StepKind.Move, step.Mod, hidden, step.Source));
            else if (isSame(step.Source, step.Sha256)) stays.Add(step.Source);
            else if (step.Target.Length > 0 && isSame(step.Target, step.Sha256)) back.Add(new InstallStep(StepKind.Copy, step.Mod, step.Target, step.Source, step.Sha256));
            else (IsForGame(step.Source) ? missing : lost).Add(step.Source);
        }
        // Ela volta inteira, ou nada dela volta e o pacote sai do jogo, como o plano avisa: um pacote pela metade pode
        // impedir o jogo de abrir.
        if (missing.Count > 0)
        {
            back.Clear();
            stays.Clear();
        }
        var isInPlace = previous.Any(s => IsForGame(s.Source)) && previous.Where(s => IsForGame(s.Source)).All(s => stays.Contains(s.Source));
        // O manifesto de agora descreve os mesmos arquivos de jogo: ele serve para a versão anterior.
        if (isInPlace) stays.UnionWith(lost);
        return (back, stays, missing, isInPlace);
    }

    /// <summary>
    /// As pastas que saem ao desfazer, se ficarem vazias: as que a instalação criou e, numa reinstalação, a do pacote, que
    /// uma instalação anterior dele criou. Os registros sem a lista não dizem, e com eles nenhuma sai.
    /// </summary>
    private List<string>? FoldersToRemove(InstallRecord record) => record.CreatedFolders is { } created
        ? [.. created.Concat(record.Steps.Any(s => s.Kind == StepKind.Delete) ? [PackagePlace(record)] : []).Distinct(StringComparer.OrdinalIgnoreCase)]
        : null;

    /// <summary>A pasta de <c>~mods</c> em que a instalação pôs o pacote.</summary>
    private string PackagePlace(InstallRecord record) => Copies(record).Select(s => Path.GetDirectoryName(s.Target)).FirstOrDefault() ?? Path.Combine(game.Mods, record.Package);

    /// <summary>
    /// Quando foi guardada a cópia que está nesta pasta, se ela é a que o usuário pediu ao reinstalar ou desfazer e está
    /// inteira. Nula se a pasta não é de uma dessas cópias, ou se o que está nela já é outra coisa.
    /// </summary>
    public DateTimeOffset? FindBackup(string folder)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        foreach (var (_, record) in Records())
        {
            if (IsBackup(record.Steps)) return record.StartedAt;
            if (IsBackup(record.UndoSteps ?? [])) return record.UndoneAt;
        }
        return null;

        // As cópias para fora do jogo são só as que o usuário pediu.
        bool IsBackup(IReadOnlyList<InstallStep> steps)
        {
            var copies = steps.Where(s => s.Kind == StepKind.Copy && !game.Contains(s.Target) && full.Equals(Path.GetDirectoryName(s.Target), StringComparison.OrdinalIgnoreCase)).ToList();
            return copies.Count > 0 && copies.All(c => IsSame(c.Target, c.Sha256));
        }
    }

    /// <summary>As cópias da instalação para dentro do jogo. As que guardam a versão anterior numa pasta do usuário ficam de fora.</summary>
    private IEnumerable<InstallStep> Copies(InstallRecord record) => record.Steps.Where(s => s.Kind == StepKind.Copy && game.Contains(s.Target));

    /// <summary>Tira a pasta da cópia, se ela ficou vazia porque a instalação, ou o desfazer, não deu certo.</summary>
    private static void RemoveIfEmpty(string? folder)
    {
        try
        {
            if (folder is not null && Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder, recursive: false);
        }
        catch (Exception e) when (IsFileProblem(e))
        {
            // Fica onde está.
        }
    }

    private static bool IsSameFolder(string a, string b) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)).Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)), StringComparison.OrdinalIgnoreCase);

    /// <summary>O arquivo existe e tem este hash. Os registros de formato 1 não têm o hash, e neles nada confere.</summary>
    private static bool IsSame(string path, string? hash)
    {
        try
        {
            return hash is not null && File.Exists(path) && Sha256(path) == hash;
        }
        catch (Exception e) when (IsFileProblem(e))
        {
            return false;
        }
    }

    /// <summary>
    /// A pasta em que fica a cópia da versão instalada: uma pasta nova, com o nome do pacote, dentro da que o usuário
    /// escolheu. Nunca é uma que já existe, então nada é sobrescrito.
    /// </summary>
    /// <param name="reserved">A pasta em que o pacote novo ainda vai entrar, e que por isso também não serve; nula se nenhuma.</param>
    private string BackupDirectory(string folder, string package, string? reserved = null)
    {
        var full = Path.GetFullPath(folder);
        if (game.Contains(full)) throw new InstallException(Tr($"\"{full}\" is inside the game folder. Choose a folder outside it for the copy."));
        var name = package[(package.LastIndexOfAny(['/', '\\']) + 1)..];
        for (var n = 1; ; n++)
        {
            var candidate = Path.Combine(full, n == 1 ? name : $"{name} ({n})");
            if (!Directory.Exists(candidate) && !File.Exists(candidate) && !(reserved is not null && IsSameFolder(candidate, reserved))) return candidate;
        }
    }

    /// <summary>
    /// A pasta do pacote na pasta de saída, se ela ainda guarda cada arquivo que a instalação copiou, com o mesmo hash.
    /// Fica fora da pasta do jogo e tem todos os arquivos: um registro editado à mão não consegue apontar outra coisa.
    /// </summary>
    private string? PackageFolder(InstallRecord record)
    {
        var copies = Copies(record).ToList();
        // As cópias de um download vieram do cache, e não da pasta de saída.
        if (copies.Count == 0 || record.Archive is not null) return null;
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
    private List<string> DeletePackage(InstallRecord record, IReadOnlyList<string> files)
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
    /// As pastas que os passos vão criar: as que ainda faltam no caminho de cada destino, dentro de <c>~mods</c>, ou
    /// <c>~mods_disabled</c> e o que está dentro dela. É calculado antes do primeiro passo, então uma pasta que já existia
    /// nunca entra.
    /// </summary>
    private List<string> FoldersCreatedBy(IReadOnlyList<InstallStep> steps) =>
        [.. OnePerFolder(steps.Select(s => s.Target)).SelectMany(f => FoldersOf(f).TakeWhile(d => !Directory.Exists(d))).Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>
    /// As pastas de onde os passos tiram arquivos, e as que as contêm. Um atalho para outra pasta fica de fora: ao
    /// desfazer, ele não voltaria, e no lugar dele seria criada uma pasta comum.
    /// </summary>
    private List<string> FoldersLeftBy(IReadOnlyList<InstallStep> steps) =>
        [.. OnePerFolder(steps.Select(s => s.Source)).SelectMany(FoldersOf).Distinct(StringComparer.OrdinalIgnoreCase).Where(f => new DirectoryInfo(f).LinkTarget is null)];

    /// <summary>
    /// Um arquivo de cada pasta. No Windows, normalizar um caminho com <c>~</c>, como o de <c>~mods</c>, vai ao disco, porque
    /// ele pode ser um nome curto; com centenas de arquivos, isso somaria segundos.
    /// </summary>
    private static IEnumerable<string> OnePerFolder(IEnumerable<string> files) => files.DistinctBy(Path.GetDirectoryName, StringComparer.OrdinalIgnoreCase);

    /// <summary>As pastas em que um arquivo está, da mais funda para a mais rasa, só as que podem sair.</summary>
    private IEnumerable<string> FoldersOf(string file)
    {
        for (var folder = Path.GetDirectoryName(file); folder is not null && IsRemovable(folder); folder = Path.GetDirectoryName(folder)) yield return folder;
    }

    /// <summary>
    /// Das pastas dadas, as que vão ficar vazias depois dos passos: tudo o que está nelas sai, nada entra, e cada subpasta
    /// também vai ficar vazia.
    /// </summary>
    private List<string> WillBeEmpty(IReadOnlyList<string>? folders, IReadOnlyList<InstallStep> steps)
    {
        var leaving = steps.Select(s => s.Source).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // O destino de um passo que apaga é a cópia que fica, fora do jogo: nada entra na pasta.
        var entering = OnePerFolder(steps.Where(s => s.Kind != StepKind.Delete).Select(s => s.Target)).SelectMany(Containing).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var empty = new List<string>();
        foreach (var folder in Deepest(folders))
        {
            if (!Directory.Exists(folder)) continue;
            var staying = Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Where(f => !leaving.Contains(f));
            var subfolders = Directory.GetDirectories(folder, "*", SearchOption.AllDirectories);
            if (!staying.Any() && !entering.Contains(folder) && subfolders.All(d => empty.Contains(d, StringComparer.OrdinalIgnoreCase))) empty.Add(folder);
        }
        return empty;

        static IEnumerable<string> Containing(string file)
        {
            for (var folder = Path.GetDirectoryName(file); folder is not null; folder = Path.GetDirectoryName(folder)) yield return folder;
        }
    }

    /// <summary>
    /// Das pastas dadas, tira as que estão vazias, da mais funda para a mais rasa. Uma pasta com qualquer coisa dentro
    /// fica. Uma pasta que não sai não desfaz o que já foi feito: ela só fica onde está, sem atrapalhar o jogo.
    /// </summary>
    /// <returns>As pastas que saíram.</returns>
    private List<string> RemoveEmptyFolders(IReadOnlyList<string>? folders)
    {
        var removed = new List<string>();
        foreach (var folder in Deepest(folders))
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
    /// Das pastas dadas, só as que podem sair, da mais funda para a mais rasa. Um registro editado à mão não consegue
    /// apontar outra pasta.
    /// </summary>
    private IEnumerable<string> Deepest(IReadOnlyList<string>? folders) =>
        (folders ?? []).Where(IsRemovable).OrderByDescending(f => f.Count(c => c is '/' or '\\')).ThenBy(f => f, StringComparer.Ordinal);

    /// <summary>
    /// Uma pasta dentro de <c>~mods</c> ou da dos mods do UE4SS, mas não elas, ou <c>~mods_disabled</c>, <c>LogicMods</c> e
    /// o que está dentro delas. <c>~mods</c> nunca sai; <c>~mods_disabled</c> e <c>LogicMods</c> saem se a instalação as
    /// criou e elas ficaram vazias.
    /// </summary>
    private bool IsRemovable(string folder) =>
        GameLayout.IsBelow(game.Mods, folder) || GameLayout.IsIn(game.DisabledMods, folder) || GameLayout.IsIn(game.LogicMods, folder) || GameLayout.IsBelow(game.Ue4ssMods, folder);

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

    /// <summary>
    /// Faz os passos. Se um falhar, cada um que já foi feito é desfeito, do último para o primeiro: o que foi copiado e
    /// conferido sai, e o que foi escondido ou tirado volta. Assim a pasta do jogo fica exatamente como era.
    /// </summary>
    /// <returns>O que falhou, nulo se nada; e o que não deixou voltar atrás, nulo se tudo voltou.</returns>
    private static (Exception? Failure, Exception? Stuck) RunAll(IReadOnlyList<InstallStep> steps)
    {
        var done = new Stack<Action>();
        try
        {
            foreach (var unit in Units(steps)) done.Push(Run(unit));
            return (null, null);
        }
        catch (Exception failure) when (IsFileProblem(failure))
        {
            try
            {
                foreach (var undo in done) undo();
                return (failure, null);
            }
            catch (Exception stuck) when (IsFileProblem(stuck))
            {
                return (failure, stuck);
            }
        }
    }

    /// <summary>Faz um passo, ou todos os passos de um mesmo zip, e devolve o que o desfaz.</summary>
    private static Action Run(IReadOnlyList<InstallStep> unit)
    {
        var step = unit[0];
        switch (step.Kind)
        {
            case StepKind.Copy:
                Copy(step);
                // Ao desfazer, a cópia é a que o usuário pediu, fora do jogo, e sai se um passo seguinte falhar. Numa
                // instalação que falha, quem tira as cópias é StepsToUndo.
                return () => File.Delete(step.Target);
            case StepKind.Move:
                Move(step.Source, step.Target);
                return () => Move(step.Target, step.Source);
            case StepKind.Compress:
                Compress(unit);
                return () => Extract([.. unit.Select(Reversed)]);
            case StepKind.Delete:
                Hide(step);
                return () => File.Move(HiddenPath(step.Source, step.Sha256), step.Source, overwrite: false);
            default:
                var created = Extract(unit).ToHashSet(StringComparer.Ordinal);
                return () => Compress([.. unit.Select(Reversed)], created);
        }
    }

    /// <summary>
    /// Copia por um arquivo temporário e confere o hash antes de dar o nome final. Nunca passa por cima de nada, e uma
    /// cópia que falha no meio não deixa um arquivo pela metade.
    /// </summary>
    private static void Copy(InstallStep step)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(step.Target)!);
        var temp = step.Target + TempSuffix;
        try
        {
            File.Copy(step.Source, temp, overwrite: true);
            if (step.Sha256 is not null && Sha256(temp) != step.Sha256) throw new IOException(Tr($"{step.Source} isn't the file in the plan, so nothing was copied."));
            File.Move(temp, step.Target, overwrite: false);
        }
        finally
        {
            File.Delete(temp);
        }
    }

    /// <summary>
    /// Primeira metade de apagar: confere que a cópia ainda é a do plano, e que a cópia igual que fica também, e dá a ela
    /// um nome que o jogo não lê. Ela só é apagada por <see cref="FinishDeletes"/>, depois que todos os passos deram
    /// certo; até lá, volta ao nome de antes se algo falhar.
    /// </summary>
    private static void Hide(InstallStep step)
    {
        if (Sha256(step.Source) != step.Sha256) throw new IOException(Tr($"{step.Source} changed after the plan, so nothing was deleted."));
        if (step.Target.Length > 0 && !IsSame(step.Target, step.Sha256)) throw new IOException(Tr($"{step.Target} changed after the plan, so nothing was deleted."));
        File.Move(step.Source, HiddenPath(step.Source, step.Sha256), overwrite: true);
    }

    /// <summary>Segunda metade de apagar: tira de vez as cópias que <see cref="Hide"/> escondeu.</summary>
    /// <returns>As que o sistema não deixou apagar. Elas ficam com um nome que o jogo não lê.</returns>
    private static List<string> FinishDeletes(IEnumerable<InstallStep> steps)
    {
        var left = new List<string>();
        foreach (var step in steps.Where(s => s.Kind == StepKind.Delete))
        {
            try
            {
                File.Delete(HiddenPath(step.Source, step.Sha256));
            }
            catch (Exception e) when (IsFileProblem(e))
            {
                left.Add(HiddenPath(step.Source, step.Sha256));
            }
        }
        return left;
    }

    /// <summary>Muda um arquivo de lugar. Se ele não puder sair de onde está, não fica uma cópia no destino.</summary>
    private static void Move(string source, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var existed = File.Exists(target);
        try
        {
            // Nunca passa por cima de um arquivo que já exista.
            File.Move(source, target, overwrite: false);
        }
        catch (Exception e) when (IsFileProblem(e) && !existed)
        {
            // No Linux, quando o sistema não deixa renomear, o .NET cria o nome novo e só depois tira o antigo. Se o antigo
            // não sai, como com o jogo aberto, ficariam os dois.
            if (File.Exists(target) && IsSame(source, Sha256(target))) File.Delete(target);
            throw;
        }
    }

    /// <summary>
    /// Põe os arquivos num zip novo, relê o zip e confere o hash de cada um; só então os originais saem. Se algo falhar,
    /// os originais ficam, ou voltam do zip, e o zip não fica.
    /// </summary>
    /// <param name="remove">Os arquivos que saem depois da conferência; nulo = todos.</param>
    private static void Compress(IReadOnlyList<InstallStep> unit, IReadOnlySet<string>? remove = null)
    {
        var zip = unit[0].Target;
        if (File.Exists(zip)) throw new IOException(Tr($"There's already a file named {zip}."));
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
                if (archive.Entries.Count != names.Count || archive.Entries.Any(e => !names.Contains(e.FullName))) throw new IOException(Tr($"{zip} isn't the zip that the installation made, so it stays where it is."));
                foreach (var step in unit)
                {
                    var name = EntryName(zip, step.Target);
                    var entry = archive.GetEntry(name)!;
                    if (File.Exists(step.Target))
                    {
                        if (Sha256(step.Target) != step.Sha256) throw new IOException(Tr($"There's already another file in {step.Target}."));
                        // Já está no lugar. Antes de o zip sair, falta conferir que ele guarda o mesmo arquivo.
                        if (Sha256(entry) != step.Sha256) throw new IOException(Tr($"{name}, in {zip}, isn't the file that was removed, so the zip stays where it is."));
                        continue;
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(step.Target)!);
                    var temp = step.Target + TempSuffix;
                    try
                    {
                        entry.ExtractToFile(temp, overwrite: true);
                        if (Sha256(temp) != step.Sha256) throw new IOException(Tr($"{name}, in {zip}, isn't the file that was removed."));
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
        var expected = unit.ToDictionary(s => EntryName(zip, s.Source), s => s.Sha256 ?? throw new InvalidOperationException(Tr($"The hash of {s.Source} is missing.")), StringComparer.Ordinal);
        using var archive = ZipFile.OpenRead(path);
        if (archive.Entries.Count != expected.Count) throw new IOException(Tr($"The zip {zip} didn't come out with the mod's {expected.Count} files, so nothing was deleted."));
        foreach (var entry in archive.Entries)
        {
            if (!expected.TryGetValue(entry.FullName, out var hash) || Sha256(entry) != hash)
            {
                throw new IOException(Tr($"{entry.FullName}, in the zip {zip}, doesn't match the file in the plan, so nothing was deleted."));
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

    private static string Free(string stem, string suffix)
    {
        var candidate = stem + suffix;
        for (var n = 2; File.Exists(candidate); n++) candidate = $"{stem} ({n}){suffix}";
        return candidate;
    }
}

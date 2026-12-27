using System.CommandLine;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Workspace;
using Spectre.Console;

namespace SbModKit.Cli.Commands;

/// <summary><c>sbmod install</c> e <c>sbmod rollback</c>: com a troca de perfil (<see cref="ProfileCommand"/>) e o ligar e desligar (<see cref="ToggleCommand"/>), os únicos comandos que mexem na pasta do jogo (F5).</summary>
internal static class InstallCommand
{
    public static Command CreateInstall()
    {
        var package = new Argument<string>("pacote") 
        {
            Description = "Nome do pacote na pasta de saída, ou o caminho da pasta dele. Ou um arquivo baixado (zip, 7z ou rar): o caminho dele, ou o nome na pasta de downloads. Para um só dos mods do arquivo, ponha o nome no fim: Cabelos.zip/Azul_P.",
        };
        var mod = new Option<string[]>("--mod") { Description = "Num arquivo baixado com mais de um mod, qual instalar: o nome ou o caminho dentro do arquivo. Pode repetir.", HelpName = "mod", AllowMultipleArgumentsPerToken = true };
        var all = new Option<bool>("--all") { Description = "Num arquivo baixado com mais de um mod, instala todos os que ainda não estão instalados." };
        var disable = new Option<string[]>("--disable") { Description = "Outro mod instalado que deve sair. Os que o pacote junta já saem sozinhos. Pode repetir.", HelpName = "mod", AllowMultipleArgumentsPerToken = true };
        var method = new Option<DisableMethod>("--disable-method")
        {
            Description = "Como os mods que saem deixam de valer: move (vão para ~mods_disabled, o padrão), rename (ficam onde estão, com .disabled no nome) ou zip (viram um zip na mesma pasta; os originais só saem depois que o zip é relido e conferido).",
            HelpName = "move|rename|zip",
        };
        var backup = new Option<string?>("--backup")
        {
            Description = "Numa reinstalação, manda para esta pasta a versão do pacote que já está instalada, antes de apagá-la de ~mods. O plano avisa quando ela não existe em nenhum outro lugar.",
            HelpName = "pasta",
        };
        var command = new Command("install", "Põe um pacote gerado em ~mods e tira os mods que ele substitui, ou instala mods de um arquivo baixado. Mostra o plano e pede confirmação.") { package, mod, all, disable, method, backup, Confirmation.Option };
        command.SetWorkspaceAction(async (workspace, parse, cancellation) =>
        {
            var mods = new List<ModPackage>();
            foreach (var name in parse.GetValue(disable) ?? []) mods.Add(await workspace.FindModAsync(name, cancellation));
            var backupFolder = parse.GetValue(backup) is { } given ? Toolchain.HostPath.FromUser(given) : null;
            var chosen = parse.GetValue(mod) ?? [];
            if (workspace.FindDownload(parse.GetRequiredValue(package)) is var (archive, inside))
            {
                if (backupFolder is not null) throw new WorkspaceException("--backup só vale para a versão anterior de um pacote. Um mod instalado só sai se você pedir, com --disable, e aí nada dele é apagado.");
                return await InstallDownloadAsync(workspace, parse, archive, inside is null ? chosen : [inside, .. chosen], parse.GetValue(all), mods, parse.GetValue(method), cancellation);
            }
            if (chosen.Length > 0 || parse.GetValue(all)) throw new WorkspaceException($"--mod e --all só valem para um arquivo baixado, e não achei \"{parse.GetRequiredValue(package)}\" {(workspace.DownloadsDirectory is { } folder ? $"em {folder}" : "")}.");
            var preview = await workspace.PlanInstallAsync(parse.GetRequiredValue(package), mods, parse.GetValue(method), backupFolder, cancellation);

            AnsiConsole.MarkupLineInterpolated($"Instalar [bold]{preview.Plan.Package}[/] em {workspace.Game.Mods}");
            Print(preview.Plan, workspace.Game);
            if (preview.Plan.UniqueFiles.Count > 0)
            {
                AnsiConsole.MarkupLineInterpolated($"[yellow]Atenção:[/] a versão de {preview.Plan.Package} instalada hoje não existe em nenhum outro lugar. Com a nova, ela é apagada de ~mods e se perde. Para guardá-la antes: --backup <pasta>");
            }
            foreach (var mod in preview.NotInstalled) AnsiConsole.MarkupLineInterpolated($"  [grey]{mod} faz parte do pacote e não está instalado[/]");
            foreach (var mod in preview.Overlapping)
            {
                var precedence = preview.Against(mod);
                var effect = precedence.Winner is null
                    ? $"em cada um deles só um dos dois teria efeito, e não dá para saber qual: {precedence.Doubt}"
                    : precedence.Winner.Id == mod.Id
                        ? "nesses arquivos valeria ele, e não o pacote"
                        : "nesses arquivos valeria o pacote, e o que ele muda neles deixaria de ter efeito";
                AnsiConsole.MarkupLineInterpolated($"[red]![/] {mod.Id} continua ligado e traz arquivos que também estão no pacote; {effect}. Para tirá-lo: --disable \"{mod.Name}\"");
            }
            foreach (var note in preview.MissingNeeds) AnsiConsole.MarkupLineInterpolated($"[red]![/] {note}");
            if (!await Confirmation.IsGivenAsync(parse, preview.Plan.Code, Promise(preview.Plan), cancellation)) return CliContext.NeedsDecision;

            workspace.Install(preview.Plan, preview.Plan.Code);
            AnsiConsole.MarkupLine("[green]Instalado.[/] Para desfazer:");
            CliContext.WriteUnwrapped("  " + Installer.RollbackCommand(preview.Plan.Package));
            PrintKept(preview.Plan.EmptyFolders.Where(Directory.Exists), workspace.Game);
            return CliContext.Ok;
        });
        return command;
    }

    private static async Task<int> InstallDownloadAsync(
        SbWorkspace workspace, ParseResult parse, string archive, IReadOnlyList<string> names, bool all, IReadOnlyList<ModPackage> disable, DisableMethod method, CancellationToken cancellation)
    {
        var mods = Choose(await workspace.InspectDownloadAsync(archive, cancellation), names, all);
        var preview = await workspace.PlanDownloadAsync(archive, [.. mods.Select(m => m.Mod.Id)], disable, method, cancellation);

        AnsiConsole.MarkupLineInterpolated($"Instalar {MergeReport.Count(mods.Count, "mod", "mods")} de [bold]{Path.GetFileName(archive)}[/]");
        Print(preview.Plan, workspace.Game);
        foreach (var (rival, precedence, isOtherVersion) in preview.Rivals)
        {
            var effect = precedence switch
            {
                null => "não traz nenhum dos arquivos deste, e os dois valeriam",
                { Winner: null } => $"traz arquivos em comum, e não dá para saber qual dos dois valeria neles: {precedence.Doubt}",
                { Winner: { } winner } when winner.Id == rival.Id => "traz arquivos em comum, e nesses arquivos valeria ele, e não o mod baixado",
                _ => "traz arquivos em comum, e nesses arquivos valeria o mod baixado",
            };
            AnsiConsole.MarkupLineInterpolated($"[red]![/] {rival.Id} continua ligado; {(isOtherVersion ? "é outra versão de um dos mods que entram, " : "")}{effect}. Para desligá-lo: --disable \"{rival.Id}\"");
        }
        foreach (var note in preview.Notes) AnsiConsole.MarkupLineInterpolated($"[yellow]![/] {note}");
        if (!await Confirmation.IsGivenAsync(parse, preview.Plan.Code, preview.Plan.Disabled.Count == 0 ? "Nenhum mod instalado muda: os arquivos do download só são copiados." : Promise(preview.Plan), cancellation)) return CliContext.NeedsDecision;

        workspace.Install(preview.Plan, preview.Plan.Code);
        AnsiConsole.MarkupLine("[green]Instalado.[/] Para desfazer:");
        CliContext.WriteUnwrapped("  " + Installer.RollbackCommand(preview.Plan.Package));
        PrintKept(preview.Plan.EmptyFolders.Where(Directory.Exists), workspace.Game);
        return CliContext.Ok;
    }

    /// <summary>Os mods de um arquivo baixado que o usuário pediu.</summary>
    /// <param name="names">O nome, o ID ou um trecho de cada um; vazio se ele não disse.</param>
    /// <param name="all">Todos os que dá para instalar.</param>
    /// <exception cref="WorkspaceException">Não dá para saber quais são, ou não há nenhum.</exception>
    internal static IReadOnlyList<InspectedMod> Choose(InspectedDownload inspected, IReadOnlyList<string> names, bool all)
    {
        var file = Path.GetFileName(inspected.Download.File);
        if (inspected.Mods.Count == 0) throw new WorkspaceException($"Não há nenhum mod em \"{file}\": {inspected.Download.Note}");
        if (names.Count > 0)
        {
            if (all) throw new WorkspaceException("Use --all ou diga quais são os mods, e não os dois.");
            return [.. names.Select(Find).DistinctBy(m => m.Mod.Id)];
        }
        if (all)
        {
            var possible = inspected.Mods.Where(m => m.Obstacle is null).ToList();
            return possible.Count > 0 ? possible : throw new WorkspaceException($"Não há o que instalar de \"{file}\":\n" + string.Join('\n', inspected.Mods.Select(m => $"  O {m.Mod.Name} {m.Obstacle}")));
        }
        return inspected.Mods.Count == 1 ? inspected.Mods : throw new WorkspaceException($"Há {inspected.Mods.Count} mods em \"{file}\". Diga quais instalar, com --mod <nome> para cada um, ou use --all:\n{List(inspected.Mods)}");

        InspectedMod Find(string name)
        {
            var found = Inventory.Find(inspected.Mods.Select(m => m.Mod), name);
            var mods = inspected.Mods.Where(m => found.Contains(m.Mod, ReferenceEqualityComparer.Instance)).ToList();
            return mods.Count switch
            {
                1 => mods[0],
                0 => throw new WorkspaceException($"Não há nenhum mod \"{name}\" em \"{file}\". Os que há são:\n{List(inspected.Mods)}"),
                _ => throw new WorkspaceException($"\"{name}\" corresponde a mais de um mod de \"{file}\":\n{List(mods)}"),
            };
        }

        static string List(IEnumerable<InspectedMod> mods) => string.Join('\n', mods.Select(m => $"  {m.Mod.Id} ({DownloadText.StateOf(m.State)})"));
    }

    public static Command CreateRollback()
    {
        var record = new Argument<string?>("pacote")
        {
            Description = "Nome do pacote, ou do arquivo baixado: desfaz a instalação mais recente dele. Também aceita o caminho do registro da instalação. Sem isto, lista as instalações feitas.",
            Arity = ArgumentArity.ZeroOrOne,
        };
        var deletePackage = new Option<bool>("--delete-package")
        {
            Description = "Apaga também o pacote da pasta de saída. Só vale se ela ainda guarda a versão instalada; sem ele, as escolhas com que o pacote foi feito se perdem.",
        };
        var backup = new Option<string?>("--backup")
        {
            Description = "Guarda nesta pasta uma cópia da versão instalada do pacote antes de apagá-la de ~mods. Útil quando ela não existe em nenhum outro lugar; o plano avisa.",
            HelpName = "pasta",
        };
        var command = new Command("rollback", "Desfaz uma instalação: o que ela copiou é apagado do jogo, os mods que ela tirou voltam, e saem as pastas que ela criou e que ficaram vazias.") { record, deletePackage, backup, Confirmation.Option };
        command.SetWorkspaceAction(async (workspace, parse, cancellation) =>
        {
            if (parse.GetValue(record) is not { } argument)
            {
                List(workspace.Installer);
                return CliContext.Ok;
            }
            var path = workspace.Installer.FindRecord(Toolchain.HostPath.FromUser(argument));
            var backupFolder = parse.GetValue(backup) is { } given ? Toolchain.HostPath.FromUser(given) : null;
            var plan = workspace.Installer.PlanRollback(path, parse.GetValue(deletePackage), backupFolder);
            AnsiConsole.MarkupLineInterpolated($"Desfazer a instalação de [bold]{plan.Package}[/] feita em {InstallRecord.Load(path).StartedAt:yyyy-MM-dd HH:mm}");
            Print(plan, workspace.Game);
            if (plan.DownloadLoss is { } loss) AnsiConsole.MarkupLineInterpolated($"[yellow]Atenção:[/] {loss} Para guardar uma cópia antes: --backup <pasta>");
            else if (plan.UniqueFiles.Count > 0)
            {
                AnsiConsole.MarkupLineInterpolated($"[yellow]Atenção:[/] a versão instalada de {plan.Package} não existe em nenhum outro lugar, nem na pasta de saída. Desfeita a instalação, ela se perde. Para guardar uma cópia antes: --backup <pasta>");
            }
            if (plan.MissingFiles.Count > 0)
            {
                AnsiConsole.MarkupLineInterpolated($"[yellow]Atenção:[/] a versão anterior de {plan.Package} não volta para ~mods, porque não ficou uma cópia dela, ou a que ficou mudou.");
            }
            if (!await Confirmation.IsGivenAsync(parse, plan.Code, Promise(plan), cancellation)) return CliContext.NeedsDecision;
            var result = workspace.Installer.Rollback(path, plan.Code, plan.PackageFiles.Count > 0, backupFolder);
            AnsiConsole.MarkupLine("[green]Desfeito.[/]");
            PrintKept(plan.EmptyFolders.Except(result.RemovedFolders, StringComparer.OrdinalIgnoreCase), workspace.Game);
            if (result.UndeletedFiles.Count > 0)
            {
                AnsiConsole.MarkupLineInterpolated($"[yellow]Não consegui apagar estes arquivos, que mudaram depois do plano ou estão em uso; o jogo não os lê, e você pode apagá-los à mão:[/]");
                foreach (var file in result.UndeletedFiles) CliContext.WriteUnwrapped("  " + file);
            }
            else if (plan.PackageFolder is { } folder && plan.PackageFiles.Count == 0)
            {
                AnsiConsole.MarkupLineInterpolated($"[grey]O pacote continua em {folder}. Para apagá-lo também, desfaça com --delete-package.[/]");
            }
            return CliContext.Ok;
        });
        return command;
    }

    private static void List(Installer installer)
    {
        var records = installer.Records();
        if (records.Count == 0) AnsiConsole.MarkupLine("Nenhuma instalação foi feita pelo SBModKit.");
        foreach (var (path, record) in records)
        {
            var state = record switch
            {
                { UndoneAt: { } undone } => $"desfeita em {undone:yyyy-MM-dd HH:mm}",
                { FinishedAt: null } => "interrompida",
                _ => "em uso",
            };
            AnsiConsole.MarkupLineInterpolated($"[bold]{record.Package}[/]{(record.Archive is null ? "" : " (mods baixados)")}, {record.StartedAt:yyyy-MM-dd HH:mm} ({state}); tirou {(record.Disabled.Count == 0 ? "nenhum mod" : string.Join(", ", record.Disabled))}");
            CliContext.WriteUnwrapped("  " + path);
        }
        if (records.Any(r => r.Record.UndoneAt is null)) AnsiConsole.WriteLine("Para desfazer a mais recente de um pacote ou download: sbmod rollback <nome>");
    }

    /// <summary>Um bloco por mod, com o que acontece com os arquivos dele: de onde saem e para onde vão.</summary>
    private static void Print(InstallPlan plan, GameLayout game)
    {
        string Show(string path) => InstallCommand.Show(game, path);
        // De um download, um script tem subpastas, e a origem é uma cópia no cache: um bloco por mod, só com o lugar dele.
        var ofDownload = plan.Archive is null ? [] : plan.Steps.Where(s => s.Kind is StepKind.Copy or StepKind.Delete).ToList();
        foreach (var group in ofDownload.GroupBy(s => (s.Mod, s.Kind)))
        {
            var (from, to) = (InstallPlan.FolderOf(group.Select(s => s.Source)), group.Key.Kind == StepKind.Copy ? InstallPlan.FolderOf(group.Select(s => s.Target)) : "");
            var lost = group.Count(s => plan.UniqueFiles.Contains(s.Source));
            var (verb, detail) = group.Key.Kind == StepKind.Copy
                ? ("copia", plan.IsUndo ? $"{Show(from)} → {Show(to)}" : $"para {Show(to)}")
                : ("apaga", $"{Show(from)}{(lost == 0 ? "" : lost == 1 ? "; de 1 deles não há outra cópia igual" : $"; de {lost} deles não há outra cópia igual")}");
            AnsiConsole.MarkupLineInterpolated($"  {verb,-8} [bold]{group.Key.Mod}[/] ({(group.Count() == 1 ? "1 arquivo" : $"{group.Count()} arquivos")}): {detail}");
        }
        foreach (var group in plan.Steps.Except(ofDownload).GroupBy(s => (s.Mod, s.Kind, From: Path.GetDirectoryName(s.Source)!, To: s.Target.Length == 0 ? "" : Path.GetDirectoryName(s.Target)!)))
        {
            var (_, kind, from, to) = group.Key;
            var first = group.First();
            var (verb, detail) = kind switch
            {
                StepKind.Copy => ("copia", $"{Show(from)} → {Show(to)}"),
                StepKind.Compress => ("compacta", $"{Show(from)} → {Show(first.Target)}"),
                StepKind.Extract => ("extrai", $"{Show(first.Source)} → {Show(to)}"),
                StepKind.Delete when to.Length == 0 => ("apaga", $"{Show(from)}; não há outra cópia igual"),
                StepKind.Delete => ("apaga", $"{Show(from)}; fica uma cópia igual em {to}"),
                _ when from.Equals(to, StringComparison.OrdinalIgnoreCase) => ("renomeia", $"{Show(from)}, {(GameLayout.IsDisabledName(first.Target) ? "com" : "sem")} {GameLayout.DisabledSuffix} no nome"),
                _ => ("move", $"{Show(from)} → {Show(to)}"),
            };
            AnsiConsole.MarkupLineInterpolated($"  {verb,-8} [bold]{group.Key.Mod}[/] ({(group.Count() == 1 ? "1 arquivo" : $"{group.Count()} arquivos")}): {detail}");
        }
        if (plan.IsSameVersion) AnsiConsole.MarkupLineInterpolated($"  {"fica",-8} [bold]{plan.Package}[/]: a versão {(plan.IsUndo ? "anterior" : "instalada")} tem os mesmos arquivos de jogo, e para o jogo nada muda");
        if (plan.EmptyFolders.Count > 0)
        {
            var folders = string.Join(", ", plan.EmptyFolders.Select(Show));
            var which = (plan.IsUndo, plan.EmptyFolders.Count) switch
            {
                (true, 1) => "a pasta vazia que a instalação criou",
                (true, var count) => $"as {count} pastas vazias que a instalação criou",
                (false, 1) => "a pasta que fica vazia",
                (false, var count) => $"as {count} pastas que ficam vazias",
            };
            AnsiConsole.MarkupLineInterpolated($"  {"tira",-8} {which}: {folders}");
        }
        if (plan.PackageFiles.Count > 0)
        {
            AnsiConsole.MarkupLineInterpolated($"  {"apaga",-8} [bold]{plan.Package}[/] da pasta de saída ({plan.PackageFiles.Count} arquivos): {plan.PackageFolder}");
        }
    }

    /// <summary>Dentro de Paks, o caminho a partir dela; no resto do jogo, a partir da pasta dele; fora, o caminho inteiro.</summary>
    private static string Show(GameLayout game, string path) => (GameLayout.IsIn(game.Paks, path) ? game.Paks : game.Contains(path) ? game.Root : null) is { } root ? Path.GetRelativePath(root, path) : path;

    /// <summary>As pastas que o plano ia tirar e que continuam lá, se houver.</summary>
    private static void PrintKept(IEnumerable<string> folders, GameLayout game)
    {
        var kept = folders.Select(f => Show(game, f)).ToList();
        if (kept.Count > 0) AnsiConsole.MarkupLineInterpolated($"[grey]Estas pastas ficaram, porque não estavam vazias ou não puderam sair; elas não atrapalham o jogo: {string.Join(", ", kept)}[/]");
    }

    /// <summary>O que acontece com o que sai, conforme o método.</summary>
    private static string Promise(InstallPlan plan)
    {
        // Com pastas saindo, "nada é apagado" deixaria de ser verdade; nenhum arquivo é, e as pastas estão vazias.
        var nothing = plan.EmptyFolders.Count == 0 ? "Nada é apagado" : "Nenhum arquivo é apagado";
        var promise = plan.UndoPromise ?? Previous(plan, plan.Steps.Any(s => s.Kind is StepKind.Compress or StepKind.Extract)
            ? "Nada se perde: um arquivo só sai depois que está num zip relido e conferido, e um zip só sai depois que tudo o que está nele volta para o lugar, conferido."
            : plan.Method == DisableMethod.Rename
                ? $"{nothing}: o que sai fica onde está, com {GameLayout.DisabledSuffix} no nome."
                : $"{nothing}: o que sai vai para ~mods_disabled.");
        return plan.FoldersPromise is { } folders ? $"{promise} {folders}" : promise;
    }

    /// <summary>Numa reinstalação, a promessa vale para tudo fora a versão anterior do pacote, que é dita antes.</summary>
    private static string Previous(InstallPlan plan, string promise) =>
        plan.PreviousPromise is { } previous ? $"{previous} Fora ela, {char.ToLowerInvariant(promise[0])}{promise[1..]}" : promise;
}

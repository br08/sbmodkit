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
        var package = new Argument<string>(Tr("package"))
        {
            Description = Tr("Name of the package in the output folder, or the path of its folder. Or a downloaded file (zip, 7z or rar): its path, or its name in the downloads folder. For just one of the mods in the file, put the name at the end: Hair.zip/Blue_P."),
        };
        var mod = new Option<string[]>("--mod") { Description = Tr("In a downloaded file with more than one mod, which one to install: its name or its path inside the file. Can be repeated."), HelpName = "mod", AllowMultipleArgumentsPerToken = true };
        var all = new Option<bool>("--all") { Description = Tr("In a downloaded file with more than one mod, installs all the ones that aren't installed yet.") };
        var disable = new Option<string[]>("--disable") { Description = Tr("Another installed mod to take out. The ones that the package merges are taken out anyway. Can be repeated."), HelpName = "mod", AllowMultipleArgumentsPerToken = true };
        var method = new Option<DisableMethod>("--disable-method")
        {
            Description = Tr("How the mods are taken out: move (they go to ~mods_disabled, the default), rename (they stay where they are, with .disabled in the name) or zip (they become a zip in the same folder; the originals are only removed once the zip is read back and checked)."),
            HelpName = "move|rename|zip",
        };
        var backup = new Option<string?>("--backup")
        {
            Description = Tr("When reinstalling, saves to this folder a copy of the version that's already installed, before deleting it from ~mods. The plan warns when it doesn't exist anywhere else."),
            HelpName = Tr("folder"),
        };
        var command = new Command("install", Tr("Puts a package you built in ~mods and takes out the mods it replaces, or installs mods from a downloaded file. Shows the plan and asks for confirmation.")) { package, mod, all, disable, method, backup, Confirmation.Option };
        command.SetWorkspaceAction(async (workspace, parse, cancellation) =>
        {
            var mods = new List<ModPackage>();
            foreach (var name in parse.GetValue(disable) ?? []) mods.Add(await workspace.FindModAsync(name, cancellation));
            var backupFolder = parse.GetValue(backup) is { } given ? HostPath.FromUser(given) : null;
            var chosen = parse.GetValue(mod) ?? [];
            if (workspace.FindDownload(parse.GetRequiredValue(package)) is var (archive, inside))
            {
                if (backupFolder is not null) throw new WorkspaceException(Tr("--backup only applies to the previous version of a package. An installed mod is only taken out if you ask for it, with --disable, and then none of its files are deleted."));
                return await InstallDownloadAsync(workspace, parse, archive, inside is null ? chosen : [inside, .. chosen], parse.GetValue(all), mods, parse.GetValue(method), cancellation);
            }
            if (chosen.Length > 0 || parse.GetValue(all))
            {
                throw new WorkspaceException(workspace.DownloadsDirectory is { } folder
                    ? Tr($"--mod and --all only apply to a downloaded file, and \"{parse.GetRequiredValue(package)}\" wasn't found in {folder}.")
                    : Tr($"--mod and --all only apply to a downloaded file, and \"{parse.GetRequiredValue(package)}\" wasn't found."));
            }
            var preview = await workspace.PlanInstallAsync(parse.GetRequiredValue(package), mods, parse.GetValue(method), backupFolder, cancellation);

            Say.Line($"Install [bold]{preview.Plan.Package}[/] in {workspace.Game.Mods}");
            Print(preview.Plan, workspace.Game);
            if (preview.Plan.UniqueFiles.Count > 0)
            {
                Say.Line($"[yellow]Warning:[/] the version of {preview.Plan.Package} that's installed now doesn't exist anywhere else. With the new one, it's deleted from ~mods and lost. To save it first: --backup <folder>");
            }
            foreach (var mod in preview.NotInstalled) Say.Line($"  [grey]{mod} is part of the package and isn't installed[/]");
            foreach (var mod in preview.Overlapping)
            {
                var precedence = preview.Against(mod);
                var effect = precedence.Winner is null
                    ? Tr($"in each of them only one of the two would have an effect, and there's no way to tell which: {precedence.Doubt}")
                    : precedence.Winner.Id == mod.Id
                        ? Tr("for these files the game would use it, and not the package")
                        : Tr("for these files the game would use the package, and what the mod changes in them would no longer have an effect");
                Say.Line($"[red]![/] {mod.Id} is still on and has files that are also in the package; {effect}. To take it out: --disable \"{mod.Name}\"");
            }
            foreach (var note in preview.MissingNeeds) AnsiConsole.MarkupLineInterpolated($"[red]![/] {note}");
            if (!await Confirmation.IsGivenAsync(parse, preview.Plan.Code, Promise(preview.Plan), cancellation)) return CliContext.NeedsDecision;

            workspace.Install(preview.Plan, preview.Plan.Code);
            Say.Line("[green]Installed.[/] To undo it:");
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

        Say.Plural(mods.Count, "Install {0} mod from [bold]{1}[/]", "Install {0} mods from [bold]{1}[/]", Path.GetFileName(archive));
        Print(preview.Plan, workspace.Game);
        foreach (var (rival, precedence, isOtherVersion) in preview.Rivals)
        {
            var effect = precedence switch
            {
                null => Tr("it has no files in common with this one, and both would work"),
                { Winner: null } => Tr($"it has files in common, and there's no way to tell which of the two the game would use for them: {precedence.Doubt}"),
                { Winner: { } winner } when winner.Id == rival.Id => Tr("it has files in common, and for those files the game would use it, and not the downloaded mod"),
                _ => Tr("it has files in common, and for those files the game would use the downloaded mod"),
            };
            if (isOtherVersion) Say.Line($"[red]![/] {rival.Id} is still on; it's another version of one of the mods coming in, {effect}. To turn it off: --disable \"{rival.Id}\"");
            else Say.Line($"[red]![/] {rival.Id} is still on; {effect}. To turn it off: --disable \"{rival.Id}\"");
        }
        foreach (var note in preview.Notes) AnsiConsole.MarkupLineInterpolated($"[yellow]![/] {note}");
        if (!await Confirmation.IsGivenAsync(parse, preview.Plan.Code, preview.Plan.Disabled.Count == 0 ? Tr("No installed mod changes: the downloaded files are only copied.") : Promise(preview.Plan), cancellation)) return CliContext.NeedsDecision;

        workspace.Install(preview.Plan, preview.Plan.Code);
        Say.Line("[green]Installed.[/] To undo it:");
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
        if (inspected.Mods.Count == 0) throw new WorkspaceException(Tr($"There are no mods in \"{file}\": {inspected.Download.Note}"));
        if (names.Count > 0)
        {
            if (all) throw new WorkspaceException(Tr("Use --all or say which mods, not both."));
            return [.. names.Select(Find).DistinctBy(m => m.Mod.Id)];
        }
        if (all)
        {
            var possible = inspected.Mods.Where(m => m.Obstacle is null).ToList();
            return possible.Count > 0 ? possible : throw new WorkspaceException(Tr($"There's nothing to install from \"{file}\":\n") + string.Join('\n', inspected.Mods.Select(m => "  " + m.Obstacle)));
        }
        return inspected.Mods.Count == 1 ? inspected.Mods : throw new WorkspaceException(Tr($"There are {inspected.Mods.Count} mods in \"{file}\". Say which ones to install, with --mod <name> for each one, or use --all:\n{List(inspected.Mods)}"));

        InspectedMod Find(string name)
        {
            var found = Inventory.Find(inspected.Mods.Select(m => m.Mod), name);
            var mods = inspected.Mods.Where(m => found.Contains(m.Mod, ReferenceEqualityComparer.Instance)).ToList();
            return mods.Count switch
            {
                1 => mods[0],
                0 => throw new WorkspaceException(Tr($"There's no mod \"{name}\" in \"{file}\". These are the ones in it:\n{List(inspected.Mods)}")),
                _ => throw new WorkspaceException(Tr($"\"{name}\" matches more than one mod in \"{file}\":\n{List(mods)}")),
            };
        }

        static string List(IEnumerable<InspectedMod> mods) => string.Join('\n', mods.Select(m => $"  {m.Mod.Id} ({DownloadText.StateOf(m.State)})"));
    }

    public static Command CreateRollback()
    {
        var record = new Argument<string?>(Tr("package"))
        {
            Description = Tr("Name of the package, or of the downloaded file: undoes its most recent installation. Also accepts the path of the installation record. Without it, lists the installations made."),
            Arity = ArgumentArity.ZeroOrOne,
        };
        var deletePackage = new Option<bool>("--delete-package")
        {
            Description = Tr("Also deletes the package from the output folder. Only applies if the folder still has the installed version; once it's deleted, the choices that the package was made with are lost."),
        };
        var backup = new Option<string?>("--backup")
        {
            Description = Tr("Saves a copy of the installed version of the package in this folder before deleting it from ~mods. Useful when it doesn't exist anywhere else; the plan warns about it."),
            HelpName = Tr("folder"),
        };
        var command = new Command("rollback", Tr("Undoes an installation: what it copied is deleted from the game, the mods it took out return, and the folders that it created and that were left empty are removed.")) { record, deletePackage, backup, Confirmation.Option };
        command.SetWorkspaceAction(async (workspace, parse, cancellation) =>
        {
            if (parse.GetValue(record) is not { } argument)
            {
                List(workspace.Installer);
                return CliContext.Ok;
            }
            var path = workspace.Installer.FindRecord(HostPath.FromUser(argument));
            var backupFolder = parse.GetValue(backup) is { } given ? HostPath.FromUser(given) : null;
            var plan = workspace.Installer.PlanRollback(path, parse.GetValue(deletePackage), backupFolder);
            Say.Line($"Undo the installation of [bold]{plan.Package}[/] made on {InstallRecord.Load(path).StartedAt:yyyy-MM-dd HH:mm}");
            Print(plan, workspace.Game);
            if (plan.DownloadLoss is { } loss) Say.Line($"[yellow]Warning:[/] {loss} To save a copy first: --backup <folder>");
            else if (plan.UniqueFiles.Count > 0)
            {
                Say.Line($"[yellow]Warning:[/] the installed version of {plan.Package} doesn't exist anywhere else, not even in the output folder. Once the installation is undone, it's lost. To save a copy first: --backup <folder>");
            }
            if (plan.MissingFiles.Count > 0)
            {
                Say.Line($"[yellow]Warning:[/] the previous version of {plan.Package} won't go back to ~mods, because no copy of it was kept, or the one that was kept has changed.");
            }
            if (!await Confirmation.IsGivenAsync(parse, plan.Code, Promise(plan), cancellation)) return CliContext.NeedsDecision;
            var result = workspace.Installer.Rollback(path, plan.Code, plan.PackageFiles.Count > 0, backupFolder);
            Say.Line("[green]Undone.[/]");
            PrintKept(plan.EmptyFolders.Except(result.RemovedFolders, StringComparer.OrdinalIgnoreCase), workspace.Game);
            if (result.UndeletedFiles.Count > 0)
            {
                Say.Line("[yellow]Couldn't delete these files, which changed after the plan or are in use; the game doesn't read them, and you can delete them by hand:[/]");
                foreach (var file in result.UndeletedFiles) CliContext.WriteUnwrapped("  " + file);
            }
            else if (plan.PackageFolder is { } folder && plan.PackageFiles.Count == 0)
            {
                Say.Line($"[grey]The package is still in {folder}. To delete it too, undo with --delete-package.[/]");
            }
            return CliContext.Ok;
        });
        return command;
    }

    private static void List(Installer installer)
    {
        var records = installer.Records();
        if (records.Count == 0) Say.Line("No installation was made by SBModKit.");
        foreach (var (path, record) in records)
        {
            var state = record switch
            {
                { UndoneAt: { } undone } => Tr($"undone on {undone:yyyy-MM-dd HH:mm}"),
                { FinishedAt: null } => Tr("interrupted"),
                _ => Tr("in use"),
            };
            var taken = record.Disabled.Count == 0 ? Tr("no mods") : string.Join(", ", record.Disabled);
            if (record.Archive is null) Say.Line($"[bold]{record.Package}[/], {record.StartedAt:yyyy-MM-dd HH:mm} ({state}); took out {taken}");
            else Say.Line($"[bold]{record.Package}[/] (downloaded mods), {record.StartedAt:yyyy-MM-dd HH:mm} ({state}); took out {taken}");
            CliContext.WriteUnwrapped("  " + path);
        }
        if (records.Any(r => r.Record.UndoneAt is null)) AnsiConsole.WriteLine(Tr("To undo the most recent one of a package or download: sbmod rollback <name>"));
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
                ? (Tr("copy##in a plan"), plan.IsUndo ? $"{Show(from)} → {Show(to)}" : Tr($"to {Show(to)}"))
                : (Tr("delete##in a plan"), lost == 0 ? Show(from) : Plural(lost, "{1}; {0} of them has no other identical copy", "{1}; {0} of them have no other identical copy", Show(from)));
            Step(verb, group.Key.Mod, group.Count(), detail);
        }
        foreach (var group in plan.Steps.Except(ofDownload).GroupBy(s => (s.Mod, s.Kind, From: Path.GetDirectoryName(s.Source)!, To: s.Target.Length == 0 ? "" : Path.GetDirectoryName(s.Target)!)))
        {
            var (_, kind, from, to) = group.Key;
            var first = group.First();
            var (verb, detail) = kind switch
            {
                StepKind.Copy => (Tr("copy##in a plan"), $"{Show(from)} → {Show(to)}"),
                StepKind.Compress => (Tr("compress##in a plan"), $"{Show(from)} → {Show(first.Target)}"),
                StepKind.Extract => (Tr("extract##in a plan"), $"{Show(first.Source)} → {Show(to)}"),
                StepKind.Delete when to.Length == 0 => (Tr("delete##in a plan"), Tr($"{Show(from)}; there's no other identical copy")),
                StepKind.Delete => (Tr("delete##in a plan"), Tr($"{Show(from)}; an identical copy stays in {to}")),
                _ when from.Equals(to, StringComparison.OrdinalIgnoreCase) => (Tr("rename##in a plan"), GameLayout.IsDisabledName(first.Target)
                    ? Tr($"{Show(from)}, with {GameLayout.DisabledSuffix} in the name")
                    : Tr($"{Show(from)}, without {GameLayout.DisabledSuffix} in the name")),
                _ => (Tr("move##in a plan"), $"{Show(from)} → {Show(to)}"),
            };
            Step(verb, group.Key.Mod, group.Count(), detail);
        }
        if (plan.IsSameVersion)
        {
            var same = plan.IsUndo ? Tr("the previous version has the same game files, and nothing changes for the game") : Tr("the installed version has the same game files, and nothing changes for the game");
            AnsiConsole.MarkupLineInterpolated($"  {Tr("keep##in a plan"),-8} [bold]{plan.Package}[/]: {same}");
        }
        if (plan.EmptyFolders.Count > 0)
        {
            var folders = string.Join(", ", plan.EmptyFolders.Select(Show));
            var which = plan.IsUndo
                ? Plural(plan.EmptyFolders.Count, "the empty folder that the installation created", "the {0} empty folders that the installation created")
                : Plural(plan.EmptyFolders.Count, "the folder that's left empty", "the {0} folders that are left empty");
            AnsiConsole.MarkupLineInterpolated($"  {Tr("remove##in a plan"),-8} {which}: {folders}");
        }
        if (plan.PackageFiles.Count > 0)
        {
            var verb = $"{Tr("delete##in a plan"),-8}";
            Say.Plural(
                plan.PackageFiles.Count, "  {1} [bold]{2}[/] from the output folder ({0} file): {3}", "  {1} [bold]{2}[/] from the output folder ({0} files): {3}", verb, plan.Package, plan.PackageFolder);
        }
    }

    private static void Step(string verb, string mod, int files, string detail) => AnsiConsole.MarkupLineInterpolated($"  {verb,-8} [bold]{mod}[/] ({Plural(files, "{0} file", "{0} files")}): {detail}");

    /// <summary>Dentro de Paks, o caminho a partir dela; no resto do jogo, a partir da pasta dele; fora, o caminho inteiro.</summary>
    private static string Show(GameLayout game, string path) => (GameLayout.IsIn(game.Paks, path) ? game.Paks : game.Contains(path) ? game.Root : null) is { } root ? Path.GetRelativePath(root, path) : path;

    /// <summary>As pastas que o plano ia tirar e que continuam lá, se houver.</summary>
    private static void PrintKept(IEnumerable<string> folders, GameLayout game)
    {
        var kept = folders.Select(f => Show(game, f)).ToList();
        if (kept.Count > 0) Say.Line($"[grey]These folders stayed, because they weren't empty or couldn't be removed; they don't affect the game: {string.Join(", ", kept)}[/]");
    }

    /// <summary>O que acontece com o que sai, conforme o método.</summary>
    private static string Promise(InstallPlan plan)
    {
        var promise = plan.UndoPromise ?? (plan.Steps.Any(s => s.Kind is StepKind.Compress or StepKind.Extract)
            ? Tr($"{plan.NothingIsLost}: a file is only removed once it's in a zip that was read back and checked, and a zip only once everything in it is back in place and checked.")
            : plan.Method == DisableMethod.Rename
                ? Tr($"{plan.NothingIsDeleted}: the mods taken out stay where they are, with {GameLayout.DisabledSuffix} in the name.")
                : Tr($"{plan.NothingIsDeleted}: the mods taken out go to ~mods_disabled."));
        // Numa reinstalação, a promessa vale para tudo fora a versão anterior do pacote, que é dita antes.
        return string.Join(' ', new[] { plan.PreviousPromise, promise, plan.FoldersPromise }.OfType<string>());
    }
}

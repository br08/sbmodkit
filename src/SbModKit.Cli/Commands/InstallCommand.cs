using System.CommandLine;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Install;
using Spectre.Console;

namespace SbModKit.Cli.Commands;

/// <summary><c>sbmod install</c> e <c>sbmod rollback</c>: os únicos comandos que mexem na pasta do jogo (F5).</summary>
internal static class InstallCommand
{
    private const string Yes = "sim";

    private static readonly Option<string?> Confirm = new("--confirm")
    {
        Description = "Código que confirma o plano sem perguntar. O comando o mostra quando não há terminal para digitar.", HelpName = "código",
    };

    public static Command CreateInstall()
    {
        var package = new Argument<string>("pacote") { Description = "Nome do pacote na pasta de saída, ou o caminho da pasta dele." };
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
        var command = new Command("install", "Põe um pacote gerado em ~mods e tira os mods que ele substitui. Mostra o plano e pede confirmação.") { package, disable, method, backup, Confirm };
        command.SetWorkspaceAction(async (workspace, parse, cancellation) =>
        {
            var mods = new List<ModPackage>();
            foreach (var name in parse.GetValue(disable) ?? []) mods.Add(await workspace.FindModAsync(name, cancellation));
            var backupFolder = parse.GetValue(backup) is { } given ? Toolchain.HostPath.FromUser(given) : null;
            var preview = await workspace.PlanInstallAsync(parse.GetRequiredValue(package), mods, parse.GetValue(method), backupFolder, cancellation);

            AnsiConsole.MarkupLineInterpolated($"Instalar [bold]{preview.Plan.Package}[/] em {workspace.Game.Mods}");
            Print(preview.Plan, workspace.Game.Paks);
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
            if (!IsConfirmed(parse, preview.Plan)) return CliContext.NeedsDecision;

            workspace.Installer.Execute(preview.Plan, preview.Plan.Code);
            AnsiConsole.MarkupLine("[green]Instalado.[/] Para desfazer:");
            CliContext.WriteUnwrapped("  " + Installer.RollbackCommand(preview.Plan.Package));
            PrintKept(preview.Plan.EmptyFolders.Where(Directory.Exists), workspace.Game.Paks);
            return CliContext.Ok;
        });
        return command;
    }

    public static Command CreateRollback()
    {
        var record = new Argument<string?>("pacote")
        {
            Description = "Nome do pacote: desfaz a instalação mais recente dele. Também aceita o caminho do registro da instalação. Sem isto, lista as instalações feitas.",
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
        var command = new Command("rollback", "Desfaz uma instalação: o pacote é apagado de ~mods, os mods que estavam lá voltam, e saem as pastas que ela criou e que ficaram vazias.") { record, deletePackage, backup, Confirm };
        command.SetWorkspaceAction((workspace, parse, _) =>
        {
            if (parse.GetValue(record) is not { } argument)
            {
                List(workspace.Installer);
                return Task.FromResult(CliContext.Ok);
            }
            var path = workspace.Installer.FindRecord(Toolchain.HostPath.FromUser(argument));
            var backupFolder = parse.GetValue(backup) is { } given ? Toolchain.HostPath.FromUser(given) : null;
            var plan = workspace.Installer.PlanRollback(path, parse.GetValue(deletePackage), backupFolder);
            AnsiConsole.MarkupLineInterpolated($"Desfazer a instalação de [bold]{plan.Package}[/] feita em {InstallRecord.Load(path).StartedAt:yyyy-MM-dd HH:mm}");
            Print(plan, workspace.Game.Paks);
            if (plan.UniqueFiles.Count > 0)
            {
                AnsiConsole.MarkupLineInterpolated($"[yellow]Atenção:[/] a versão instalada de {plan.Package} não existe em nenhum outro lugar, nem na pasta de saída. Desfeita a instalação, ela se perde. Para guardar uma cópia antes: --backup <pasta>");
            }
            if (plan.MissingFiles.Count > 0)
            {
                AnsiConsole.MarkupLineInterpolated($"[yellow]Atenção:[/] a versão anterior de {plan.Package} não volta para ~mods, porque não ficou uma cópia dela, ou a que ficou mudou.");
            }
            if (!IsConfirmed(parse, plan)) return Task.FromResult(CliContext.NeedsDecision);
            var result = workspace.Installer.Rollback(path, plan.Code, plan.PackageFiles.Count > 0, backupFolder);
            AnsiConsole.MarkupLine("[green]Desfeito.[/]");
            PrintKept(plan.EmptyFolders.Except(result.RemovedFolders, StringComparer.OrdinalIgnoreCase), workspace.Game.Paks);
            if (result.UndeletedFiles.Count > 0)
            {
                AnsiConsole.MarkupLineInterpolated($"[yellow]Não consegui apagar estes arquivos, que mudaram depois do plano ou estão em uso; o jogo não os lê, e você pode apagá-los à mão:[/]");
                foreach (var file in result.UndeletedFiles) CliContext.WriteUnwrapped("  " + file);
            }
            else if (plan.PackageFolder is { } folder && plan.PackageFiles.Count == 0)
            {
                AnsiConsole.MarkupLineInterpolated($"[grey]O pacote continua em {folder}. Para apagá-lo também, desfaça com --delete-package.[/]");
            }
            return Task.FromResult(CliContext.Ok);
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
            AnsiConsole.MarkupLineInterpolated($"[bold]{record.Package}[/], {record.StartedAt:yyyy-MM-dd HH:mm} ({state}); tirou {(record.Disabled.Count == 0 ? "nenhum mod" : string.Join(", ", record.Disabled))}");
            CliContext.WriteUnwrapped("  " + path);
        }
        if (records.Any(r => r.Record.UndoneAt is null)) AnsiConsole.WriteLine("Para desfazer a mais recente de um pacote: sbmod rollback <pacote>");
    }

    /// <summary>Um bloco por mod, com o que acontece com os arquivos dele: de onde saem e para onde vão.</summary>
    private static void Print(InstallPlan plan, string paks)
    {
        // Dentro de Paks, o caminho a partir dela; fora, o caminho inteiro.
        string Show(string path) => GameLayout.IsIn(paks, path) ? Path.GetRelativePath(paks, path) : path;
        foreach (var group in plan.Steps.GroupBy(s => (s.Mod, s.Kind, From: Path.GetDirectoryName(s.Source)!, To: s.Target.Length == 0 ? "" : Path.GetDirectoryName(s.Target)!)))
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
            var folders = string.Join(", ", plan.EmptyFolders.Select(f => Path.GetRelativePath(paks, f)));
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

    /// <summary>As pastas que o plano ia tirar e que continuam lá, se houver.</summary>
    private static void PrintKept(IEnumerable<string> folders, string paks)
    {
        var kept = folders.Select(f => Path.GetRelativePath(paks, f)).ToList();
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

    /// <summary>A regra 1 da §4.2: sem um "sim" explícito, nada acontece.</summary>
    private static bool IsConfirmed(ParseResult parse, InstallPlan plan)
    {
        if (parse.GetValue(Confirm) is { } code)
        {
            if (code == plan.Code) return true;
            AnsiConsole.MarkupLineInterpolated($"[yellow]O código {code} não é o deste plano.[/] Nada foi feito. Confira o plano acima e, se estiver certo, rode de novo com --confirm {plan.Code}");
            return false;
        }
        if (!AnsiConsole.Profile.Capabilities.Interactive || Console.IsInputRedirected)
        {
            AnsiConsole.MarkupLineInterpolated($"Nada foi feito. Para confirmar este plano, rode de novo com [bold]--confirm {plan.Code}[/]");
            return false;
        }
        AnsiConsole.MarkupLineInterpolated($"Feche o jogo antes de continuar. {Promise(plan)}");
        if (AnsiConsole.Prompt(new TextPrompt<string>($"Digite [bold]{Yes}[/] para confirmar:").AllowEmpty()).Trim().Equals(Yes, StringComparison.OrdinalIgnoreCase)) return true;
        AnsiConsole.MarkupLine("Nada foi feito.");
        return false;
    }
}

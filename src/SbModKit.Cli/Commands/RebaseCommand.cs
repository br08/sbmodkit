using System.CommandLine;
using SbModKit.Core.Domain;
using SbModKit.Diff;
using SbModKit.Merge;
using SbModKit.Workspace;
using Spectre.Console;

namespace SbModKit.Cli.Commands;

/// <summary><c>sbmod rebase</c>: refaz um pacote depois de uma atualização do jogo (F7).</summary>
internal static class RebaseCommand
{
    private const int Limit = 15;

    public static Command Create()
    {
        var package = new Argument<string?>("pacote") { Description = "Nome do pacote, ou a pasta dele. Sem isto, lista os pacotes e diz quais precisam ser refeitos.", Arity = ArgumentArity.ZeroOrOne };
        var keep = new Option<bool>("--keep-reversions") { Description = "Mantém as mudanças dos mods que só trazem de volta a versão anterior do jogo." };
        var resolutions = new Option<string?>("--resolutions") { Description = "Arquivo com as decisões dos conflitos novos.", HelpName = "res.json" };
        var prefer = new Option<string?>("--prefer") { Description = "Nos conflitos ainda sem decisão, vale este mod.", HelpName = "mod" };
        var all = new Option<bool>("--all") { Description = "Não abrevia listas longas." };
        var dryRun = new Option<bool>("--dry-run") { Description = "Só mostra o que seria feito." };
        var replace = new Option<bool>("--replace") { Description = "Grava também por cima de uma cópia que você guardou na pasta de saída com o nome do pacote. Sem isto, o comando recusa." };
        var command = new Command("rebase", "Refaz um pacote sobre a versão atual do jogo, com as mesmas decisões.") { package, keep, resolutions, prefer, all, dryRun, replace };
        command.SetWorkspaceAction(async (workspace, parse, cancellation) =>
        {
            if (parse.GetValue(package) is not { } name)
            {
                List(workspace);
                return CliContext.Ok;
            }
            var plan = await workspace.PlanRebaseAsync(name, parse.GetValue(keep), cancellation);
            Print(plan, workspace.Build, parse.GetValue(all) ? int.MaxValue : Limit);
            // Refazer é gerar de novo este mesmo pacote, ainda que os mods dele tenham mudado de nome. Só uma cópia que o
            // usuário guardou com o mesmo nome pede --replace.
            var replaces = parse.GetValue(replace) || workspace.FindPackageClash(plan.Manifest.Package, plan.Manifest.Kind, plan.Manifest.Inputs.Select(i => i.Mod))?.SavedAt is null;
            if (plan.Merge is { } merge)
            {
                MergeFlow.Print(merge, parse.GetValue(all));
                if (parse.GetValue(dryRun)) return CliContext.Ok;
                // Uma decisão nova no arquivo vale mais que a do manifesto.
                var choices = new Dictionary<string, Choice>(plan.Choices);
                foreach (var (id, choice) in MergeFlow.Load(parse.GetValue(resolutions), merge)) choices[id] = choice;
                return await MergeFlow.FinishAsync(workspace, merge, plan.Manifest.Package, choices, parse.GetValue(prefer), replaces, cancellation);
            }
            EditCommand.Print(plan.Edit!);
            return parse.GetValue(dryRun) ? CliContext.Ok : await EditCommand.BuildAsync(workspace, plan.Edit!, plan.Manifest.Package, replaces, cancellation);
        });
        return command;
    }

    private static void List(SbWorkspace workspace)
    {
        AnsiConsole.MarkupLineInterpolated($"Versão instalada do jogo: compilada em {workspace.Build.CompiledAt:yyyy-MM-dd}");
        var packages = workspace.FindPackages();
        if (packages.Count == 0) AnsiConsole.MarkupLineInterpolated($"Nenhum pacote gerado em {workspace.OutputDirectory} nem em ~mods.");
        foreach (var package in packages)
        {
            var state = package.IsCurrent ? "[green]em dia[/]" : $"[yellow]feito para a versão de {package.Manifest.Game.CompiledAt:yyyy-MM-dd}; refaça com: sbmod rebase {Markup.Escape(package.Manifest.Package)}[/]";
            AnsiConsole.MarkupLine($"  [bold]{Markup.Escape(package.Manifest.Package)}[/]{(package.IsInstalled ? " [grey](instalado)[/]" : "")}: {state}");
        }
    }

    private static void Print(RebasePlan plan, GameBuild build, int limit)
    {
        var manifest = plan.Manifest;
        AnsiConsole.MarkupLineInterpolated($"[bold]{manifest.Package}[/], feito para {(manifest.Game.Id == build.Id ? "a versão atual do jogo" : $"a versão de {manifest.Game.CompiledAt:yyyy-MM-dd}")}, refeito sobre a de {build.CompiledAt:yyyy-MM-dd}");
        foreach (var note in plan.Notes) AnsiConsole.MarkupLineInterpolated($"[red]![/] {note}");
        if (plan.Reverted.Count > 0)
        {
            AnsiConsole.MarkupLineInterpolated($"{MergeReport.Count(plan.Reverted.Count, "mudança fica de fora porque só desfaria", "mudanças ficam de fora porque só desfariam")} a atualização do jogo (use --keep-reversions para mantê-las):");
            foreach (var change in plan.Reverted.Take(limit)) AnsiConsole.MarkupLineInterpolated($"  [red]-[/] {ChangeText.Address(change.Path)}: {ChangeText.Values(change, 90)}");
            if (plan.Reverted.Count > limit) AnsiConsole.MarkupLineInterpolated($"  [grey]… e mais {plan.Reverted.Count - limit} (use --all para ver todas)[/]");
        }
        if (plan.Choices.Count > 0) AnsiConsole.MarkupLineInterpolated($"{MergeReport.Count(plan.Choices.Count, "conflito já decidido antes", "conflitos já decididos antes")}");
        foreach (var decision in plan.Unused.Take(limit)) AnsiConsole.MarkupLineInterpolated($"  [grey]{ChangeText.Address(decision.Path)}: a decisão anterior não se aplica mais[/]");
        if (plan.Unused.Count > limit) AnsiConsole.MarkupLineInterpolated($"  [grey]… e mais {plan.Unused.Count - limit}[/]");
    }
}

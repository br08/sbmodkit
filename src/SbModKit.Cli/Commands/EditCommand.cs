using System.CommandLine;
using SbModKit.Core.Domain;
using SbModKit.Diff;
using SbModKit.Workspace;
using Spectre.Console;

namespace SbModKit.Cli.Commands;

/// <summary><c>sbmod edit</c>: gera uma versão do mod sem alguns grupos ou com valores trocados (F4).</summary>
internal static class EditCommand
{
    private const int DependentLimit = 20;

    public static Command Create()
    {
        var mod = new Argument<string>("mod") { Description = "Nome do mod, ou o caminho de um zip, 7z, rar ou .utoc que não está instalado. Se o arquivo traz mais de um mod, ponha o nome dele no fim: Cabelos.zip/Azul_P." };
        var off = new Option<string[]>("--off") { Description = "Desliga um grupo, pelo número ou pelo nome que aparece no diff, ou uma mudança só, pelo código. Pode repetir.", HelpName = "grupo" };
        var set = new Option<string[]>("--set") { Description = "Troca um valor: Tabela/Linha/Campo=valor, ou o código da mudança no lugar do endereço. Pode repetir.", HelpName = "entrada=valor" };
        var name = new Option<string?>("--out") { Description = "Nome do pacote. Padrão: <mod>_edited_P. O pacote aparece no programa com o nome dado; os arquivos levam também o final _P, se faltar.", HelpName = "nome" };
        var dryRun = new Option<bool>("--dry-run") { Description = "Só mostra o que seria feito." };
        var replace = new Option<bool>("--replace") { Description = "Grava por cima de um pacote com o mesmo nome feito de outros mods, ou de outro tipo, ou de uma cópia que você guardou ali. Sem isto, o comando recusa." };
        var keepBroken = FixReport.CreateOption();
        var command = new Command("edit", "Gera uma versão do mod sem alguns grupos de mudanças ou com valores trocados. Células de JSON malformado saem consertadas. O mod original não é tocado.") { mod, off, set, keepBroken, name, dryRun, replace };
        command.SetWorkspaceAction(async (workspace, parse, cancellation) =>
        {
            var request = new EditRequest { Off = parse.GetValue(off) ?? [], Set = parse.GetValue(set) ?? [], KeepBrokenJson = parse.GetValue(keepBroken) };
            var package = await workspace.FindModAsync(parse.GetRequiredValue(mod), cancellation);
            // Sem pedir nada, ainda dá para gerar o mod só com as células malformadas consertadas.
            if (request.Off.Count == 0 && request.Set.Count == 0 && (request.KeepBrokenJson || !(await workspace.Differ.DiffAsync(package, cancellation: cancellation)).FixedCells.Any()))
            {
                AnsiConsole.MarkupLine("Diga o que mudar com [bold]--off[/] ou [bold]--set[/]. Os grupos do mod aparecem em [bold]sbmod diff[/].");
                return CliContext.NeedsDecision;
            }
            var plan = await workspace.PlanEditAsync(package, request, cancellation);
            Print(plan);
            if (parse.GetValue(dryRun)) return CliContext.Ok;

            return await BuildAsync(workspace, plan, parse.GetValue(name), parse.GetValue(replace), cancellation);
        });
        return command;
    }

    /// <summary>Gera o pacote de uma edição e mostra onde ele ficou.</summary>
    /// <param name="replace">Grava por cima de outro pacote com o mesmo nome.</param>
    public static async Task<int> BuildAsync(SbWorkspace workspace, EditPlan plan, string? name, bool replace, CancellationToken cancellation)
    {
        AnsiConsole.WriteLine();
        var built = await AnsiConsole.Status().StartAsync("Gerando o pacote e conferindo o resultado…", _ => workspace.BuildEditAsync(plan, name, replace, cancellation));
        AnsiConsole.MarkupLineInterpolated($"[green]Pacote conferido:[/] difere do jogo exatamente {(plan.Accepted.Count == 1 ? "pela mudança acima" : $"pelas {plan.Accepted.Count} mudanças acima")}.");
        foreach (var file in built.Files) AnsiConsole.MarkupLineInterpolated($"  {file}");
        foreach (var note in PackageNeeds.Describe(built.Manifest, workspace.Names)) AnsiConsole.MarkupLineInterpolated($"[yellow]![/] {note}");
        AnsiConsole.MarkupLineInterpolated($"Nada foi instalado. Para pôr no jogo no lugar de {plan.Mod.Name}: sbmod install {built.Manifest.Package}");
        return CliContext.Ok;
    }

    public static void Print(EditPlan plan)
    {
        AnsiConsole.MarkupLineInterpolated($"[bold]{plan.Mod.Id}[/]");
        FixReport.Print(plan.FixedCells.Select(f => ((string?)null, f)));
        if (plan.Off.Count > 0)
        {
            AnsiConsole.MarkupLine("Desligado:");
            PrintGroups(plan, "[red]-[/]", plan.Off);
        }
        if (plan.Dependents.Count > 0)
        {
            AnsiConsole.MarkupLine("Isso também desfaz:");
            foreach (var dependent in plan.Dependents.Take(DependentLimit)) AnsiConsole.MarkupLineInterpolated($"  [red]-[/] {ChangeText.Address(dependent.Change.Path)} [grey]({dependent.Reason})[/]");
            if (plan.Dependents.Count > DependentLimit) AnsiConsole.MarkupLineInterpolated($"  [grey]… e mais {plan.Dependents.Count - DependentLimit}[/]");
        }
        if (plan.Custom.Count > 0)
        {
            AnsiConsole.MarkupLine("Valores trocados:");
            foreach (var custom in plan.Custom)
            {
                // Digitar o valor do jogo desfaz a mudança, e aí ela não está mais entre as aceitas.
                var change = plan.Accepted.FirstOrDefault(c => c.Path.Equals(custom.Path) || c.Path.Contains(custom.Path));
                AnsiConsole.MarkupLineInterpolated($"  [yellow]~[/] {ChangeText.Address(custom.Path)}: {(change is null ? $"{custom.Text} [igual ao jogo]" : change.Path.Equals(custom.Path) ? ChangeText.Values(change) : custom.Text)}");
            }
        }
        if (plan.Groups.SelectMany(g => g.Changes).Any(plan.Accepted.Contains)) AnsiConsole.MarkupLine("Continua ligado:");
        PrintGroups(plan, "[green]+[/]", plan.Accepted);
        foreach (var warning in plan.Warnings) AnsiConsole.MarkupLineInterpolated($"[red]![/] {warning}");
    }

    /// <summary>Os grupos que têm alguma das mudanças, com quantas são quando não são todas.</summary>
    private static void PrintGroups(EditPlan plan, string sign, IEnumerable<Change> changes)
    {
        var wanted = changes.ToHashSet();
        for (var i = 0; i < plan.Groups.Count; i++)
        {
            var group = plan.Groups[i];
            var found = group.Changes.Count(wanted.Contains);
            if (found > 0) AnsiConsole.MarkupLine($"  {sign} {i + 1} {Markup.Escape(group.Title)} [grey]({(found == group.Changes.Count ? "" : $"{found} de ")}{Count(group.Changes.Count)})[/]");
        }
    }

    private static string Count(int changes) => changes == 1 ? "1 mudança" : $"{changes} mudanças";
}

using System.CommandLine;
using SbModKit.Core;
using SbModKit.Install;
using SbModKit.Workspace;
using Spectre.Console;

namespace SbModKit.Cli.Commands;

/// <summary><c>sbmod profile</c>: guarda conjuntos de mods e troca de um para outro (F9).</summary>
internal static class ProfileCommand
{
    public static Command Create()
    {
        var command = new Command("profile", "Guarda quais mods estão ligados em ~mods e troca de um conjunto para outro. Sem subcomando, lista os perfis e o que cada troca faria.")
        {
            CreateSave(), CreateUse(), CreateUndo(), CreateRename(), CreateDelete(),
        };
        command.SetWorkspaceAction(async (workspace, _, cancellation) =>
        {
            List(await workspace.Profiles.ViewAsync(cancellation: cancellation));
            return CliContext.Ok;
        });
        return command;
    }

    private static Argument<string> Name(string description = "Nome do perfil, sem diferenciar maiúsculas.") => new("nome") { Description = description };

    private static Command CreateSave()
    {
        var name = Name("Nome do perfil. Com espaços, entre aspas.");
        var replace = new Option<bool>("--replace") { Description = "Guarda por cima de um perfil com o mesmo nome." };
        var command = new Command("save", "Guarda os mods que estão ligados agora, com o lugar de cada um. Não mexe em ~mods.") { name, replace };
        command.SetWorkspaceAction(async (workspace, parse, cancellation) =>
        {
            var (given, overwrite) = (parse.GetRequiredValue(name), parse.GetValue(replace));
            if (!overwrite && workspace.Profiles.FindName(given) is { } taken)
            {
                AnsiConsole.MarkupLineInterpolated($"[yellow]Já existe um perfil chamado {taken}.[/] Nada foi guardado. Para guardar por cima dele, rode de novo com --replace.");
                return CliContext.NeedsDecision;
            }
            var profile = await workspace.Profiles.SaveAsync(given, overwrite, cancellation);
            AnsiConsole.MarkupLineInterpolated($"[green]Guardado.[/] {Mods(profile.Mods.Count(m => m.IsOn), "ligado")} em [bold]{profile.Name}[/]. Para voltar a este conjunto:");
            CliContext.WriteUnwrapped($"  sbmod profile use \"{profile.Name}\"");
            return CliContext.Ok;
        });
        return command;
    }

    private static Command CreateUse()
    {
        var name = Name();
        var command = new Command("use", "Deixa ~mods como estava quando o perfil foi guardado: o que não é dele vai para ~mods_disabled, e o que é dele volta. Mostra o plano e pede confirmação.") { name, Confirmation.Option };
        command.SetWorkspaceAction(async (workspace, parse, cancellation) =>
        {
            var preview = await workspace.Profiles.PlanAsync(parse.GetRequiredValue(name), cancellation);
            var plan = preview.Plan;
            if (plan.Steps.Count == 0)
            {
                AnsiConsole.MarkupLineInterpolated($"Não há nada a mover: os mods ligados já são os do perfil [bold]{plan.Profile}[/].");
                PrintDifferences(preview, workspace.Game.Paks);
                return CliContext.Ok;
            }
            AnsiConsole.MarkupLineInterpolated($"Trocar para o perfil [bold]{plan.Profile}[/]: {Summary(plan)}");
            Print(plan, workspace.Game.Paks);
            PrintDifferences(preview, workspace.Game.Paks);
            if (!preview.IsSaved) AnsiConsole.MarkupLine("[yellow]Atenção:[/] o conjunto de agora não está guardado em nenhum perfil. Para poder voltar a ele quando quiser, guarde-o antes: sbmod profile save <nome>");
            if (!Confirmation.IsGiven(parse, plan.Code, Promise(plan))) return CliContext.NeedsDecision;

            workspace.Profiles.Execute(preview, plan.Code);
            AnsiConsole.MarkupLine("[green]Trocado.[/] Para desfazer esta troca:");
            CliContext.WriteUnwrapped("  sbmod profile undo");
            return CliContext.Ok;
        });
        return command;
    }

    private static Command CreateUndo()
    {
        var command = new Command("undo", "Desfaz a última troca de perfil, se os mods não mudaram de lugar depois dela. Mostra o plano e pede confirmação.") { Confirmation.Option };
        command.SetWorkspaceAction((workspace, parse, _) =>
        {
            var preview = workspace.Profiles.PlanUndo();
            var plan = preview.Plan;
            AnsiConsole.MarkupLineInterpolated($"Desfazer a troca para o perfil [bold]{plan.Profile}[/], feita em {SwitchRecord.Load(preview.Record!).StartedAt:yyyy-MM-dd HH:mm}: {Summary(plan)}");
            Print(plan, workspace.Game.Paks);
            if (!Confirmation.IsGiven(parse, plan.Code, Promise(plan))) return Task.FromResult(CliContext.NeedsDecision);
            workspace.Profiles.Execute(preview, plan.Code);
            AnsiConsole.MarkupLine("[green]Desfeito.[/] Os mods estão como antes da troca.");
            return Task.FromResult(CliContext.Ok);
        });
        return command;
    }

    private static Command CreateRename()
    {
        var name = Name();
        var newName = new Argument<string>("novo-nome") { Description = "O nome novo." };
        var command = new Command("rename", "Dá outro nome a um perfil. Não mexe nos mods.") { name, newName };
        command.SetWorkspaceAction((workspace, parse, _) =>
        {
            AnsiConsole.MarkupLineInterpolated($"O perfil agora se chama [bold]{workspace.Profiles.Rename(parse.GetRequiredValue(name), parse.GetRequiredValue(newName))}[/].");
            return Task.FromResult(CliContext.Ok);
        });
        return command;
    }

    private static Command CreateDelete()
    {
        var name = Name();
        var command = new Command("delete", "Apaga um perfil. Os mods ficam onde estão.") { name };
        command.SetWorkspaceAction((workspace, parse, _) =>
        {
            AnsiConsole.MarkupLineInterpolated($"O perfil [bold]{workspace.Profiles.Delete(parse.GetRequiredValue(name))}[/] foi apagado. Os mods ficaram onde estavam.");
            return Task.FromResult(CliContext.Ok);
        });
        return command;
    }

    private static void List(ProfileOverview view)
    {
        if (view.Interruption is not null) AnsiConsole.MarkupLineInterpolated($"[red]![/] {view.Interruption}");
        if (view.Profiles.Count == 0) AnsiConsole.MarkupLine("Nenhum perfil guardado ainda.");
        foreach (var state in view.Profiles)
        {
            AnsiConsole.MarkupLineInterpolated($"[bold]{state.Profile.Name}[/], {Mods(state.Profile.Mods.Count(m => m.IsOn), "ligado")}, guardado em {state.Profile.SavedAt.ToLocalTime():yyyy-MM-dd HH:mm}");
            if (state.IsCurrent) AnsiConsole.MarkupLine("  [green]é o de agora[/]");
            else if (state.IsCurrentWithChanges) AnsiConsole.MarkupLine("  [green]é o de agora[/], com diferenças");
            else if (state.Plan is { } plan) AnsiConsole.MarkupLineInterpolated($"  trocar para ele: {Summary(plan)}");
            else if (state.Problem is { } problem) AnsiConsole.MarkupLineInterpolated($"  [yellow]{problem}[/]");
            if (state.Plan is { Missing.Count: > 0 } lacking) AnsiConsole.MarkupLineInterpolated($"  [yellow]faltam {lacking.Missing.Count}:[/] {Some(lacking.Missing)}");
            if (state.Plan is { Changed.Count: > 0 } updated) AnsiConsole.MarkupLineInterpolated($"  [yellow]mudaram desde então {updated.Changed.Count}:[/] {Some(updated.Changed)}");
        }
        foreach (var problem in view.Unreadable) AnsiConsole.MarkupLineInterpolated($"[yellow]![/] {problem}");
        if (view.StillLoaded.Count > 0) AnsiConsole.MarkupLineInterpolated($"[yellow]![/] {(view.StillLoaded.Count == 1 ? "1 mod está" : $"{view.StillLoaded.Count} mods estão")} em ~mods_disabled sem {GameLayout.DisabledSuffix} no fim do nome dos arquivos, e o jogo provavelmente ainda carrega: {Some(view.StillLoaded)}");
        if (view.Interruption is null && !view.IsSaved)
        {
            AnsiConsole.MarkupLineInterpolated($"O conjunto de agora, com {Mods(view.ModsOn, "ligado")}, {(view.IsAlmostSaved ? "não é exatamente o de nenhum perfil" : "não está guardado em nenhum perfil")}. Para guardá-lo: sbmod profile save <nome>");
        }
        if (view.LastSwitch is not { } last) return;
        AnsiConsole.MarkupLineInterpolated($"Última troca: para [bold]{last.Record.Profile}[/], em {last.Record.StartedAt:yyyy-MM-dd HH:mm}. {last.Problem ?? "Para desfazê-la: sbmod profile undo"}");
    }

    /// <summary>Um bloco por tipo de mudança, com uma linha por mod.</summary>
    private static void Print(SwitchPlan plan, string paks)
    {
        var moves = plan.Moves.GroupBy(m => (m.Mod, From: Path.GetDirectoryName(m.Source)!, To: Path.GetDirectoryName(m.Target)!, On: !GameLayout.IsDisabledName(m.Target), WasOn: !GameLayout.IsDisabledName(m.Source))).ToList();
        foreach (var kind in moves.GroupBy(m => (m.Key.WasOn, m.Key.On) switch { (true, false) => "sai", (false, true) => "entra", _ => "muda" }).OrderBy(k => k.Key, StringComparer.Ordinal))
        {
            foreach (var group in kind)
            {
                var (from, to) = (Path.GetRelativePath(paks, group.Key.From), Path.GetRelativePath(paks, group.Key.To));
                AnsiConsole.MarkupLineInterpolated($"  {kind.Key,-6} [bold]{group.Key.Mod}[/]: {(from == to ? $"{from}, com outro nome" : $"{from} → {to}")}");
            }
        }
        if (plan.EmptyFolders.Count > 0) AnsiConsole.MarkupLineInterpolated($"  {"tira",-6} {(plan.EmptyFolders.Count == 1 ? "a pasta que fica vazia" : $"as {plan.EmptyFolders.Count} pastas que ficam vazias")}: {string.Join(", ", plan.EmptyFolders.Select(f => Path.GetRelativePath(paks, f)))}");
    }

    /// <summary>No que o resultado não vai ser igual ao que foi guardado.</summary>
    private static void PrintDifferences(SwitchPreview preview, string paks)
    {
        foreach (var (mod, archives) in preview.Missing)
        {
            AnsiConsole.MarkupLineInterpolated($"[yellow]![/] [bold]{mod}[/] não está mais em ~mods nem em ~mods_disabled; {(archives.Count == 0 ? "a troca é feita sem ele" : $"há {Path.GetRelativePath(paks, archives[0])}, com o nome dele: a troca não extrai arquivos compactados, então extraia-o antes se quiser o mod")}");
        }
        foreach (var mod in preview.Plan.Changed) AnsiConsole.MarkupLineInterpolated($"[yellow]![/] [bold]{mod}[/] foi atualizado ou trocado depois que o perfil foi guardado; vale a versão de agora");
    }

    private static string Summary(SwitchPlan plan) => string.Join(", ", new[]
    {
        Part(plan.Count(SwitchChange.Leaves), "sai", "saem"), Part(plan.Count(SwitchChange.Enters), "entra", "entram"), Part(plan.Count(SwitchChange.Moves), "muda de lugar", "mudam de lugar"),
    }.OfType<string>());

    private static string? Part(int count, string one, string many) => count == 0 ? null : $"{count} {(count == 1 ? one : many)}";

    private static string Mods(int count, string state) => count == 1 ? $"1 mod {state}" : $"{count} mods {state}s";

    private static string Some(IReadOnlyList<string> mods) => string.Join(", ", mods.Take(5)) + (mods.Count > 5 ? $" e mais {mods.Count - 5}" : "");

    private static string Promise(SwitchPlan plan) => plan.IsUndo
        ? "Nenhum arquivo é apagado: cada mod volta para onde estava antes da troca."
        : "Nenhum arquivo é apagado: o que sai vai para ~mods_disabled, e sbmod profile undo desfaz a troca.";
}

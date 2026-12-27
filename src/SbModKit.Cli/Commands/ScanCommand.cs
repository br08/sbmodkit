using System.CommandLine;
using SbModKit.Core.Domain;
using SbModKit.Install;
using Spectre.Console;

namespace SbModKit.Cli.Commands;

/// <summary><c>sbmod scan</c>: inventário e matriz de sobreposição (F1).</summary>
internal static class ScanCommand
{
    private static readonly (ModKind Kind, string Title)[] Sections =
    [
        (ModKind.Zen, "Mods em ~mods (IoStore)"),
        (ModKind.LegacyPak, "Mods em ~mods (pak legacy)"),
        (ModKind.LogicMod, "LogicMods (Blueprints do UE4SS)"),
        (ModKind.Ue4ssLua, "Mods do UE4SS"),
        (ModKind.CpsPlugin, "Plugins do CPS"),
        (ModKind.DllProxy, "DLLs carregadoras"),
    ];

    public static Command Create()
    {
        var json = new Option<bool>("--json") { Description = "Imprime o inventário completo em JSON." };
        var all = new Option<bool>("--all") { Description = "Lista todos os mods, não só o resumo." };
        var command = new Command("scan", "Inventário dos mods instalados e dos assets fornecidos por mais de um.") { json, all };
        command.SetWorkspaceAction(async (workspace, parse, cancellation) =>
        {
            var inventory = await workspace.ScanAsync(cancellation: cancellation);
            if (parse.GetValue(json))
            {
                CliContext.WriteJson(ToJson(inventory));
                return CliContext.Ok;
            }
            Print(inventory, parse.GetValue(all));
            return CliContext.Ok;
        });
        return command;
    }

    internal static object ToJson(Inventory inventory) => new
    {
        game = inventory.Game.Root,
        build = new { inventory.Build.Id, inventory.Build.CompiledAt },
        mods = inventory.Mods,
        overlaps = inventory.Overlaps().Select(o => (Entry: o, Precedence: LoadOrder.Of(o))).Select(x => new
        {
            x.Entry.GamePath,
            x.Entry.AssetClass,
            x.Entry.ClassIsGuess,
            providedBy = x.Entry.ProvidedBy.Select(m => m.Id),
            winner = x.Precedence.Winner?.Id,
            doubt = x.Precedence.Doubt,
        }),
        keyClashes = inventory.KeyClashes().Select(c => new { c.Key.Text, c.Key.Key, c.Key.Modifiers, mods = c.Mods.Select(m => m.Id) }),
        warnings = inventory.Warnings,
    };

    private static void Print(Inventory inventory, bool all)
    {
        AnsiConsole.MarkupLineInterpolated($"Jogo: [bold]{inventory.Game.Root}[/]");
        AnsiConsole.MarkupLineInterpolated($"Build: [bold]{inventory.Build.ShortId}[/], compilado em {inventory.Build.CompiledAt:yyyy-MM-dd}");
        AnsiConsole.WriteLine();

        foreach (var (kind, title) in Sections)
        {
            var mods = inventory.Mods.Where(m => m.Kind == kind).ToList();
            if (mods.Count == 0) continue;
            var off = mods.Count(m => !m.Enabled);
            AnsiConsole.MarkupLineInterpolated($"[bold]{title}[/]: {mods.Count}{(off > 0 ? $" ({off} desligado{(off > 1 ? "s" : "")})" : "")}");
            // Mods em pak costumam passar de cem; os outros tipos cabem na tela.
            if (!all && mods.Count > 20) continue;
            foreach (var mod in mods.OrderBy(m => m.Id, StringComparer.OrdinalIgnoreCase))
            {
                PrintMod(mod);
                if (mod.Config is { } config) PrintConfig(config, "    ");
            }
        }
        PrintOverlaps(inventory);
        PrintKeyClashes(inventory);
        if (inventory.Mods.Count(Installer.IsInOtherFolder) is > 0 and var misplaced) AnsiConsole.MarkupLineInterpolated($"[yellow]{MergeReport.Count(misplaced, "mod está numa pasta", "mods estão em pastas")} com outro nome.[/] Para dar às pastas o nome dos mods: sbmod folders");
        PrintWarnings(inventory);
    }

    private static void PrintMod(ModPackage mod)
    {
        var notes = new List<string>();
        if (mod.KnownName is { } name) notes.Add(name);
        if (mod.Assets.Count > 0) notes.Add($"{mod.Assets.Count} asset{(mod.Assets.Count > 1 ? "s" : "")}");
        if (mod.Detail is not null) notes.Add(mod.Detail);
        if (mod.Archive?.PublishedAt is { } date) notes.Add($"publicado em {date:yyyy-MM-dd}");
        if (!mod.Enabled) notes.Add($"desligado: {mod.EnabledSource}");
        var id = mod.Enabled ? Markup.Escape(mod.Id) : $"[grey]{Markup.Escape(mod.Id)}[/]";
        AnsiConsole.MarkupLine($"  {id}{(notes.Count > 0 ? $" [grey]({Markup.Escape(string.Join("; ", notes))})[/]" : "")}");
    }

    /// <summary>As configurações de um script, arquivo por arquivo, e as teclas dele.</summary>
    /// <param name="limit">Quantas configurações mostrar de cada arquivo.</param>
    public static void PrintConfig(ScriptConfig config, string indent, int limit = int.MaxValue)
    {
        foreach (var file in config.Settings.GroupBy(s => s.File))
        {
            AnsiConsole.MarkupLineInterpolated($"{indent}{file.Key}: {MergeReport.Count(file.Count(), "configuração", "configurações")}");
            foreach (var setting in file.Take(limit))
            {
                var section = setting.Section is null ? "" : $"[{setting.Section}] ";
                AnsiConsole.MarkupLine($"{indent}  {Markup.Escape(section + setting.Text)}{(setting.Comment is { } comment ? $" [grey]· {Markup.Escape(comment)}[/]" : "")}");
            }
            if (file.Count() > limit) AnsiConsole.MarkupLineInterpolated($"{indent}  [grey]… e mais {file.Count() - limit}[/]");
        }
        if (config.Keys.Count > 0) AnsiConsole.MarkupLineInterpolated($"{indent}Teclas: {ScriptText.KeysOf(config)}");
    }

    private static void PrintKeyClashes(Inventory inventory)
    {
        if (!inventory.Mods.Any(m => m.Enabled && m.Config is { Keys.Count: > 0 })) return;
        var clashes = inventory.KeyClashes();
        AnsiConsole.WriteLine();
        if (clashes.Count == 0)
        {
            AnsiConsole.MarkupLine("[green]Nenhuma tecla é usada por mais de um mod ligado do UE4SS.[/]");
            return;
        }
        AnsiConsole.MarkupLineInterpolated($"[bold]{MergeReport.Count(clashes.Count, "tecla usada", "teclas usadas")} por mais de um mod ligado do UE4SS[/] (com ela, os dois agem juntos):");
        foreach (var clash in clashes) AnsiConsole.MarkupLineInterpolated($"  [yellow]{clash.Key.Text}[/] ← {string.Join(", ", clash.Mods.Select(m => m.Id))}");
    }

    private static void PrintOverlaps(Inventory inventory)
    {
        var overlaps = inventory.Overlaps();
        AnsiConsole.WriteLine();
        if (overlaps.Count == 0)
        {
            AnsiConsole.MarkupLine("[green]Nenhum asset é fornecido por mais de um mod ligado.[/]");
            return;
        }
        AnsiConsole.MarkupLineInterpolated($"[bold]{overlaps.Count} assets fornecidos por mais de um mod[/] (sem merge, o jogo usa só a versão de um deles: {LoadOrder.Rule}):");
        // O mesmo par de mods costuma repetir várias texturas; junta tudo numa entrada só.
        foreach (var group in overlaps.GroupBy(o => string.Join('\n', o.ProvidedBy.Select(m => m.Id))).OrderByDescending(g => g.Any(o => o.AssetClass == "DataTable")))
        {
            AnsiConsole.WriteLine();
            foreach (var asset in group.Take(6))
            {
                AnsiConsole.MarkupLine($"  [yellow]{Markup.Escape(asset.GamePath)}[/] [grey]{Markup.Escape(asset.AssetClass)}{(asset.ClassIsGuess ? " (pelo nome)" : "")}[/]");
            }
            if (group.Count() > 6) AnsiConsole.MarkupLineInterpolated($"  [grey]… e mais {group.Count() - 6}[/]");
            var precedence = LoadOrder.Of(group.First().ProvidedBy, [.. group.Select(o => o.GamePath)]);
            foreach (var mod in group.First().ProvidedBy)
            {
                AnsiConsole.MarkupLine($"    ← {Markup.Escape(mod.Id)}{(precedence.Winner?.Id == mod.Id ? " [green](vale hoje)[/]" : "")}");
            }
            if (precedence.Doubt is { } doubt) AnsiConsole.MarkupLineInterpolated($"    [grey]Não dá para saber qual vale: {doubt}.[/]");
        }

        var losses = LoadOrder.LossesOf(overlaps);
        var idle = inventory.Mods.Where(m => m.Enabled && losses.TryGetValue(m.Id, out var l) && l.HasNoEffect).ToList();
        if (idle.Count == 0) return;
        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLineInterpolated($"[bold]{MergeReport.Count(idle.Count, "mod não tem efeito hoje", "mods não têm efeito hoje")}[/]: em todos os arquivos deles, vale outro mod.");
        foreach (var mod in idle) AnsiConsole.MarkupLineInterpolated($"  {mod.Id} [grey]← vale {LoadOrder.NamesOf(losses[mod.Id].Winners)}[/]");
    }

    private static void PrintWarnings(Inventory inventory)
    {
        if (inventory.Warnings.Count == 0) return;
        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine("[bold]Avisos[/]");
        foreach (var warning in inventory.Warnings) AnsiConsole.MarkupLineInterpolated($"  [red]![/] {warning.Subject}: {warning.Message}");
    }
}

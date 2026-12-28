using System.CommandLine;
using SbModKit.Core.Domain;
using SbModKit.Install;
using Spectre.Console;

namespace SbModKit.Cli.Commands;

/// <summary><c>sbmod scan</c>: inventário e matriz de sobreposição (F1).</summary>
internal static class ScanCommand
{
    private static (ModKind Kind, string Title)[] Sections =>
    [
        (ModKind.Zen, Tr("Mods in ~mods (IoStore)")),
        (ModKind.LegacyPak, Tr("Mods in ~mods (legacy pak)")),
        (ModKind.LogicMod, Tr("LogicMods (UE4SS Blueprints)")),
        (ModKind.Ue4ssLua, Tr("UE4SS mods")),
        (ModKind.CpsPlugin, Tr("CPS plugins")),
        (ModKind.DllProxy, Tr("Loader DLLs")),
    ];

    public static Command Create()
    {
        var json = new Option<bool>("--json") { Description = Tr("Prints the whole inventory in JSON.") };
        var all = new Option<bool>("--all") { Description = Tr("Lists all the mods, not just the summary.") };
        var command = new Command("scan", Tr("Inventory of the installed mods and of the assets that more than one of them has.")) { json, all };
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
        Say.Line($"Game: [bold]{inventory.Game.Root}[/]");
        Say.Line($"Build: [bold]{inventory.Build.ShortId}[/], compiled on {inventory.Build.CompiledAt:yyyy-MM-dd}");
        AnsiConsole.WriteLine();

        foreach (var (kind, title) in Sections)
        {
            var mods = inventory.Mods.Where(m => m.Kind == kind).ToList();
            if (mods.Count == 0) continue;
            var off = mods.Count(m => !m.Enabled);
            AnsiConsole.MarkupLineInterpolated($"[bold]{title}[/]: {mods.Count}{(off > 0 ? $" ({Plural(off, "{0} off", "{0} off")})" : "")}");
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
        if (inventory.Mods.Count(Installer.IsInOtherFolder) is > 0 and var misplaced)
        {
            Say.Plural(
                misplaced, "[yellow]{0} mod is in a folder with a different name.[/] To name the folder after the mod: sbmod folders",
                "[yellow]{0} mods are in folders with a different name.[/] To name the folders after the mods: sbmod folders");
        }
        PrintWarnings(inventory);
    }

    private static void PrintMod(ModPackage mod)
    {
        var notes = new List<string>();
        if (mod.KnownName is { } name) notes.Add(name);
        if (mod.Assets.Count > 0) notes.Add(Plural(mod.Assets.Count, "{0} asset", "{0} assets"));
        if (mod.Detail is not null) notes.Add(mod.Detail);
        if (mod.Archive?.PublishedAt is { } date) notes.Add(Tr($"published on {date:yyyy-MM-dd}"));
        if (!mod.Enabled) notes.Add(Tr($"off: {mod.EnabledSource}"));
        var id = mod.Enabled ? Markup.Escape(mod.Id) : $"[grey]{Markup.Escape(mod.Id)}[/]";
        AnsiConsole.MarkupLine($"  {id}{(notes.Count > 0 ? $" [grey]({Markup.Escape(string.Join("; ", notes))})[/]" : "")}");
    }

    /// <summary>As configurações de um script, arquivo por arquivo, e as teclas dele.</summary>
    /// <param name="limit">Quantas configurações mostrar de cada arquivo.</param>
    public static void PrintConfig(ScriptConfig config, string indent, int limit = int.MaxValue)
    {
        foreach (var file in config.Settings.GroupBy(s => s.File))
        {
            AnsiConsole.MarkupLineInterpolated($"{indent}{file.Key}: {Plural(file.Count(), "{0} setting", "{0} settings")}");
            foreach (var setting in file.Take(limit))
            {
                var section = setting.Section is null ? "" : $"[{setting.Section}] ";
                AnsiConsole.MarkupLine($"{indent}  {Markup.Escape(section + setting.Text)}{(setting.Comment is { } comment ? $" [grey]· {Markup.Escape(comment)}[/]" : "")}");
            }
            if (file.Count() > limit) Say.Line($"{indent}  [grey]… and {file.Count() - limit} more[/]");
        }
        if (config.Keys.Count > 0) Say.Line($"{indent}Keys: {ScriptText.KeysOf(config)}");
    }

    private static void PrintKeyClashes(Inventory inventory)
    {
        if (!inventory.Mods.Any(m => m.Enabled && m.Config is { Keys.Count: > 0 })) return;
        var clashes = inventory.KeyClashes();
        AnsiConsole.WriteLine();
        if (clashes.Count == 0)
        {
            Say.Line("[green]No key is used by more than one active UE4SS mod.[/]");
            return;
        }
        Say.Plural(
            clashes.Count, "[bold]{0} key is used by more than one active UE4SS mod[/] (it triggers all of them at once):",
            "[bold]{0} keys are used by more than one active UE4SS mod[/] (each of them triggers all of its mods at once):");
        foreach (var clash in clashes) AnsiConsole.MarkupLineInterpolated($"  [yellow]{clash.Key.Text}[/] ← {string.Join(", ", clash.Mods.Select(m => m.Id))}");
    }

    private static void PrintOverlaps(Inventory inventory)
    {
        var overlaps = inventory.Overlaps();
        AnsiConsole.WriteLine();
        if (overlaps.Count == 0)
        {
            Say.Line("[green]No asset is in more than one active mod.[/]");
            return;
        }
        Say.Plural(
            overlaps.Count, "[bold]{0} asset is in more than one mod[/] (without a merge, the game only uses the version from one of them: {1}):",
            "[bold]{0} assets are in more than one mod[/] (without a merge, the game only uses the version from one of them: {1}):", LoadOrder.Rule);
        // O mesmo par de mods costuma repetir várias texturas; junta tudo numa entrada só.
        foreach (var group in overlaps.GroupBy(o => string.Join('\n', o.ProvidedBy.Select(m => m.Id))).OrderByDescending(g => g.Any(o => o.AssetClass == "DataTable")))
        {
            AnsiConsole.WriteLine();
            foreach (var asset in group.Take(6))
            {
                AnsiConsole.MarkupLine($"  [yellow]{Markup.Escape(asset.GamePath)}[/] [grey]{Markup.Escape(AssetClassText.Of(asset.AssetClass, asset.ClassIsGuess))}[/]");
            }
            if (group.Count() > 6) Say.Line($"  [grey]… and {group.Count() - 6} more[/]");
            var precedence = LoadOrder.Of(group.First().ProvidedBy, [.. group.Select(o => o.GamePath)]);
            foreach (var mod in group.First().ProvidedBy)
            {
                AnsiConsole.MarkupLine($"    ← {Markup.Escape(mod.Id)}{(precedence.Winner?.Id == mod.Id ? $" [green]({Tr("in use now")})[/]" : "")}");
            }
            if (precedence.Doubt is { } doubt) Say.Line($"    [grey]There's no way to tell which one the game uses: {doubt}.[/]");
        }

        var losses = LoadOrder.LossesOf(overlaps);
        var idle = inventory.Mods.Where(m => m.Enabled && losses.TryGetValue(m.Id, out var l) && l.HasNoEffect).ToList();
        if (idle.Count == 0) return;
        AnsiConsole.WriteLine();
        Say.Plural(
            idle.Count, "[bold]{0} mod has no effect now[/]: for all of its files, the game uses another mod.", "[bold]{0} mods have no effect now[/]: for all of their files, the game uses another mod.");
        foreach (var mod in idle) Say.Line($"  {mod.Id} [grey]← the game uses {LoadOrder.NamesOf(losses[mod.Id].Winners)}[/]");
    }

    private static void PrintWarnings(Inventory inventory)
    {
        if (inventory.Warnings.Count == 0) return;
        AnsiConsole.WriteLine();
        Say.Line("[bold]Warnings[/]");
        foreach (var warning in inventory.Warnings) AnsiConsole.MarkupLineInterpolated($"  [red]![/] {warning.Subject}: {warning.Message}");
    }
}

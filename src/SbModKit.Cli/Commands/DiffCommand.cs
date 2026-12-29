using System.CommandLine;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Diff;
using SbModKit.Knowledge.Grouping;
using SbModKit.Workspace;
using Spectre.Console;

namespace SbModKit.Cli.Commands;

/// <summary><c>sbmod diff</c>: o que um mod muda em relação ao jogo atual, em grupos explicados (F2 e F3).</summary>
internal static class DiffCommand
{
    private const int LineLimit = 12;
    private const int RowLimit = 40;

    public static Command Create()
    {
        var mod = new Argument<string>("mod") { Description = Tr("Name of the mod, its path, or part of its name.") };
        var group = new Option<string?>("--group") { Description = Tr("Shows all the changes of a group, by its number or name."), HelpName = Tr("group") };
        var raw = new Option<bool>("--raw") { Description = Tr("One line per change, field by field, without grouping.") };
        var json = new Option<bool>("--json") { Description = Tr("Prints the whole diff in JSON.") };
        var all = new Option<bool>("--all") { Description = Tr("Doesn't shorten long lists.") };
        var refresh = new Option<bool>("--refresh") { Description = Tr("Computes the diff again even if it's already in the cache.") };
        var command = new Command("diff", Tr("Shows what a mod changes compared with the current game.")) { mod, group, raw, json, all, refresh };
        command.SetWorkspaceAction(async (workspace, parse, cancellation) =>
        {
            var package = await workspace.FindModAsync(parse.GetRequiredValue(mod), cancellation);
            var result = await workspace.GroupAsync(package, parse.GetValue(refresh), cancellation);
            var everything = parse.GetValue(all);
            if (parse.GetValue(json)) CliContext.WriteJson(ToJson(result));
            else if (parse.GetValue(raw)) PrintRaw(result.Diff, everything ? int.MaxValue : LineLimit);
            else if (parse.GetValue(group) is { } query) PrintGroup(result, result.Groups.Pick(query), everything ? int.MaxValue : RowLimit);
            else Print(result, everything ? int.MaxValue : LineLimit);
            return CliContext.Ok;
        });
        return command;
    }

    private static object ToJson(GroupedDiff result) => new
    {
        mod = result.Diff.ModId,
        build = result.Diff.BuildId,
        assets = result.Diff.Assets.Select(a => new
        {
            a.GamePath,
            a.ClassName,
            a.Kind,
            changes = a.Changes.Select(c => new
            {
                c.Id,
                c.Kind,
                path = c.Path.ToString(),
                vanilla = c.Vanilla?.ToDisplay(int.MaxValue),
                value = c.Value?.ToDisplay(int.MaxValue),
                suspicion = c.Suspicion,
            }),
            fixedCells = a.FixedCells.Select(f => new { path = f.Path.ToString(), f.Text }),
            a.Warnings,
        }),
        groups = result.Groups.Select(g => new
        {
            g.Title,
            g.Tags,
            suspect = g.IsSuspect,
            changes = g.Changes.Select(c => c.Id),
            g.Explanation,
        }),
    };

    private static void PrintRaw(ModDiff diff, int limit)
    {
        foreach (var asset in diff.Assets)
        {
            AnsiConsole.MarkupLineInterpolated($"[bold]{asset.GamePath}[/] [grey]{AssetClassText.Of(asset.ClassName)}[/]");
            foreach (var change in asset.Changes)
            {
                AnsiConsole.MarkupLine($"  [grey]{change.Id}[/] {Sign(change.Kind)} {Markup.Escape(change.Path.Local)}: {Markup.Escape(ChangeText.Values(change))}{Suspicion(change)}");
            }
            PrintWarnings(asset, limit);
        }
    }

    private static void Print(GroupedDiff result, int limit)
    {
        var diff = result.Diff;
        Say.Line($"[bold]{diff.ModId}[/] compared with the current game (build {diff.BuildId[..12]})");
        foreach (var asset in diff.Assets.OrderBy(a => a.Kind).Where(a => a.Kind == AssetDiffKind.Values || a.Warnings.Count > 0))
        {
            AnsiConsole.MarkupLineInterpolated($"  {GamePath.ShortName(asset.GamePath)}: {Summary(asset.Changes, asset.Kind)}");
            PrintWarnings(asset, limit);
        }
        for (var i = 0; i < result.Groups.Count; i++)
        {
            var group = result.Groups[i];
            AnsiConsole.WriteLine();
            PrintTitle(i + 1, group);
            var lines = OutlineNode.Lines(group.Explanation).ToList();
            foreach (var (depth, text) in lines.Take(limit)) PrintWrapped(depth, text);
            if (lines.Count > limit)
            {
                Say.Plural(lines.Count - limit, "      [grey]… and {0} more line (use --group {1} to see everything)[/]", "      [grey]… and {0} more lines (use --group {1} to see everything)[/]", i + 1);
            }
        }
    }

    private static void PrintGroup(GroupedDiff result, ChangeGroup group, int limit)
    {
        PrintTitle(result.Groups.IndexOf(group) + 1, group);
        foreach (var (depth, text) in OutlineNode.Lines(group.Explanation)) PrintWrapped(depth, text);
        foreach (var asset in group.Changes.GroupBy(c => c.Path.Asset, StringComparer.OrdinalIgnoreCase))
        {
            AnsiConsole.WriteLine();
            AnsiConsole.MarkupLineInterpolated($"[bold yellow]{asset.Key}[/]");
            PrintRows([.. asset], limit);
        }
    }

    private static void PrintTitle(int number, ChangeGroup group)
    {
        var tags = group.Tags.Count > 0 ? $"  [blue]{Markup.Escape(string.Join(", ", group.Tags))}[/]" : "";
        AnsiConsole.MarkupLine($"[bold green]{number}[/] [bold]{Markup.Escape(group.Title)}[/]{tags}");
        var kind = group.Changes.All(c => c.Path.Export is null) ? AssetDiffKind.Replaced : AssetDiffKind.Values;
        var summary = Summary(group.Changes, kind);
        AnsiConsole.MarkupLineInterpolated($"  [grey]{(group.IsSuspect ? Tr($"{summary}; turning the group off brings the game's content back") : summary)}[/]");
    }

    private static void PrintWrapped(int depth, string text) =>
        AnsiConsole.Write(new Padder(new Text(text), new Padding(4 + (2 * depth), 0, 0, 0)));

    private static string Summary(IReadOnlyCollection<Change> changes, AssetDiffKind kind)
    {
        if (kind != AssetDiffKind.Values) return changes.Count == 1 ? ChangeText.Values(changes.First()) : Plural(changes.Count, "{0} file", "{0} files");
        if (changes.Count == 0) return Tr("the same as the game's");
        var added = changes.Count(c => c.Path.Field.IsEmpty && c.Kind == ChangeKind.Added);
        var removed = changes.Count(c => c.Path.Field.IsEmpty && c.Kind == ChangeKind.Removed);
        var fields = changes.Where(c => !c.Path.Field.IsEmpty).ToList();
        var parts = new List<string>();
        if (added > 0) parts.Add(Plural(added, "{0} new row", "{0} new rows"));
        if (removed > 0) parts.Add(Plural(removed, "{0} row missing", "{0} rows missing"));
        if (fields.Count > 0)
        {
            var containers = fields.Select(c => (c.Path.Asset.ToUpperInvariant(), c.Path.Container?.ToUpperInvariant())).Distinct().Count();
            var isTable = fields.TrueForAll(c => c.Path.Row is not null);
            parts.Add(Tr($"{Plural(fields.Count, "{0} changed value", "{0} changed values")} in {(isTable ? Plural(containers, "{0} row", "{0} rows") : Plural(containers, "{0} object", "{0} objects"))}"));
        }
        return string.Join(", ", parts);
    }

    private static void PrintRows(IReadOnlyList<Change> changes, int limit)
    {
        var whole = changes.Where(c => c.Path.Field.IsEmpty).ToLookup(c => c.Kind);
        if (changes.All(c => c.Path.Export is null))
        {
            AnsiConsole.MarkupLineInterpolated($"  {ChangeText.Values(changes[0])}");
            return;
        }
        PrintWholeRows(Tr("New rows"), [.. whole[ChangeKind.Added]], limit);
        PrintWholeRows(Tr("Rows of the game that the mod doesn't have"), [.. whole[ChangeKind.Removed]], limit);

        var rows = changes.Where(c => !c.Path.Field.IsEmpty).GroupBy(c => c.Path.Container!, StringComparer.OrdinalIgnoreCase).ToList();
        if (rows.Count == 0) return;
        Say.Line("  Changed values");
        foreach (var row in rows.Take(limit))
        {
            AnsiConsole.MarkupLineInterpolated($"    [bold]{row.Key}[/]");
            foreach (var change in row)
            {
                AnsiConsole.MarkupLine($"      {Sign(change.Kind)} {Markup.Escape(change.Path.Field.ToString())}: {Markup.Escape(ChangeText.Values(change))}{Suspicion(change)}");
            }
        }
        PrintRest(rows.Count - limit);
    }

    private static void PrintWholeRows(string title, IReadOnlyList<Change> rows, int limit)
    {
        if (rows.Count == 0) return;
        AnsiConsole.MarkupLineInterpolated($"  {title}");
        foreach (var row in rows.Take(limit))
        {
            AnsiConsole.MarkupLine($"    {Sign(row.Kind)} [bold]{Markup.Escape(row.Path.Row!)}[/]{Suspicion(row)} [grey]{Markup.Escape(ChangeText.Values(row, 160))}[/]");
        }
        PrintRest(rows.Count - limit);
    }

    private static void PrintRest(int hidden)
    {
        if (hidden > 0) Say.Line($"    [grey]… and {hidden} more (use --all to see them all)[/]");
    }

    private static void PrintWarnings(AssetDiff asset, int limit)
    {
        if (asset.FixedCells.Count > 0)
        {
            Say.Plural(
                asset.FixedCells.Count, "  [red]![/] In {0} cell, the author closed the list too soon, and the game discards the whole cell. Here it already appears repaired, as it comes out in an edit and in a merge:",
                "  [red]![/] In {0} cells, the author closed the list too soon, and the game discards the whole cells. Here they already appear repaired, as they come out in an edit and in a merge:");
            foreach (var cell in asset.FixedCells.Take(limit)) AnsiConsole.MarkupLineInterpolated($"      {ChangeText.Address(cell.Path)}");
            PrintRest(asset.FixedCells.Count - limit);
        }
        foreach (var warning in asset.Warnings) AnsiConsole.MarkupLineInterpolated($"  [red]![/] {warning}");
    }

    private static string Suspicion(Change change) => change.Suspicion switch
    {
        null => "",
        { Reason: SuspicionReason.OffTheme } => Doubt(Tr("maybe an old table")),
        { Reason: SuspicionReason.MissingAsset, IsMissingShow: true } => Doubt(Tr("mentions a show that doesn't exist")),
        { Reason: SuspicionReason.MissingAsset } => Doubt(Tr("mentions a file that doesn't exist")),
        _ => Doubt(Tr("suspicious: old table")),
    };

    private static string Doubt(string text) => $" [yellow]({Markup.Escape(text)})[/]";

    private static string Sign(ChangeKind kind) => kind switch
    {
        ChangeKind.Added => "[green]+[/]",
        ChangeKind.Removed => "[red]-[/]",
        _ => "~",
    };
}

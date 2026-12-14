using System.CommandLine;
using System.Text.Json;
using SbModKit.Core.Domain;
using SbModKit.Diff;
using Spectre.Console;

namespace SbModKit.Cli.Commands;

/// <summary><c>sbmod diff</c>: o que um mod muda em relação ao jogo atual (F2).</summary>
internal static class DiffCommand
{
    private const int RowLimit = 40;

    public static Command Create()
    {
        var mod = new Argument<string>("mod") { Description = "Nome, caminho ou trecho do nome do mod." };
        var raw = new Option<bool>("--raw") { Description = "Uma linha por mudança, campo a campo, sem agrupar." };
        var json = new Option<bool>("--json") { Description = "Imprime o diff completo em JSON." };
        var all = new Option<bool>("--all") { Description = "Não abrevia listas longas." };
        var refresh = new Option<bool>("--refresh") { Description = "Recalcula mesmo que o diff já esteja no cache." };
        var command = new Command("diff", "Mostra o que um mod muda em relação ao jogo atual.") { mod, raw, json, all, refresh };
        command.SetWorkspaceAction(async (workspace, parse, cancellation) =>
        {
            var package = await workspace.FindModAsync(parse.GetRequiredValue(mod), cancellation);
            var diff = await workspace.Differ.DiffAsync(package, parse.GetValue(refresh), cancellation);
            if (parse.GetValue(json)) Console.WriteLine(JsonSerializer.Serialize(ToJson(diff), CliContext.Json));
            else if (parse.GetValue(raw)) PrintRaw(diff);
            else Print(diff, parse.GetValue(all) ? int.MaxValue : RowLimit);
            return CliContext.Ok;
        });
        return command;
    }

    private static object ToJson(ModDiff diff) => new
    {
        mod = diff.ModId,
        build = diff.BuildId,
        assets = diff.Assets.Select(a => new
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
            a.Warnings,
        }),
    };

    private static void PrintRaw(ModDiff diff)
    {
        foreach (var asset in diff.Assets)
        {
            AnsiConsole.MarkupLineInterpolated($"[bold]{asset.GamePath}[/] [grey]{asset.ClassName}[/]");
            foreach (var change in asset.Changes)
            {
                AnsiConsole.MarkupLine($"  [grey]{change.Id}[/] {Sign(change.Kind)} {Markup.Escape(change.Path.Local)}: {Markup.Escape(ChangeText.Values(change))}{Suspicion(change)}");
            }
            PrintWarnings(asset);
        }
    }

    private static void Print(ModDiff diff, int limit)
    {
        AnsiConsole.MarkupLineInterpolated($"[bold]{diff.ModId}[/] comparado com o jogo atual (build {diff.BuildId[..12]})");
        foreach (var asset in diff.Assets.OrderBy(a => a.Kind))
        {
            AnsiConsole.WriteLine();
            AnsiConsole.MarkupLine($"[bold yellow]{Markup.Escape(asset.GamePath)}[/] [grey]{Markup.Escape(asset.ClassName)}[/]: {Markup.Escape(Summary(asset))}");
            if (asset.Kind == AssetDiffKind.Values) PrintRows(asset, limit);
            PrintWarnings(asset);
        }
    }

    private static string Summary(AssetDiff asset)
    {
        if (asset.Kind != AssetDiffKind.Values) return ChangeText.Values(asset.Changes[0]);
        if (asset.Changes.Count == 0) return "igual ao do jogo";
        var added = asset.Changes.Count(c => c.Path.Field.IsEmpty && c.Kind == ChangeKind.Added);
        var removed = asset.Changes.Count(c => c.Path.Field.IsEmpty && c.Kind == ChangeKind.Removed);
        var fields = asset.Changes.Where(c => !c.Path.Field.IsEmpty).ToList();
        var parts = new List<string>();
        if (added > 0) parts.Add(Count(added, "linha nova", "linhas novas"));
        if (removed > 0) parts.Add(Count(removed, "linha a menos", "linhas a menos"));
        if (fields.Count > 0)
        {
            parts.Add($"{Count(fields.Count, "valor mudado", "valores mudados")} em {Count(fields.Select(c => c.Path.Row).Distinct(StringComparer.OrdinalIgnoreCase).Count(), "linha", "linhas")}");
        }
        return string.Join(", ", parts);
    }

    private static void PrintRows(AssetDiff asset, int limit)
    {
        var whole = asset.Changes.Where(c => c.Path.Field.IsEmpty).ToLookup(c => c.Kind);
        PrintWholeRows("Linhas novas", [.. whole[ChangeKind.Added]], limit);
        PrintWholeRows("Linhas do jogo que o mod não tem", [.. whole[ChangeKind.Removed]], limit);

        var rows = asset.Changes.Where(c => !c.Path.Field.IsEmpty).GroupBy(c => c.Path.Row!, StringComparer.OrdinalIgnoreCase).ToList();
        if (rows.Count == 0) return;
        AnsiConsole.MarkupLine("  Valores mudados");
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
        if (hidden > 0) AnsiConsole.MarkupLineInterpolated($"    [grey]… e mais {hidden} (use --all para ver todas)[/]");
    }

    private static void PrintWarnings(AssetDiff asset)
    {
        foreach (var warning in asset.Warnings) AnsiConsole.MarkupLineInterpolated($"  [red]![/] {warning}");
    }

    private static string Suspicion(Change change) => change.Suspicion is null ? "" : " [yellow](suspeita: tabela velha)[/]";

    private static string Sign(ChangeKind kind) => kind switch
    {
        ChangeKind.Added => "[green]+[/]",
        ChangeKind.Removed => "[red]-[/]",
        _ => "~",
    };

    private static string Count(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";
}

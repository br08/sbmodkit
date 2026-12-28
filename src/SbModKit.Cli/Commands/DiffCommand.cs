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
        var mod = new Argument<string>("mod") { Description = "Nome, caminho ou trecho do nome do mod." };
        var group = new Option<string?>("--group") { Description = "Mostra todas as mudanças de um grupo, pelo número ou pelo nome.", HelpName = "grupo" };
        var raw = new Option<bool>("--raw") { Description = "Uma linha por mudança, campo a campo, sem agrupar." };
        var json = new Option<bool>("--json") { Description = "Imprime o diff completo em JSON." };
        var all = new Option<bool>("--all") { Description = "Não abrevia listas longas." };
        var refresh = new Option<bool>("--refresh") { Description = "Recalcula mesmo que o diff já esteja no cache." };
        var command = new Command("diff", "Mostra o que um mod muda em relação ao jogo atual.") { mod, group, raw, json, all, refresh };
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
            AnsiConsole.MarkupLineInterpolated($"[bold]{asset.GamePath}[/] [grey]{asset.ClassName}[/]");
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
        AnsiConsole.MarkupLineInterpolated($"[bold]{diff.ModId}[/] comparado com o jogo atual (build {diff.BuildId[..12]})");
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
                AnsiConsole.MarkupLineInterpolated($"      [grey]… e mais {lines.Count - limit} linhas (use --group {i + 1} para ver tudo)[/]");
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
        AnsiConsole.MarkupLineInterpolated($"  [grey]{Summary(group.Changes, kind)}{(group.IsSuspect ? "; desligar o grupo devolve o conteúdo do jogo" : "")}[/]");
    }

    private static void PrintWrapped(int depth, string text) =>
        AnsiConsole.Write(new Padder(new Text(text), new Padding(4 + (2 * depth), 0, 0, 0)));

    private static string Summary(IReadOnlyCollection<Change> changes, AssetDiffKind kind)
    {
        if (kind != AssetDiffKind.Values) return changes.Count == 1 ? ChangeText.Values(changes.First()) : Count(changes.Count, "arquivo", "arquivos");
        if (changes.Count == 0) return "igual à do jogo";
        var added = changes.Count(c => c.Path.Field.IsEmpty && c.Kind == ChangeKind.Added);
        var removed = changes.Count(c => c.Path.Field.IsEmpty && c.Kind == ChangeKind.Removed);
        var fields = changes.Where(c => !c.Path.Field.IsEmpty).ToList();
        var parts = new List<string>();
        if (added > 0) parts.Add(Count(added, "linha nova", "linhas novas"));
        if (removed > 0) parts.Add(Count(removed, "linha a menos", "linhas a menos"));
        if (fields.Count > 0)
        {
            var containers = fields.Select(c => (c.Path.Asset.ToUpperInvariant(), c.Path.Container?.ToUpperInvariant())).Distinct().Count();
            var isTable = fields.TrueForAll(c => c.Path.Row is not null);
            parts.Add($"{Count(fields.Count, "valor mudado", "valores mudados")} em {(isTable ? Count(containers, "linha", "linhas") : Count(containers, "objeto", "objetos"))}");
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
        PrintWholeRows("Linhas novas", [.. whole[ChangeKind.Added]], limit);
        PrintWholeRows("Linhas do jogo que o mod não tem", [.. whole[ChangeKind.Removed]], limit);

        var rows = changes.Where(c => !c.Path.Field.IsEmpty).GroupBy(c => c.Path.Container!, StringComparer.OrdinalIgnoreCase).ToList();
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

    private static void PrintWarnings(AssetDiff asset, int limit)
    {
        if (asset.FixedCells.Count > 0)
        {
            AnsiConsole.MarkupLineInterpolated($"  [red]![/] Em {Count(asset.FixedCells.Count, "célula", "células")}, o autor fechou a lista antes da hora, e o jogo descarta uma célula assim inteira. Aqui {(asset.FixedCells.Count == 1 ? "ela já aparece consertada, como sai" : "elas já aparecem consertadas, como saem")} na edição e no merge:");
            foreach (var cell in asset.FixedCells.Take(limit)) AnsiConsole.MarkupLineInterpolated($"      {ChangeText.Address(cell.Path)}");
            PrintRest(asset.FixedCells.Count - limit);
        }
        foreach (var warning in asset.Warnings) AnsiConsole.MarkupLineInterpolated($"  [red]![/] {warning}");
    }

    private static string Suspicion(Change change) => change.Suspicion switch
    {
        null => "",
        { Reason: SuspicionReason.OffTheme } => " [yellow](talvez tabela velha)[/]",
        { Reason: SuspicionReason.MissingAsset, IsMissingShow: true } => " [yellow](cita um show que não existe)[/]",
        { Reason: SuspicionReason.MissingAsset } => " [yellow](cita um arquivo que não existe)[/]",
        _ => " [yellow](suspeita: tabela velha)[/]",
    };

    private static string Sign(ChangeKind kind) => kind switch
    {
        ChangeKind.Added => "[green]+[/]",
        ChangeKind.Removed => "[red]-[/]",
        _ => "~",
    };

    private static string Count(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";
}

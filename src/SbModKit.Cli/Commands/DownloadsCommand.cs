using System.CommandLine;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Workspace;
using Spectre.Console;

namespace SbModKit.Cli.Commands;

/// <summary><c>sbmod downloads</c>: o que há nos arquivos baixados, antes de instalar (F9).</summary>
internal static class DownloadsCommand
{
    private const int Limit = 6;

    private static readonly (DownloadStatus Status, string Title)[] Sections =
    [
        (DownloadStatus.Installed, "Instalados"),
        (DownloadStatus.Partial, "Instalados em parte, ou com outro conteúdo"),
        (DownloadStatus.Absent, "Não instalados"),
        (DownloadStatus.NoMods, "Sem nenhum mod"),
        (DownloadStatus.Unreadable, "Que não deu para ler"),
    ];

    public static Command Create()
    {
        var query = new Argument<string?>("arquivo") { Description = "O nome de um arquivo baixado, da página dele no Nexus ou de um mod que está dentro dele, ou um trecho: mostra cada mod do arquivo. Sem isto, lista todos.", Arity = ArgumentArity.ZeroOrOne };
        var all = new Option<bool>("--all") { Description = "Mostra todos os assets e todas as configurações de cada mod." };
        var json = new Option<bool>("--json") { Description = "Imprime tudo em JSON." };
        var command = new Command("downloads", "O que há nos arquivos baixados (zip, 7z e rar), antes de instalar: os mods de cada um, se já estão instalados e com que mods disputariam arquivos ou teclas. Só lê.") { query, all, json };
        command.SetWorkspaceAction(async (workspace, parse, cancellation) =>
        {
            var report = await workspace.ScanDownloadsAsync(cancellation: cancellation);
            var chosen = parse.GetValue(query) is { } text ? Find(report, text) : null;
            if (parse.GetValue(json))
            {
                CliContext.WriteJson(ToJson(report, chosen is null ? report.Downloads : [chosen]));
                return CliContext.Ok;
            }
            if (chosen is null) PrintAll(report);
            else Print(chosen, parse.GetValue(all) ? int.MaxValue : Limit);
            return CliContext.Ok;
        });
        return command;
    }

    private static InspectedDownload Find(DownloadReport report, string text)
    {
        // Quem usa o Tab do terminal passa o caminho inteiro.
        var name = Path.GetFileName(text.Replace('\\', '/').TrimEnd('/'));
        foreach (var match in (Func<Download, bool>[])
                 [
                     d => Path.GetFileName(d.File).Equals(name, StringComparison.OrdinalIgnoreCase),
                     d => d.Title.Equals(name, StringComparison.OrdinalIgnoreCase),
                     d => Path.GetFileName(d.File).Contains(name, StringComparison.OrdinalIgnoreCase),
                     d => d.Mods.Any(m => m.Id.Contains(name, StringComparison.OrdinalIgnoreCase)),
                     d => text.Trim().Equals(d.Archive.PageName, StringComparison.OrdinalIgnoreCase),
                     d => d.Archive.PageName?.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase) == true,
                 ])
        {
            var found = report.Downloads.Where(d => match(d.Download)).ToList();
            if (found.Count == 1) return found[0];
            if (found.Count > 1) throw new WorkspaceException($"\"{text}\" corresponde a mais de um arquivo:\n" + string.Join('\n', found.Select(d => "  " + Path.GetFileName(d.Download.File))));
        }
        throw new WorkspaceException($"Nenhum arquivo em {report.Folder}, nem mod dentro de um deles, corresponde a \"{text}\".");
    }

    internal static object ToJson(DownloadReport report, IReadOnlyList<InspectedDownload> downloads) => new
    {
        folder = report.Folder,
        downloads = downloads.Select(d => new
        {
            d.Download.File,
            d.Download.Title,
            d.Download.Size,
            d.Download.SavedAt,
            d.Download.Archive.PublishedAt,
            d.Download.Archive.NexusId,
            d.Download.Archive.PageName,
            d.Status,
            d.Download.Problem,
            d.Download.Note,
            mods = d.Mods.Select(m => new
            {
                m.Mod.Id,
                m.Mod.Name,
                m.Mod.Kind,
                m.Mod.Detail,
                m.State,
                m.Obstacle,
                installed = m.Installed?.Id,
                rivals = m.Rivals.Select(r => new { r.Mod.Id, files = r.Count }),
                changes = m.Changes.Count == 0 ? null : m.Changes.Select(c => new { c.Setting.File, c.Setting.Section, c.Setting.Name, c.Kind, c.Installed, c.Downloaded }),
                sharedKeys = m.SharedKeys.Count == 0 ? null : m.SharedKeys.Select(s => new { s.Key.Text, s.Key.Key, s.Key.Modifiers, mod = s.Mod.Id }),
                m.Mod.Config,
                siblings = m.Siblings.Select(r => new { r.Mod.Id, files = r.Count }),
                m.Mod.Files,
                m.Mod.Assets,
            }),
            others = d.Download.Others,
        }),
        ignored = report.Ignored,
    };

    private static void PrintAll(DownloadReport report)
    {
        AnsiConsole.MarkupLineInterpolated($"[bold]{MergeReport.Count(report.Downloads.Count, "arquivo baixado", "arquivos baixados")}[/] em {report.Folder} ({DownloadText.SizeOf(report.Downloads.Sum(d => d.Download.Size))})");
        foreach (var (status, title) in Sections)
        {
            var found = report.Downloads.Where(d => d.Status == status).ToList();
            if (found.Count == 0) continue;
            AnsiConsole.WriteLine();
            AnsiConsole.MarkupLineInterpolated($"[bold]{title}[/]: {found.Count}");
            foreach (var download in found) PrintLine(download);
        }
        if (report.Ignored.Count > 0)
        {
            AnsiConsole.WriteLine();
            AnsiConsole.MarkupLineInterpolated($"[bold]Não olhei[/], porque não são zip, 7z nem rar: {string.Join(", ", report.Ignored)}");
        }
        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine("Para ver um deles por dentro: [bold]sbmod downloads <nome do arquivo ou do mod>[/]");
    }

    private static void PrintLine(InspectedDownload inspected)
    {
        var download = inspected.Download;
        var notes = new List<string>();
        if (download.Archive.PageName is { } page) notes.Add(page);
        if (download.Archive.PublishedAt is { } date) notes.Add($"{date:yyyy-MM-dd}");
        if (inspected.Mods.Count > 0) notes.Add(DownloadText.ContentsOf(inspected));
        // Numa seção de "todos" ou "nenhum", a situação já está no título, a não ser que haja um desligado.
        if (inspected.Status == DownloadStatus.Partial || inspected.Mods.Any(m => m.State is InstallState.Disabled or InstallState.OtherSettings)) notes.Add(DownloadText.StateOf(inspected));
        if (inspected.Rivals.Count > 0) notes.Add($"arquivos em comum com {DownloadText.NamesOf(inspected.Rivals)}");
        if (inspected.SharedKeys.Count > 0) notes.Add($"teclas em comum com {DownloadText.NamesOf([.. inspected.SharedKeys.Select(s => new SharedFiles(s.Mod, 1)).DistinctBy(s => s.Mod.Id)])}");
        AnsiConsole.MarkupLine($"  {Markup.Escape(download.Title)}{(notes.Count > 0 ? $" [grey]({Markup.Escape(string.Join("; ", notes))})[/]" : "")}{((download.Problem ?? download.Note) is { } reason ? $": {Markup.Escape(reason)}" : "")}");
    }

    private static void Print(InspectedDownload inspected, int limit)
    {
        var download = inspected.Download;
        AnsiConsole.MarkupLineInterpolated($"[bold]{download.Title}[/]");
        if (download.Archive.PageName is { } page) AnsiConsole.MarkupLineInterpolated($"{page}");
        CliContext.WriteUnwrapped(download.File);
        var facts = new List<string> { DownloadText.SizeOf(download.Size) };
        if (download.Archive.PublishedAt is { } date) facts.Add($"publicado em {date:yyyy-MM-dd}");
        if (download.Archive.NexusId is { } id) facts.Add($"mod {id} do Nexus");
        AnsiConsole.MarkupLineInterpolated($"[grey]{string.Join(", ", facts)}[/]");
        if (download.Problem is { } problem) AnsiConsole.MarkupLineInterpolated($"[red]Não deu para ler:[/] {problem}");
        if (download.Note is { } note) AnsiConsole.MarkupLineInterpolated($"Não traz nenhum mod: {note}");

        foreach (var mod in inspected.Mods) PrintMod(mod, limit);

        if (download.Others.Count > 0)
        {
            AnsiConsole.WriteLine();
            AnsiConsole.MarkupLine(inspected.Mods.Count == 0
                ? $"[bold]{MergeReport.Count(download.Others.Count, "arquivo", "arquivos")}[/] dentro:"
                : $"[bold]{MergeReport.Count(download.Others.Count, "outro arquivo", "outros arquivos")}[/] que não {(download.Others.Count == 1 ? "é" : "são")} parte de nenhum mod:");
            foreach (var other in download.Others.Take(limit)) AnsiConsole.MarkupLineInterpolated($"  {other.Path} [grey]({DownloadText.SizeOf(other.Size)})[/]");
            if (download.Others.Count > limit) AnsiConsole.MarkupLineInterpolated($"  [grey]… e mais {download.Others.Count - limit}[/]");
            if (inspected.Mods.Count > 0 && download.Others.FirstOrDefault(o => o.IsArchive) is { } inner) AnsiConsole.MarkupLineInterpolated($"  [red]![/] {inner.Name} é outro arquivo compactado, e não olhei o que há dentro dele. Extraia-o para a pasta de downloads para ver.");
        }

        PrintHowToInstall(inspected);
        var paks = download.Mods.Where(m => m.IsMergeable || m.Kind == ModKind.LogicMod).ToList();
        if (paks.Find(m => m.IsMergeable) is not { } example) return;
        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine(paks.Count == 1 ? "Para ver o que ele muda no jogo:" : "Para ver o que um deles muda no jogo, ponha o nome dele no fim do caminho:");
        // Dois mods de pastas diferentes podem ter o mesmo nome; aí só o caminho os distingue.
        var name = paks.Count(m => m.Name.Equals(example.Name, StringComparison.OrdinalIgnoreCase)) == 1 ? example.Name : example.Id;
        CliContext.WriteUnwrapped($"  sbmod diff \"{download.File}{(paks.Count == 1 ? "" : $"/{name}")}\"");
    }

    private static void PrintHowToInstall(InspectedDownload inspected)
    {
        var possible = inspected.Mods.Where(m => m.Obstacle is null).ToList();
        if (possible.Count == 0) return;
        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine(inspected.Mods.Count == 1 ? "Para instalá-lo:" : possible.Count == 1 ? "Para instalar o que falta:" : "Para instalar um deles; com --all, todos os que faltam:");
        // Dois mods de pastas diferentes podem ter o mesmo nome; aí só o caminho os distingue.
        var name = inspected.Mods.Count(m => m.Mod.Name.Equals(possible[0].Mod.Name, StringComparison.OrdinalIgnoreCase)) == 1 ? possible[0].Mod.Name : possible[0].Mod.Id;
        CliContext.WriteUnwrapped($"  sbmod install \"{inspected.Download.File}\"{(inspected.Mods.Count == 1 ? "" : $" --mod \"{name}\"")}");
    }

    private static void PrintMod(InspectedMod inspected, int limit)
    {
        var mod = inspected.Mod;
        var notes = new List<string> { DownloadText.KindOf(mod.Kind) };
        if (mod.Detail is { } detail) notes.Add(detail);
        if (mod.Assets.Count > 0) notes.Add(MergeReport.Count(mod.Assets.Count, "asset", "assets"));
        else if (mod.Files.Count > 1) notes.Add(MergeReport.Count(mod.Files.Count, "arquivo", "arquivos"));
        if (inspected.Installed is { } installed && !installed.Id.Equals(mod.Id, StringComparison.OrdinalIgnoreCase)) notes.Add($"na instalação, {installed.Id}");
        AnsiConsole.WriteLine();
        var color = inspected.State switch { InstallState.Installed => "green", InstallState.Absent => "grey", _ => "yellow" };
        AnsiConsole.MarkupLine($"{Markup.Escape(mod.Id)} [{color}]{DownloadText.StateOf(inspected.State)}[/] [grey]({Markup.Escape(string.Join("; ", notes))})[/]");
        if (inspected is { State: not (InstallState.Installed or InstallState.OtherSettings), Obstacle: { } obstacle }) AnsiConsole.MarkupLineInterpolated($"  O {mod.Name} {obstacle}");
        foreach (var asset in mod.Assets.OrderBy(a => a.GamePath, StringComparer.OrdinalIgnoreCase).Take(limit)) AnsiConsole.MarkupLineInterpolated($"  {asset.GamePath} [grey]{asset.AssetClass}{(asset.ClassIsGuess ? " (pelo nome)" : "")}[/]");
        if (mod.Assets.Count > limit) AnsiConsole.MarkupLineInterpolated($"  [grey]… e mais {mod.Assets.Count - limit}[/]");
        foreach (var rival in inspected.Rivals) AnsiConsole.MarkupLineInterpolated($"  [yellow]![/] {MergeReport.Count(rival.Count, "arquivo", "arquivos")} em comum com {rival.Mod.Id}, que está ligado");
        if (inspected.State == InstallState.OtherSettings)
        {
            AnsiConsole.MarkupLineInterpolated($"  O {inspected.Installed!.Id} instalado tem os mesmos arquivos; {ScriptText.ChangesOf(inspected.Changes)}.");
            foreach (var change in inspected.Changes) AnsiConsole.MarkupLineInterpolated($"    {change.Setting.File}: {change.Text}");
            AnsiConsole.MarkupLine("  [grey]O programa não o instala por cima, porque trocaria esses valores pelos do download.[/]");
        }
        if (mod.Config is { } config) ScanCommand.PrintConfig(config, "  ", limit);
        foreach (var shared in inspected.SharedKeys) AnsiConsole.MarkupLineInterpolated($"  [yellow]![/] A tecla {ScriptText.SharedOf(shared)}");
        if (inspected.Siblings.Count > 0) AnsiConsole.MarkupLineInterpolated($"  [grey]Neste download, {DownloadText.NamesOf(inspected.Siblings, samePage: true)} também {(inspected.Siblings.Count == 1 ? "traz" : "trazem")} arquivos dele.[/]");
    }
}

using System.CommandLine;
using SbModKit.Core.Domain;
using SbModKit.Edit;
using SbModKit.Workspace;

namespace SbModKit.Cli.Commands;

/// <summary><c>sbmod merge</c>: junta mods num pacote só, valor a valor (F5).</summary>
internal static class MergeCommand
{
    public static Command Create()
    {
        var mods = new Argument<string[]>("mods") { Description = "Mods a juntar: nomes, ou caminhos de um zip, 7z, rar ou .utoc que não estão instalados. Se o arquivo traz mais de um mod, ponha o nome dele no fim: Cabelos.zip/Azul_P.", Arity = ArgumentArity.OneOrMore };
        var name = new Option<string>("--out")
        {
            Description = $"Nome do pacote. O padrão, {PackageName.DefaultMerge}, vem antes dos outros mods em ordem alfabética, e por isso o pacote vale nos arquivos que eles também trazem. O pacote aparece no programa com o nome dado; os arquivos levam também o final {PackageName.Suffix}, se faltar.",
            HelpName = "nome",
            DefaultValueFactory = _ => PackageName.DefaultMerge,
        };
        var resolutions = new Option<string?>("--resolutions") { Description = "Arquivo com as decisões dos conflitos. O programa gera um modelo quando falta decidir algo.", HelpName = "res.json" };
        var prefer = new Option<string?>("--prefer") { Description = "Nos conflitos ainda sem decisão, vale este mod.", HelpName = "mod" };
        var ignore = new Option<string[]>("--ignore-suspect") { Description = "Ignora as mudanças suspeitas deste mod: as que parecem ser só tabela velha e as que citam shows ou arquivos que não existem. Pode repetir.", HelpName = "mod" };
        var keepBroken = FixReport.CreateOption();
        var all = new Option<bool>("--all") { Description = "Mostra todos os conflitos." };
        var dryRun = new Option<bool>("--dry-run") { Description = "Só mostra o que seria feito." };
        var replace = new Option<bool>("--replace") { Description = "Grava por cima de um pacote com o mesmo nome feito de outros mods, ou de outro tipo, ou de uma cópia que você guardou ali. Sem isto, o comando recusa." };
        var command = new Command("merge", "Junta vários mods num pacote só, valor a valor. Os mods originais não são tocados.") { mods, name, resolutions, prefer, ignore, keepBroken, all, dryRun, replace };
        command.SetWorkspaceAction(async (workspace, parse, cancellation) =>
        {
            var package = parse.GetRequiredValue(name);
            // Um nome que não serve é recusado já, e não depois da comparação, que demora.
            PackageName.Normalize(package);
            var chosen = new List<ModPackage>();
            foreach (var query in parse.GetRequiredValue(mods)) chosen.Add(await workspace.FindModAsync(query, cancellation));
            var ids = chosen.Select(m => m.Id).ToList();
            var request = new MergeRequest { Mods = chosen, IgnoreSuspect = [.. (parse.GetValue(ignore) ?? []).Select(m => MergeFlow.Pick(m, ids))], KeepBrokenJson = parse.GetValue(keepBroken) };
            var plan = await workspace.PlanMergeAsync(request, cancellation);
            MergeFlow.Print(plan, parse.GetValue(all));
            if (parse.GetValue(dryRun)) return CliContext.Ok;
            var choices = MergeFlow.Load(parse.GetValue(resolutions), plan);
            return await MergeFlow.FinishAsync(workspace, plan, package, choices, parse.GetValue(prefer), parse.GetValue(replace), cancellation);
        });
        return command;
    }
}

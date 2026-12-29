using System.Security.Cryptography;
using System.Text;
using SbModKit.Core;
using SbModKit.Core.Domain;

namespace SbModKit.Install;

public enum StepKind
{
    /// <summary>
    /// Copia um arquivo do pacote para a pasta do jogo. Ao desfazer, copia a versão instalada para a pasta que o usuário
    /// escolheu para guardá-la. A cópia passa por um arquivo temporário e só ganha o nome final com o hash conferido.
    /// </summary>
    Copy,
    /// <summary>Muda um arquivo de lugar, ou de nome, dentro da pasta do jogo.</summary>
    Move,
    /// <summary>
    /// Põe um arquivo num zip, na pasta do jogo. Os passos de um mesmo zip andam juntos: o zip é relido, o hash de
    /// cada arquivo é conferido, e só então os originais saem.
    /// </summary>
    Compress,
    /// <summary>
    /// Tira um arquivo de um zip e o põe de volta onde estava. Os passos de um mesmo zip andam juntos, e o zip só sai
    /// depois que todos os arquivos dele estão de volta, com o hash conferido.
    /// </summary>
    Extract,
    /// <summary>
    /// Apaga a cópia instalada de um arquivo do pacote, ao desfazer ou quando a instalação falha. O arquivo primeiro
    /// ganha um nome que o jogo não lê, e só é apagado depois que todos os passos deram certo; se algo falhar, volta ao
    /// nome de antes. <see cref="InstallStep.Target"/> é a cópia igual que fica, na pasta de saída ou na pasta que o
    /// usuário escolheu; vazio se não fica nenhuma, e então o plano avisa antes (<see cref="InstallPlan.UniqueFiles"/>).
    /// </summary>
    Delete,
}

/// <summary>Como os mods que saem de <c>~mods</c> deixam de valer no jogo.</summary>
public enum DisableMethod
{
    /// <summary>Vão para <c>~mods_disabled</c>, com <c>.disabled</c> no fim do nome de cada arquivo. É o padrão.</summary>
    Move,
    /// <summary>Ficam onde estão, com <c>.disabled</c> no fim do nome de cada arquivo.</summary>
    Rename,
    /// <summary>Viram um zip na mesma pasta. Os originais só saem depois que o zip é relido e conferido.</summary>
    Zip,
}

/// <summary>
/// Uma operação com um arquivo. Apagar só acontece nas exceções ao "nunca apagar" da §4.2, pedidas pelo usuário. No
/// método <see cref="DisableMethod.Zip"/>, um arquivo só sai quando os mesmos bytes estão num zip conferido, e um zip
/// só sai quando cada arquivo dele está de volta, conferido. Ao desfazer, a cópia instalada do pacote é apagada
/// (<see cref="StepKind.Delete"/>), e o plano avisa quando não fica outra igual. As pastas que ficam vazias e, ao desfazer,
/// o pacote na pasta de saída não saem por passos: veja <see cref="InstallPlan.EmptyFolders"/> e
/// <see cref="InstallPlan.PackageFiles"/>.
/// </summary>
/// <param name="Mod">A quem o arquivo pertence.</param>
/// <param name="Target">Para onde o arquivo vai. Num <see cref="StepKind.Delete"/>, o arquivo igual que fica, ou vazio.</param>
/// <param name="Sha256">
/// Hash do arquivo. Nos passos de zip e nos que apagam, é com ele que tudo é conferido; nas cópias, registra o que foi
/// instalado.
/// </param>
public sealed record InstallStep(StepKind Kind, string Mod, string Source, string Target, string? Sha256 = null)
{
    internal InstallStep WithPaths(Func<string, string> translate) => this with { Source = translate(Source), Target = translate(Target) };
}

/// <summary>Tudo o que uma instalação faria, para mostrar antes de pedir a confirmação.</summary>
public sealed record InstallPlan
{
    /// <summary>Nome do pacote que entra.</summary>
    public required string Package { get; init; }

    /// <summary>A pasta em que o pacote entra, a partir de <c>~mods</c>; nula ao desfazer e ao instalar um download.</summary>
    public string? Folder { get; init; }

    /// <summary>Na ordem em que seriam feitas.</summary>
    public required IReadOnlyList<InstallStep> Steps { get; init; }

    /// <summary>IDs dos mods que saem de <c>~mods</c>.</summary>
    public required IReadOnlyList<string> Disabled { get; init; }

    /// <summary>Como os mods que saem deixam de valer. Ao desfazer, não há escolha, e o valor não conta.</summary>
    public DisableMethod Method { get; init; } = DisableMethod.Move;

    /// <summary>O plano desfaz uma instalação.</summary>
    public bool IsUndo { get; init; }

    /// <summary>
    /// O arquivo baixado de onde vieram os mods; nulo se o que entra, ou sai, é um pacote gerado pelo programa. O programa
    /// só o lê.
    /// </summary>
    public string? Archive { get; init; }

    /// <summary>O hash de <see cref="Archive"/> quando o plano foi feito. Ao desfazer, diz se ele ainda guarda os mods.</summary>
    public string? ArchiveSha256 { get; init; }

    /// <summary>
    /// Numa reinstalação, a versão instalada tem os mesmos arquivos de jogo que a nova; ao desfazer uma, a anterior tem os
    /// mesmos que a instalada. Para o jogo, nada muda: só o manifesto, que ele não lê, é outro.
    /// </summary>
    public bool IsSameVersion { get; init; }

    /// <summary>
    /// As pastas que vão ficar vazias depois dos passos e saem no fim. Ao instalar, as de <c>~mods</c> de onde os mods
    /// desativados saíram; ao desfazer, as que a instalação criou, ou a do pacote. Não entram no <see cref="Code"/>: uma
    /// pasta só sai se estiver vazia, então nada do que está nela se perde.
    /// </summary>
    public IReadOnlyList<string> EmptyFolders { get; init; } = [];

    /// <summary>
    /// Ao desfazer: a pasta do pacote na pasta de saída, quando ela guarda exatamente os arquivos que a instalação
    /// copiou. Só então o usuário pode pedir que ele saia de lá também. Nula se ela não os guarda mais.
    /// </summary>
    public string? PackageFolder { get; init; }

    /// <summary>
    /// Ao desfazer, se o usuário pediu: os arquivos do pacote na pasta de saída, que saem no fim, depois que a pasta do
    /// jogo voltou ao que era. Entram no <see cref="Code"/>, porque nada fica com uma cópia deles.
    /// </summary>
    public IReadOnlyList<string> PackageFiles { get; init; } = [];

    /// <summary>
    /// Os arquivos do pacote que saem de <c>~mods</c> e não existem iguais em nenhum outro lugar: ao desfazer, os da cópia
    /// instalada; numa reinstalação, os da versão anterior. Saem mesmo assim; o plano avisa antes, e o usuário pode
    /// guardar uma cópia (<see cref="BackupFolder"/>).
    /// </summary>
    public IReadOnlyList<string> UniqueFiles { get; init; } = [];

    /// <summary>
    /// Ao desfazer uma reinstalação: os arquivos de jogo da versão anterior que não têm como voltar, porque não ficou uma
    /// cópia deles, ou porque a que ficou mudou. Se falta um só, nada da versão anterior volta, e o pacote sai do jogo: um
    /// pacote pela metade pode impedir o jogo de abrir. O manifesto não conta, porque o jogo não o lê.
    /// </summary>
    public IReadOnlyList<string> MissingFiles { get; init; } = [];

    /// <summary>
    /// A pasta que o usuário escolheu para guardar o que sai do pacote: ao desfazer, a versão instalada; numa
    /// reinstalação, a anterior. Nula se ele não pediu.
    /// </summary>
    public string? BackupFolder { get; init; }

    /// <summary>A pasta nova, dentro de <see cref="BackupFolder"/>, em que a cópia fica, com o nome do pacote.</summary>
    public string? BackupDirectory { get; init; }

    /// <summary>O que acontece com as pastas que ficam vazias, para a confirmação. Nulo se nenhuma sai.</summary>
    public string? FoldersPromise => EmptyFolders.Count == 0 ? null
        : IsUndo ? Tr("The empty folders that the installation created are removed too.")
        : Tr("The folders left empty in ~mods are removed too. Undoing the installation creates them again.");

    /// <summary>
    /// Ao desfazer, o que é apagado e o que garante que nada mais se perde, para a confirmação. Nulo se o plano não
    /// desfaz uma instalação.
    /// </summary>
    public string? UndoPromise
    {
        get
        {
            if (!IsUndo) return null;
            if (Archive is not null) return DownloadRemoval;
            var package = PackageFiles.Count > 0
                ? Tr("The package is deleted from ~mods and, as you asked, from the output folder.")
                : Steps.All(s => s.Kind != StepKind.Delete) ? null
                : BackupDirectory is not null ? Tr($"The copy of the package in ~mods is deleted after being saved in {BackupDirectory}.")
                : UniqueFiles.Count > 0 ? Tr("The copy of the package in ~mods is deleted, and this version of it doesn't exist anywhere else.")
                : Tr("The copy of the package in ~mods is deleted, because the output folder has the same files.");
            var rest = Steps.Any(s => s.Kind == StepKind.Extract)
                ? package is null
                    ? Tr("A zip is only removed after everything in it is back in place and checked.")
                    : Tr("Other than that, a zip is only removed after everything in it is back in place and checked.")
                : package is null ? Tr("No files are deleted.") : Tr("No other files are deleted.");
            return package is null ? rest : $"{package} {rest}";
        }
    }

    /// <summary>Ao desfazer a instalação de um download: o que ela pôs no jogo sai, e o que ela desligou volta.</summary>
    private string DownloadRemoval
    {
        get
        {
            if (Steps.All(s => s.Kind != StepKind.Delete)) return Tr("No files are deleted.");
            var removed = (BackupDirectory, UniqueFiles.Count) switch
            {
                (not null, _) => Tr($"What the installation copied is deleted from the game after being saved in {BackupDirectory}."),
                (_, 0) => Tr($"What the installation copied is deleted from the game, and the downloaded file stays in {Archive}."),
                (_, var count) => Plural(count,
                    "What the installation copied is deleted from the game, and one of the files doesn't have an identical copy anywhere else.",
                    "What the installation copied is deleted from the game, and {0} files don't have an identical copy anywhere else."),
            };
            return $"{removed} {Tr("No other files are deleted.")}";
        }
    }

    /// <summary>
    /// Ao desfazer a instalação de um download: o que se perde, e por quê, para avisar antes. Nulo se não se perde nada, ou
    /// se o plano é de um pacote.
    /// </summary>
    public string? DownloadLoss
    {
        get
        {
            if (Archive is null || UniqueFiles.Count == 0) return null;
            const int shown = 3;
            var names = string.Join(", ", UniqueFiles.Take(shown).Select(Path.GetFileName));
            if (UniqueFiles.Count > shown) names = Tr($"{names} and {UniqueFiles.Count - shown} more");
            return Plural(UniqueFiles.Count,
                "{1} doesn't have an identical copy anywhere else: it changed after the installation, or {2} is no longer in the downloads folder as it was. Once the installation is undone, it's lost.",
                "{0} files don't have an identical copy anywhere else ({1}): they changed after the installation, or {2} is no longer in the downloads folder as it was. Once the installation is undone, they're lost.",
                names, Path.GetFileName(Archive));
        }
    }

    /// <summary>A pasta mais funda que contém todos os arquivos dados, como a de um script com subpastas.</summary>
    public static string FolderOf(IEnumerable<string> files)
    {
        var folders = files.Select(f => Path.GetDirectoryName(f)!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var common = folders.MinBy(f => f.Length)!;
        while (Path.GetDirectoryName(common) is { } parent && !folders.TrueForAll(f => GameLayout.IsIn(common, f))) common = parent;
        return common;
    }

    /// <summary>
    /// Numa reinstalação, o que acontece com a versão anterior do pacote, para a confirmação. Nulo se não há versão
    /// anterior, ou se o plano desfaz uma instalação.
    /// </summary>
    public string? PreviousPromise => IsUndo ? null
        : IsSameVersion && BackupDirectory is null ? Tr("The installed version of the package is replaced by another one with the same game files.")
        : Steps.FirstOrDefault(s => s.Kind == StepKind.Delete) is not { } deleted ? null
        : BackupDirectory is not null ? Tr($"The previous version of the package is deleted from ~mods after being saved in {BackupDirectory}.")
        : UniqueFiles.Count > 0 ? Tr("The previous version of the package is deleted from ~mods, and it doesn't exist anywhere else.")
        : Tr($"The previous version of the package is deleted from ~mods, and an identical copy stays in {Path.GetDirectoryName(deleted.Target)}.");

    /// <summary>
    /// O começo da promessa de uma instalação: "Nada é apagado". Com pastas saindo, isso deixaria de ser verdade; nenhum arquivo
    /// é, e as pastas estão vazias. Depois de <see cref="PreviousPromise"/>, "Fora ela, nada é apagado".
    /// </summary>
    public string NothingIsDeleted => (PreviousPromise, EmptyFolders.Count) switch
    {
        (null, 0) => Tr("Nothing is deleted"),
        (null, _) => Tr("No files are deleted"),
        (_, 0) => Tr("Other than that, nothing is deleted"),
        _ => Tr("Other than that, no files are deleted"),
    };

    /// <summary>O mesmo, quando os mods que saem viram um zip.</summary>
    public string NothingIsLost => PreviousPromise is null ? Tr("Nothing is lost") : Tr("Other than that, nothing is lost");

    /// <summary>
    /// Código que confirma exatamente este plano. Se o método, qualquer arquivo ou destino mudar, o código muda, e
    /// uma confirmação antiga deixa de valer.
    /// </summary>
    public string Code => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
        Package + "\n" + Method + "\n" + string.Join('\n', Steps.Select(s => $"{s.Kind}|{s.Source}|{s.Target}").Concat(PackageFiles.Select(f => $"apaga|{f}"))))).AsSpan(0, 4));
}

/// <summary>O que desfazer uma instalação fez além dos passos do plano.</summary>
/// <param name="RemovedFolders">As pastas que a instalação criou e que saíram por terem ficado vazias.</param>
/// <param name="UndeletedFiles">
/// Os arquivos que deviam ter sido apagados e não foram, porque mudaram depois do plano ou porque o sistema não deixou:
/// da cópia do pacote em <c>~mods</c>, já com um nome que o jogo não lê, ou do pacote na pasta de saída. A pasta do jogo
/// já voltou ao que era.
/// </param>
public sealed record RollbackResult(IReadOnlyList<string> RemovedFolders, IReadOnlyList<string> UndeletedFiles);

/// <summary>Problema com uma instalação; a mensagem vai direto para a tela.</summary>
public sealed class InstallException(string message, Exception? inner = null) : Exception(message, inner);

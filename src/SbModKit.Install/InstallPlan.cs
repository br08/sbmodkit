using System.Security.Cryptography;
using System.Text;
using SbModKit.Core.Domain;

namespace SbModKit.Install;

public enum StepKind
{
    /// <summary>Copia um arquivo do pacote para a pasta do jogo.</summary>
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
/// Uma operação com um arquivo. Não existe operação de apagar (§4.2), com uma exceção, pedida pelo usuário, no método
/// <see cref="DisableMethod.Zip"/>: um arquivo só sai quando os mesmos bytes estão num zip conferido, e um zip só sai
/// quando cada arquivo dele está de volta, conferido. As pastas vazias que saem ao desfazer não são passos: veja
/// <see cref="InstallPlan.EmptyFolders"/>.
/// </summary>
/// <param name="Mod">A quem o arquivo pertence.</param>
/// <param name="Sha256">
/// Hash do arquivo. Só nos passos de zip, em que confere o zip, e nas cópias, em que registra o que foi instalado.
/// </param>
public sealed record InstallStep(StepKind Kind, string Mod, string Source, string Target, string? Sha256 = null);

/// <summary>Tudo o que uma instalação faria, para mostrar antes de pedir a confirmação.</summary>
public sealed record InstallPlan
{
    /// <summary>Nome do pacote que entra.</summary>
    public required string Package { get; init; }

    /// <summary>Na ordem em que seriam feitas.</summary>
    public required IReadOnlyList<InstallStep> Steps { get; init; }

    /// <summary>IDs dos mods que saem de <c>~mods</c>.</summary>
    public required IReadOnlyList<string> Disabled { get; init; }

    /// <summary>
    /// Como o que sai deixa de valer. Ao desfazer, é sempre <see cref="DisableMethod.Move"/>: só o pacote sai, e vai para
    /// <c>~mods_disabled</c>.
    /// </summary>
    public DisableMethod Method { get; init; } = DisableMethod.Move;

    /// <summary>
    /// Ao desfazer: as pastas que a instalação criou e que vão ficar vazias depois dos passos. Elas saem no fim. Não
    /// entram no <see cref="Code"/>: uma pasta só sai se estiver vazia, então nada do que está nela se perde.
    /// </summary>
    public IReadOnlyList<string> EmptyFolders { get; init; } = [];

    /// <summary>
    /// Código que confirma exatamente este plano. Se o método, qualquer arquivo ou destino mudar, o código muda, e
    /// uma confirmação antiga deixa de valer.
    /// </summary>
    public string Code => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Package + "\n" + Method + "\n" + string.Join('\n', Steps.Select(s => $"{s.Kind}|{s.Source}|{s.Target}")))).AsSpan(0, 4));
}

/// <summary>Problema com uma instalação; a mensagem vai direto para a tela.</summary>
public sealed class InstallException(string message, Exception? inner = null) : Exception(message, inner);

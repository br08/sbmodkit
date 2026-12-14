using System.Security.Cryptography;
using System.Text;
using SbModKit.Core.Domain;

namespace SbModKit.Install;

public enum StepKind
{
    /// <summary>Copia um arquivo do pacote para a pasta do jogo.</summary>
    Copy,
    /// <summary>Muda um arquivo de lugar dentro da pasta do jogo.</summary>
    Move,
}

/// <summary>Uma operação com um arquivo. Não existe operação de apagar (§4.2).</summary>
/// <param name="Mod">A quem o arquivo pertence.</param>
public sealed record InstallStep(StepKind Kind, string Mod, string Source, string Target);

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
    /// Código que confirma exatamente este plano. Se qualquer arquivo ou destino mudar, o código muda, e
    /// uma confirmação antiga deixa de valer.
    /// </summary>
    public string Code => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Package + "\n" + string.Join('\n', Steps.Select(s => $"{s.Kind}|{s.Source}|{s.Target}")))).AsSpan(0, 4));
}

/// <summary>Problema com uma instalação; a mensagem vai direto para a tela.</summary>
public sealed class InstallException(string message, Exception? inner = null) : Exception(message, inner);

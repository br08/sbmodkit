using System.Security.Cryptography;
using System.Text;

namespace SbModKit.Install;

/// <summary>Tudo o que apagar um mod faria, para mostrar antes de pedir a confirmação. Não pode ser desfeito.</summary>
public sealed record DeletePlan
{
    /// <summary>O ID do mod.</summary>
    public required string Mod { get; init; }

    /// <summary>O nome dele para uma frase.</summary>
    public required string Label { get; init; }

    /// <summary>Primeiro as cópias para <see cref="BackupDirectory"/>, se o usuário pediu; depois, os arquivos que saem.</summary>
    public required IReadOnlyList<InstallStep> Steps { get; init; }

    /// <summary>As pastas que ficam vazias e saem no fim.</summary>
    public IReadOnlyList<string> EmptyFolders { get; init; } = [];

    /// <summary>Onde continua uma cópia igual do mod: o arquivo baixado ou a pasta do pacote. Nulo se nenhuma foi achada.</summary>
    public string? Copy { get; init; }

    /// <summary>A pasta nova, com o nome do mod, em que a cópia fica; nula se o usuário não pediu uma.</summary>
    public string? BackupDirectory { get; init; }

    /// <summary>Não fica nenhuma cópia de que se saiba.</summary>
    public bool IsLost => Copy is null && BackupDirectory is null;

    /// <summary>Os arquivos que saem do jogo.</summary>
    public IEnumerable<string> Files => Steps.Where(s => s.Kind == StepKind.Delete).Select(s => s.Source);

    /// <summary>Código que confirma exatamente este plano, como o <see cref="InstallPlan.Code"/>.</summary>
    public string Code => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
        $"apagar\n{Mod}\n{string.Join('\n', Steps.Select(s => $"{s.Kind}|{s.Source}|{s.Target}|{s.Sha256}"))}")).AsSpan(0, 4));
}

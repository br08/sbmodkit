using SbModKit.Core.Domain;
using SbModKit.Install;

namespace SbModKit.Workspace;

/// <summary>Uma instalação planejada e o que o usuário precisa saber antes de confirmar.</summary>
public sealed record InstallPreview
{
    public required InstallPlan Plan { get; init; }

    public required BuildManifest Manifest { get; init; }

    /// <summary>Mods que continuariam ligados e trazem algum arquivo do pacote. Em cada arquivo desses, só um dos dois teria efeito.</summary>
    public required IReadOnlyList<ModPackage> Overlapping { get; init; }

    /// <summary>Mods que o pacote junta e que não estão instalados; não há o que tirar.</summary>
    public required IReadOnlyList<string> NotInstalled { get; init; }
}

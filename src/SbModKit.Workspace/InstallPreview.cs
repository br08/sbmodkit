using SbModKit.Core.Domain;
using SbModKit.Install;

namespace SbModKit.Workspace;

/// <summary>Uma instalação planejada e o que o usuário precisa saber antes de confirmar.</summary>
public sealed record InstallPreview
{
    public required InstallPlan Plan { get; init; }

    public required BuildManifest Manifest { get; init; }

    /// <summary>
    /// O nome com que o pacote passa a aparecer depois de instalado, e o da pasta dele: o que o usuário digitou ao gerá-lo.
    /// Nulo se nada muda, porque ele já tem um nome ou porque fica o dos arquivos.
    /// </summary>
    public string? NewName { get; init; }

    /// <summary>Mods que continuariam ligados e trazem algum arquivo do pacote. Em cada arquivo desses, só um dos dois teria efeito.</summary>
    public required IReadOnlyList<ModPackage> Overlapping { get; init; }

    /// <summary>Mods que o pacote junta e que não estão instalados; não há o que tirar.</summary>
    public required IReadOnlyList<string> NotInstalled { get; init; }

    /// <summary>Os mods de que o pacote precisa e que não vão estar ligados, uma frase por mod.</summary>
    public IReadOnlyList<string> MissingNeeds { get; init; } = [];

    /// <summary>
    /// Os mods ligados que o plano deixa onde estão e que trazem algum arquivo do pacote. A versão anterior do próprio
    /// pacote não é um deles: ela sai, apagada, para a nova entrar.
    /// </summary>
    internal static IReadOnlyList<ModPackage> FindOverlapping(InstallPlan plan, BuildManifest manifest, IEnumerable<ModPackage> enabled)
    {
        // Só uma cópia deixa o arquivo de origem onde estava.
        var leaving = plan.Steps.Where(s => s.Kind != StepKind.Copy).Select(s => s.Source).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var assets = manifest.Assets.Select(a => a.GamePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. enabled.Where(m => !m.Files.Any(leaving.Contains) && m.Assets.Any(a => assets.Contains(a.GamePath)))];
    }

    /// <summary>Quem valeria, com o pacote instalado, nos arquivos que ele e o mod dado trazem.</summary>
    public Precedence Against(ModPackage rival)
    {
        var package = LoadOrder.Installed(Manifest, Plan.Folder);
        var files = package.Assets.Select(a => a.GamePath).Intersect(rival.Assets.Select(a => a.GamePath), StringComparer.OrdinalIgnoreCase).ToList();
        return LoadOrder.Of([rival, package], files);
    }
}

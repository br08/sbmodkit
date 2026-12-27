using SbModKit.Core.Domain;
using SbModKit.Workspace;

namespace SbModKit.App.ViewModels;

internal static class ClashText
{
    /// <summary>O aviso de que gerar o pacote com este nome passaria por cima de outro.</summary>
    /// <param name="names">Como chamar os mods do que está lá.</param>
    public static string? Of(PackageClash? clash, ModNames names) => clash is null
        ? null
        : $"Já existe {clash.Folder}, {clash.Describe(names)}. Gerar este pacote com o mesmo nome passa por cima do que está lá.";
}

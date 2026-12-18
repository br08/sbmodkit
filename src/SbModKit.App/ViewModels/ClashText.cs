using SbModKit.Workspace;

namespace SbModKit.App.ViewModels;

internal static class ClashText
{
    /// <summary>O aviso de que gerar o pacote com este nome passaria por cima de outro.</summary>
    public static string? Of(PackageClash? clash) => clash is null
        ? null
        : $"Já existe {clash.Folder}, {clash.Description}. Gerar este pacote com o mesmo nome passa por cima do que está lá.";
}

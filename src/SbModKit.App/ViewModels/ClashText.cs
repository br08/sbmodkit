using SbModKit.Core.Domain;
using SbModKit.Workspace;

namespace SbModKit.App.ViewModels;

internal static class ClashText
{
    /// <summary>O aviso de que gerar o pacote com este nome passaria por cima de outro.</summary>
    /// <param name="names">Como chamar os mods do que está lá.</param>
    public static Message? Of(PackageClash? clash, ModNames names) => clash is null
        ? null
        : Message.Of($"{clash.Folder} already exists: {clash.Describe(names)}. Building this package with the same name overwrites it.");
}

using SbModKit.Core.Domain;

namespace SbModKit.App.ViewModels;

/// <summary>Um mod numa lista.</summary>
/// <param name="SharedFiles">Quantos arquivos dele outro mod ligado também traz.</param>
public sealed record ModItem(ModPackage Mod, int SharedFiles, IReadOnlyList<string> Warnings)
{
    public ModItem(ModPackage mod)
        : this(mod, 0, [])
    {
    }

    public string Name => Mod.Name;

    /// <summary>Muda tabelas ou shows, então tem o que mostrar por dentro.</summary>
    public bool HasValues => Mod.Assets.Any(a => IsTable(a) || IsShow(a));

    public bool IsOff => !Mod.Enabled;

    public bool HasWarnings => Warnings.Count > 0;

    public string? Shared => SharedFiles == 0 ? null : Counted.Of(SharedFiles, "arquivo em comum", "arquivos em comum");

    public string Subtitle => string.Join(" · ", new[]
    {
        Kind,
        Mod.Assets.Count > 0 ? Counted.Of(Mod.Assets.Count, "arquivo", "arquivos") : null,
        Mod.Archive?.PublishedAt is { } date ? $"de {date:dd/MM/yyyy}" : null,
        IsOff ? $"desligado ({Mod.EnabledSource})" : null,
    }.OfType<string>());

    private string Kind => Mod.Kind switch
    {
        ModKind.Zen or ModKind.LegacyPak when Mod.Assets.Any(IsTable) => "Tabelas",
        ModKind.Zen or ModKind.LegacyPak when Mod.Assets.Any(IsShow) => "Shows de skill",
        ModKind.Zen or ModKind.LegacyPak => "Aparência e outros arquivos",
        ModKind.LogicMod => "Blueprint (UE4SS)",
        ModKind.Ue4ssLua => "Script (UE4SS)",
        ModKind.CpsPlugin => "Plugin do CPS",
        _ => "DLL carregadora",
    };

    /// <summary>
    /// Identifica o mod numa lista. Um ligado e uma cópia desativada dele têm o mesmo ID, e pode haver uma cópia em
    /// <c>~mods_disabled</c> e outra com <c>.disabled</c> no nome, dentro de <c>~mods</c>.
    /// </summary>
    internal static string KeyOf(ModPackage mod) => $"{mod.Id}|{mod.Enabled}|{mod.Folder}".ToUpperInvariant();

    private static bool IsTable(ProvidedAsset asset) => asset.AssetClass == "DataTable";

    private static bool IsShow(ProvidedAsset asset) => asset.AssetClass.StartsWith("SB", StringComparison.Ordinal);
}

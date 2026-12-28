using SbModKit.Core;
using SbModKit.Core.Domain;

namespace SbModKit.Scanner;

/// <summary>
/// Estima a classe de um asset pelo caminho e pelo nome, seguindo as convenções do jogo. É só uma
/// estimativa para o inventário: quem decide se algo pode ser mesclado é a leitura do asset.
/// </summary>
public static class AssetClassifier
{
    private static readonly (string Folder, string Class)[] Folders =
    [
        ("/Game/Local/Data/", "DataTable"),
        ("/Game/Local/Localize/", "StringTable"),
        ("/Game/Mods/", "Blueprint"),
    ];

    private static readonly (string Prefix, string Class)[] Prefixes =
    [
        ("MI_", "MaterialInstanceConstant"),
        ("MF_", "MaterialFunction"),
        ("M_", "Material"),
        ("T_", "Texture2D"),
        ("SK_", "SkeletalMesh"),
        ("SM_", "StaticMesh"),
        ("ABP_", "AnimBlueprint"),
        ("BP_", "Blueprint"),
        ("WB_", "WidgetBlueprint"),
        ("WBP_", "WidgetBlueprint"),
        ("AM_", "AnimMontage"),
        ("NS_", "NiagaraSystem"),
        ("PHYS_", "PhysicsAsset"),
    ];

    private static readonly (string Marker, string Class)[] Markers =
    [
        ("/Show/", "SBShowData"),
        ("/BlendSpace/", "BlendSpace"),
        ("_PhysicsAsset", "PhysicsAsset"),
        ("_Physics", "PhysicsAsset"),
        ("_Skeleton", "Skeleton"),
        ("_AnimBP", "AnimBlueprint"),
        ("/Texture/", "Texture2D"),
        ("/Textures/", "Texture2D"),
        ("/Material/", "Material"),
        ("/Materials/", "Material"),
        ("/Mesh/", "SkeletalMesh"),
        ("/Animation/", "AnimSequence"),
        ("/Sound/", "Sound"),
        ("/FX/", AssetClassText.VisualEffect),
    ];

    public static string Guess(string gamePath, bool hasBulkData)
    {
        var extension = Path.GetExtension(gamePath);
        if (!gamePath.StartsWith("/Game/", StringComparison.OrdinalIgnoreCase) && extension.Length is > 1 and <= 8)
        {
            return extension.Equals(".ini", StringComparison.OrdinalIgnoreCase) ? AssetClassText.Settings : extension;
        }
        foreach (var (folder, name) in Folders)
        {
            if (gamePath.StartsWith(folder, StringComparison.OrdinalIgnoreCase)) return name;
        }
        var shortName = GamePath.ShortName(gamePath);
        foreach (var (prefix, name) in Prefixes)
        {
            if (shortName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return name;
        }
        foreach (var (marker, name) in Markers)
        {
            if (gamePath.Contains(marker, StringComparison.OrdinalIgnoreCase)) return name;
        }
        return hasBulkData ? AssetClassText.MeshOrTexture : "Asset";
    }
}

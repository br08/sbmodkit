using SbModKit.Toolchain;

namespace SbModKit.Tests.Toolchain;

/// <summary>Os nomes que a extração experimenta para a física que uma malha cita e ninguém tem.</summary>
public sealed class PhysicsNamesTests
{
    [Fact]
    public void Sao_o_nome_da_malha_e_o_da_pasta_com_os_finais_de_fisica() =>
        Assert.Equal(
            [
                "/Game/Art/PC/CH_P_EVE_Fusion/CH_P_EVE_Fusion_NoAcc_PhysicsAsset",
                "/Game/Art/PC/CH_P_EVE_Fusion/CH_P_EVE_Fusion_NoAcc_Physics",
                "/Game/Art/PC/CH_P_EVE_Fusion/CH_P_EVE_Fusion_PhysicsAsset",
                "/Game/Art/PC/CH_P_EVE_Fusion/CH_P_EVE_Fusion_Physics",
            ],
            ModExtractor.PhysicsNames("/Game/Art/PC/CH_P_EVE_Fusion/CH_P_EVE_Fusion_NoAcc"));

    [Fact]
    public void Malha_com_o_nome_da_pasta_nao_repete_nomes() =>
        Assert.Equal(
            ["/Game/Art/PC/CH_P_EVE_48/CH_P_EVE_48_PhysicsAsset", "/Game/Art/PC/CH_P_EVE_48/CH_P_EVE_48_Physics"],
            ModExtractor.PhysicsNames("/Game/Art/PC/CH_P_EVE_48/CH_P_EVE_48"));
}

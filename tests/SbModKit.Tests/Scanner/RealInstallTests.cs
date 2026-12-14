using SbModKit.Core.Domain;
using SbModKit.Tests.Support;

namespace SbModKit.Tests.Scanner;

[Collection(GameCollection.Name)]
[Trait("Categoria", "Integração")]
public class RealInstallTests(GameFixture fixture)
{
    /// <summary>Critério de aceite da F1.</summary>
    [Fact]
    public async Task CharacterDeadTable_aparece_fornecida_por_dois_mods()
    {
        fixture.RequireInstalled("Better Gunplay - Remove only the slow motion effect/RemoveSlowMotion_P");
        fixture.RequireInstalled("Smooth Combat - No Slow Motion/DeadEnemy_NoSlowMo_P");
        var inventory = await (await fixture.OpenWorkspaceAsync()).ScanAsync(cancellation: TestContext.Current.CancellationToken);

        var entry = Assert.Single(inventory.Overlaps(), o => o.GamePath == "/Game/Local/Data/CharacterDeadTable");

        Assert.Equal("DataTable", entry.AssetClass);
        Assert.Equal(["DeadEnemy_NoSlowMo_P", "RemoveSlowMotion_P"], entry.ProvidedBy.Select(m => m.Name).Order());
    }

    [Fact]
    public async Task Todos_os_tipos_de_mod_instalados_sao_reconhecidos()
    {
        var inventory = await (await fixture.OpenWorkspaceAsync()).ScanAsync(cancellation: TestContext.Current.CancellationToken);

        Assert.Contains(inventory.Mods, m => m.Kind == ModKind.Zen && m.Assets.Count > 0);
        // Todo mod em container ligado tem de ter sido lido; um vazio indicaria falha silenciosa do retoc.
        Assert.Empty(inventory.Mods.Where(m => m.IsMergeable && m.Enabled && m.Assets.Count == 0).Select(m => m.Id));
        Assert.Matches("^[0-9a-f]{64}$", inventory.Build.Id);
    }
}

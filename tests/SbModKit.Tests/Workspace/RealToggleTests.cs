using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;
using SbModKit.Workspace;

namespace SbModKit.Tests.Workspace;

/// <summary>Os planos de ligar e desligar sobre a instalação de verdade. Só lê: nenhum plano é executado.</summary>
[Collection(GameCollection.Name)]
[Trait("Categoria", "Integração")]
public class RealToggleTests(GameFixture fixture)
{
    private const string Skin = "9_Stellar Blade Panties Remover/AA_SBPR_MANDATORY_P";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>Dezenas de trajes usam a pele deste mod. A conta é refeita aqui com a lista do retoc, sem o cache.</summary>
    [Fact]
    public async Task Desligar_a_pele_de_que_os_trajes_dependem_diz_quantos_sao()
    {
        fixture.RequireInstalled(Skin);
        var workspace = await fixture.OpenWorkspaceAsync();
        var mod = await workspace.FindToToggleAsync("AA_SBPR_MANDATORY", isOn: false, Cancellation);
        Assert.Equal(Skin, mod.Id);

        var preview = await workspace.Profiles.PlanToggleAsync([new ModToggle(mod, false)], Cancellation);

        Assert.Equal(mod.Files.Count, preview.Plan.Steps.Count);
        var skin = mod.Assets.Select(a => a.PackageId!.Value).ToHashSet();
        var users = 0;
        foreach (var folder in (await workspace.ScanAsync(cancellation: Cancellation)).Mods.Where(m => m is { Enabled: true, IsMergeable: true, Utoc: not null } && m.Id != mod.Id).GroupBy(m => m.Folder))
        {
            var names = folder.Select(m => m.Name).ToHashSet();
            users += (await fixture.Retoc.ListAsync(folder.Key, includeImports: true, Cancellation)).Where(c => names.Contains(c.Container) && c.ImportedPackages.Any(skin.Contains)).Select(c => c.Container).Distinct().Count();
        }
        Assert.True(users > 1);
        Assert.StartsWith($"{users} mods que continuam ligados usam arquivos do AA_SBPR_MANDATORY_P que o jogo não tem: ", Assert.Single(preview.Notes));
    }

    [Fact]
    public async Task O_mod_e_achado_pelo_nome_ou_pelo_caminho_e_o_que_nao_da_e_recusado_com_o_motivo()
    {
        fixture.RequireInstalled(Skin);
        var workspace = await fixture.OpenWorkspaceAsync();
        var path = Path.Combine(fixture.ModsDirectory, Skin.Replace('/', Path.DirectorySeparatorChar) + ".pak");
        Assert.Equal(Skin, (await workspace.FindToToggleAsync(path, isOn: false, Cancellation)).Id);
        // Já está ligado: o plano sai vazio.
        Assert.Empty((await workspace.Profiles.PlanToggleAsync([new ModToggle(await workspace.FindToToggleAsync(Skin, isOn: true, Cancellation), true)], Cancellation)).Plan.Steps);

        Assert.Contains("corresponde a mais de um mod", (await Assert.ThrowsAsync<WorkspaceException>(() => workspace.FindToToggleAsync("_P", isOn: false, Cancellation))).Message);
        Assert.Contains("Nenhum mod instalado", (await Assert.ThrowsAsync<WorkspaceException>(() => workspace.FindToToggleAsync("não existe", isOn: false, Cancellation))).Message);
        var script = (await workspace.ScanAsync(cancellation: Cancellation)).Mods.FirstOrDefault(m => m.Kind is ModKind.Ue4ssLua or ModKind.LogicMod);
        if (script is not null) Assert.Contains("não é um pak de ~mods", (await Assert.ThrowsAsync<InstallException>(() => workspace.Profiles.PlanToggleAsync([new ModToggle(script, false)], Cancellation))).Message);
    }
}

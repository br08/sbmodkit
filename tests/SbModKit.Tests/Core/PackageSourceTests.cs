using SbModKit.Core.Domain;

namespace SbModKit.Tests.Core;

/// <summary>Onde está agora cada mod de que um pacote foi feito.</summary>
public class PackageSourceTests
{
    [Fact]
    public void Cada_mod_e_achado_pelo_conteudo_ainda_que_tenha_mudado_de_pasta_e_de_nome()
    {
        var package = Package(("A_P", "a"), ("Velha/B_P", "b"), ("C_P", "c"));

        var found = PackageSource.Find(package, [package, Mod("Nova/Outro_P", "b", on: false), Mod("A_P", "a", on: true)]);

        Assert.Equal([("A_P", true), ("Nova/Outro_P", true), (null, false)], found.Select(s => (s.Mod?.Id, s.IsSame)));
        Assert.Equal(["A_P", "Velha/B_P", "C_P"], found.Select(s => s.Input.Mod));
    }

    [Fact]
    public void De_duas_copias_iguais_vale_a_ligada_e_depois_a_do_mesmo_lugar()
    {
        var package = Package(("A_P", "a"));
        var (there, elsewhere) = (Mod("A_P", "a", on: false), Mod("Copia/A_P", "a", on: false));

        Assert.Same(there, Assert.Single(PackageSource.Find(package, [elsewhere, there])).Mod);
        Assert.True(Assert.Single(PackageSource.Find(package, [there, elsewhere with { Enabled = true }])).Mod!.Enabled);
    }

    [Fact]
    public void Duas_entradas_iguais_nao_usam_a_mesma_copia()
    {
        var package = Package(("A_P", "a"), ("Copia/A_P", "a"));

        Assert.Equal(["A_P", null], PackageSource.Find(package, [Mod("A_P", "a", on: false)]).Select(s => s.Mod?.Id));
    }

    [Fact]
    public void Sem_o_mesmo_conteudo_vale_o_nome_se_so_um_mod_o_tem()
    {
        var package = Package(("Traje/A_P", "a"));

        var updated = Assert.Single(PackageSource.Find(package, [Mod("Outra/A_P", "a2", on: false)]));
        Assert.Equal(("Outra/A_P", false), (updated.Mod?.Id, updated.IsSame));
        // Dois com o nome, nenhum no lugar guardado: não se sabe qual deles é.
        Assert.Null(Assert.Single(PackageSource.Find(package, [Mod("Outra/A_P", "a2", on: false), Mod("Mais uma/A_P", "a3", on: false)])).Mod);
        Assert.Equal("Traje/A_P", Assert.Single(PackageSource.Find(package, [Mod("Outra/A_P", "a2", on: true), Mod("Traje/A_P", "a3", on: false)])).Mod?.Id);
    }

    /// <summary>O pacote pode ter o nome de um dos mods, e um mod do UE4SS ou um trio incompleto não tem como ser ligado.</summary>
    [Fact]
    public void O_proprio_pacote_e_o_que_nao_da_para_ligar_nao_contam()
    {
        var package = Package(("Junto_P", "a"), ("Meio_P", "m"));
        var half = Mod("Meio_P", "m", on: false);

        Assert.All(PackageSource.Find(package, [package, half with { Files = [half.Files[0], half.Files[1]] }]), s => Assert.Null(s.Mod));
    }

    private static ModPackage Package(params (string Id, string Content)[] inputs) =>
        Mod("Junto_P", "junto", on: true) with { GeneratedAs = PackageKind.Merge, MadeFrom = [.. inputs.Select(i => new PackageInput(i.Id, i.Content, null))] };

    private static ModPackage Mod(string id, string content, bool on) => new()
    {
        Id = id, Name = Path.GetFileName(id), Folder = "/mods", Kind = ModKind.Zen, Fingerprint = content, Enabled = on,
        Files = [.. new[] { ".pak", ".ucas", ".utoc" }.Select(e => $"/{(on ? "ligados" : "desligados")}/{id}{e}")],
    };
}

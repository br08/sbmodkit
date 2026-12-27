using SbModKit.Core.Domain;

namespace SbModKit.Tests.Core;

/// <summary>Como os mods são chamados: pelo nome na página do Nexus, e pelo do arquivo quando só ele distingue.</summary>
public class ModNamesTests
{
    [Fact]
    public void O_nome_da_pagina_basta_se_so_um_mod_veio_dela()
    {
        var mods = ModNames.Distinguish([Mod("KH/KH_v2_P", "Cabelo Bonito"), Mod("Cores/Azul_P", "Cores"), Mod("Cores/Rosa_P", "Cores"), Mod("Meu_P", null)]);

        Assert.Equal(["Cabelo Bonito", "Cores", "Cores", "Meu_P"], mods.Select(m => m.Title));
        Assert.Equal(["Cabelo Bonito", "Cores (Azul_P)", "Cores (Rosa_P)", "Meu_P"], mods.Select(m => m.Label));
    }

    [Fact]
    public void Uma_copia_desativada_do_mesmo_mod_nao_obriga_a_dizer_o_arquivo()
    {
        var mods = ModNames.Distinguish([Mod("KH/KH_v2_P", "Cabelo"), Mod("Antigos/KH_v2_P", "Cabelo") with { Enabled = false }]);

        Assert.All(mods, m => Assert.Equal("Cabelo", m.Label));
    }

    [Fact]
    public void Um_ID_vira_o_nome_do_mod_mesmo_que_ele_tenha_mudado_de_pasta()
    {
        var names = new ModNames(ModNames.Distinguish([Mod("KH/KH_v2_P", "Cabelo"), Mod("Meu_P", null)]));

        Assert.Equal("Cabelo", names.Of("KH/KH_v2_P"));
        Assert.Equal("Cabelo", names.Of("dentro do zip/KH_v2_P"));
        Assert.Equal("Meu_P", names.Of("Meu_P"));
        Assert.Equal("Apagado_P", names.Of("Pasta/Apagado_P"));
        Assert.Equal("KH_v2_P", ModNames.None.Of("KH/KH_v2_P"));
    }

    [Fact]
    public void Um_nome_de_arquivo_que_dois_mods_de_paginas_diferentes_usam_nao_diz_a_pagina()
    {
        var names = new ModNames(ModNames.Distinguish([Mod("A/Traje_P", "Traje Preto"), Mod("B/Traje_P", "Traje Branco")]));

        Assert.Equal("Traje Branco", names.Of("B/Traje_P"));
        Assert.Equal("Traje_P", names.Of("C/Traje_P"));
    }

    [Fact]
    public void Numa_lista_os_da_mesma_pagina_ficam_juntos()
    {
        var names = new ModNames(ModNames.Distinguish([Mod("Cores/Rosa_P", "Cores"), Mod("Cores/Azul_P", "Cores"), Mod("Cores/Verde_P", "Cores"), Mod("KH_P", "Cabelo")]));

        Assert.Equal(["Zeta_P", "Cores (Rosa_P, Azul_P)", "Cabelo"], names.ListOf(["Zeta_P", "Cores/Rosa_P", "KH_P", "Cores/Azul_P"]));
        Assert.Equal(["Cores (Verde_P)"], names.ListOf(["Cores/Verde_P"]));
    }

    private static ModPackage Mod(string id, string? page) => new()
    {
        Id = id,
        Name = id[(id.LastIndexOf('/') + 1)..],
        Folder = "/jogo",
        Kind = ModKind.Zen,
        Files = [],
        Fingerprint = id,
        Archive = new SourceArchive(id + ".zip", null, page is null ? null : 77) { PageName = page },
    };
}

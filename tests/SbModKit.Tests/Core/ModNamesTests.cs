using SbModKit.Core.Domain;

namespace SbModKit.Tests.Core;

/// <summary>Como os mods são chamados: pelo nome que o usuário deu ou o da página do Nexus, e pelo do arquivo quando só ele distingue.</summary>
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

    [Fact]
    public void O_nome_que_o_usuario_deu_vale_no_lugar_do_da_pagina_e_do_arquivo()
    {
        var given = Given(("00_allinone_p", "Meu pacote"), ("KH_v2_P", "Rabo de cavalo"));
        var mods = given.ApplyTo([Mod("00_AllInOne_P/00_AllInOne_P", null), Mod("KH/KH_v2_P", "Cabelo"), Mod("Traje_P", "Traje")]);

        Assert.Equal(["Meu pacote", "Rabo de cavalo", "Traje"], mods.Select(m => m.Title));
        Assert.Equal(["Meu pacote", "Rabo de cavalo", "Traje"], mods.Select(m => m.Label));
        Assert.Equal(["Cabelo", "Traje"], mods.Skip(1).Select(m => m.PageName));
        // Tirado o nome, volta o de antes.
        Assert.Equal(["00_AllInOne_P", "Cabelo", "Traje"], GivenNames.None.ApplyTo(mods).Select(m => m.Label));
    }

    [Fact]
    public void O_mesmo_nome_em_dois_mods_obriga_a_dizer_o_arquivo()
    {
        var mods = Given(("Azul_P", "Traje"), ("Rosa_P", "Cor-de-rosa")).ApplyTo([Mod("Cores/Azul_P", "Cores"), Mod("Cores/Rosa_P", "Cores"), Mod("Cores/Verde_P", "Cores"), Mod("Traje_P", "Traje")]);

        // O Verde ficou sozinho com o nome da página.
        Assert.Equal(["Traje (Azul_P)", "Cor-de-rosa", "Cores", "Traje (Traje_P)"], mods.Select(m => m.Label));
        Assert.Equal(["Traje (Traje_P, Azul_P)", "Cor-de-rosa"], new ModNames(mods).ListOf(["Traje_P", "Cores/Rosa_P", "Cores/Azul_P"]));
    }

    [Fact]
    public void Um_pacote_que_nao_esta_instalado_tambem_e_chamado_pelo_nome_que_o_usuario_deu()
    {
        var names = new ModNames([Mod("Traje_P", "Traje")], Given(("00_AllInOne_P", "Meu pacote")));

        Assert.Equal("Meu pacote", names.Of("00_AllInOne_P"));
        Assert.Equal("Meu pacote", names.OfPackage("00_allinone_p"));
        Assert.Equal("Outro_P", names.OfPackage("Outro_P"));
        // Um pacote com o nome do arquivo de um mod não é ele, e não ganha o nome da página.
        Assert.Equal("Traje_P", names.OfPackage("Traje_P"));
        Assert.Null(names.GivenTo("Traje_P"));
    }

    [Fact]
    public void O_nome_que_um_pacote_vai_ter_vale_antes_de_ser_guardado_e_nao_muda_os_outros()
    {
        var before = new ModNames([Mod("Traje_P", "Traje"), Mod("Combate_P/Combate_P", null)], Given(("Outro_P", "Meu outro")));

        var names = before.With("Combate_P", "Combate");

        // O instalado com os mesmos arquivos é a versão anterior dele.
        Assert.Equal(["Combate", "Combate", "Traje", "Meu outro"], new[] { "Combate_P", "Combate_P/Combate_P", "Traje_P", "Outro_P" }.Select(names.Of));
        Assert.Equal("Combate_P", before.Of("Combate_P"));
        Assert.Equal("Novo", names.With("combate_p", "Novo").OfPackage("Combate_P"));
    }

    private static GivenNames Given(params (string File, string Name)[] names) => new(names.Select(n => KeyValuePair.Create(n.File, n.Name)));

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

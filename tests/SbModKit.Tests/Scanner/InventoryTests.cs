using SbModKit.Core;
using SbModKit.Core.Domain;

namespace SbModKit.Tests.Scanner;

public class InventoryTests
{
    private const string DeadTable = "/Game/Local/Data/CharacterDeadTable";

    [Fact]
    public void Asset_de_dois_mods_ligados_aparece_na_matriz()
    {
        var inventory = Inventory(
            Mod("A/RemoveSlowMotion_P", [DeadTable]),
            Mod("B/DeadEnemy_P", ["/game/local/data/characterdeadtable", "/Game/Art/T_X"]));

        var entry = Assert.Single(inventory.Overlaps());

        Assert.Equal(DeadTable, entry.GamePath);
        Assert.Equal(["A/RemoveSlowMotion_P", "B/DeadEnemy_P"], entry.ProvidedBy.Select(m => m.Id));
    }

    [Fact]
    public void Mod_de_LogicMods_conta_na_matriz_como_os_outros()
    {
        const string actor = "/Game/Mods/QuickSprintAnywhere/ModActor";
        var inventory = Inventory(Mod("Herald/Herald_P", [actor]), Mod("LogicMods/Quick/QuickSprintAnywhere", [actor]) with { Kind = ModKind.LogicMod });

        var entry = Assert.Single(inventory.Overlaps());

        Assert.Equal(["Herald/Herald_P", "LogicMods/Quick/QuickSprintAnywhere"], entry.ProvidedBy.Select(m => m.Id));
        static string Describe(AssetEntry e) => $"{e.GamePath}: {string.Join(" × ", e.ProvidedBy.Select(m => m.Id))}";
        Assert.Equal(inventory.Overlaps().Select(Describe), SbModKit.Core.Domain.Inventory.OverlapsOf(inventory.Mods).Select(Describe));
    }

    [Fact]
    public void Mod_desligado_nao_conta_como_sobreposicao() =>
        Assert.Empty(Inventory(Mod("A_P", [DeadTable]), Mod("B_P", [DeadTable], enabled: false)).Overlaps());

    [Theory]
    [InlineData("eve-all-in-one-mod", "Eve/Eve-All-in-One-Mod_P")]
    [InlineData("Eve-All-in-One-Mod_P", "Eve/Eve-All-in-One-Mod_P")]
    [InlineData(@"Eve\Eve-All-in-One-Mod_P", "Eve/Eve-All-in-One-Mod_P")]
    [InlineData("all-in", "Eve/Eve-All-in-One-Mod_P")]
    [InlineData("Shield", "ESE/Shield_P")]
    public void Mod_e_encontrado_pelo_nome_pelo_caminho_ou_por_um_trecho(string query, string expected)
    {
        var inventory = Inventory(Mod("Eve/Eve-All-in-One-Mod_P", []), Mod("ESE/Shield_P", []), Mod("ESE/Shield_Extra_P", []));
        Assert.Equal([expected], inventory.Find(query).Select(m => m.Id));
    }

    [Fact]
    public void Trecho_ambiguo_devolve_todos_os_candidatos() =>
        Assert.Equal(2, Inventory(Mod("ESE/Shield_A_P", []), Mod("ESE/Shield_B_P", [])).Find("shield").Count);

    [Fact]
    public void O_nome_na_pagina_do_Nexus_tambem_acha_o_mod_mas_o_do_arquivo_vale_antes()
    {
        var inventory = Inventory(Mod("KH/KH_v2_P", []) with { Archive = From("Beautiful Hair & More") }, Mod("Hair_P", []), Mod("Traje_P", []) with { Archive = From("KH_v2_P") });

        Assert.Equal(["KH/KH_v2_P"], inventory.Find("beautiful hair & more").Select(m => m.Id));
        Assert.Equal(["KH/KH_v2_P"], inventory.Find("& More").Select(m => m.Id));
        Assert.Equal(["Hair_P"], inventory.Find("hair").Select(m => m.Id));
        Assert.Equal(["KH/KH_v2_P"], inventory.Find("KH_v2_P").Select(m => m.Id));

        static SourceArchive From(string page) => new("a.zip", null, 1) { PageName = page };
    }

    [Fact]
    public void O_nome_que_o_usuario_deu_tambem_acha_o_mod_e_o_da_pagina_continua_achando()
    {
        var inventory = Inventory(
            Mod("00_AllInOne_P/00_AllInOne_P", []) with { CustomName = "Meu pacote" },
            Mod("KH/KH_v2_P", []) with { CustomName = "Rabo de cavalo", Archive = new SourceArchive("a.zip", null, 1) { PageName = "Beautiful Hair" } });

        Assert.Equal(["00_AllInOne_P/00_AllInOne_P"], inventory.Find("meu pacote").Select(m => m.Id));
        Assert.Equal(["00_AllInOne_P/00_AllInOne_P"], inventory.Find("allinone").Select(m => m.Id));
        Assert.Equal(["KH/KH_v2_P"], inventory.Find("de cavalo").Select(m => m.Id));
        Assert.Equal(["KH/KH_v2_P"], inventory.Find("Beautiful").Select(m => m.Id));
    }

    private static Inventory Inventory(params ModPackage[] mods) =>
        new(new GameLayout("/jogo"), new GameBuild(new string('0', 64), DateTimeOffset.UnixEpoch), mods, []);

    private static ModPackage Mod(string id, string[] assets, bool enabled = true) => new()
    {
        Id = id,
        Name = id[(id.LastIndexOf('/') + 1)..],
        Folder = "/jogo",
        Kind = ModKind.Zen,
        Files = [],
        Fingerprint = id,
        Enabled = enabled,
        Assets = [.. assets.Select(a => new ProvidedAsset(a, a, null, "DataTable", true, 0, false))],
    };
}

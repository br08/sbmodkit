using SbModKit.Core.Domain;
using SbModKit.Edit;
using SbModKit.Toolchain.Probes;

namespace SbModKit.Tests.Scanner;

public class LoadOrderTests
{
    private const string Effect = "/Game/Local/Data/EffectTable";

    [Fact]
    public void Da_o_mesmo_vencedor_do_teste_1_no_jogo()
    {
        // No jogo, apareceu a dica do Peixe: a do pak que está na primeira pasta.
        var mods = PriorityProbe.Candidates.Select(c => Mod($"{c.Folder}/{c.PackageName}")).ToList();

        var winner = LoadOrder.Of(mods, [Effect]).Winner;

        Assert.Equal("SBModKit_A/SBModKit_M1_P", winner?.Id);
        Assert.Equal("UI_Tip_009", PriorityProbe.Candidates.Single(c => $"{c.Folder}/{c.PackageName}" == winner?.Id).TipKey);
    }

    [Fact]
    public void Primeiro_decide_a_pasta_e_na_mesma_pasta_o_nome_do_arquivo()
    {
        // Pasta: no jogo, os inimigos ficaram marcados por uns 8 s, o tempo do ESE-Shield; com o All-in-One, seriam uns 30 s.
        // Nome do arquivo: no jogo, o Bloqueio Perfeito tirou 2 pontos de Equilíbrio, o valor do All-in-One.
        var shield = Mod("ESE-Shield/ESE-Shield_P");
        var aio = Mod("Modified Execution Damage/Eve-All-in-One-Mod_P");
        var med = Mod("Modified Execution Damage/Modified Execution Damage_P");

        Assert.Same(shield, LoadOrder.Of([aio, shield], [Effect]).Winner);
        Assert.Same(aio, LoadOrder.Of([med, aio], [Effect]).Winner);
    }

    [Fact]
    public void Algarismos_vem_antes_das_letras_e_do_sublinhado()
    {
        var sbprx = Mod("1_SBPRX/PlanetDivingSuit6thV3_P");
        var cape = Mod("Planet Diving Suit (6th) V3 Cape Removal/PlanetDivingSuit6thV3(Type2)_P");
        var alt = Mod("0_Stellar Blade Panties Remover Alt/AquaPearl_NoStockings_P");
        var merged = Mod($"{PackageName.DefaultMerge}/{PackageName.DefaultMerge}");

        Assert.Same(sbprx, LoadOrder.Of([cape, sbprx], [Effect]).Winner);
        Assert.Same(merged, LoadOrder.Of([alt, sbprx, cape, merged], [Effect]).Winner);
    }

    /// <summary>O que o jogo respondeu no teste 11, em 2026-12-20, pelo final do caminho do pak que venceu.</summary>
    [Theory]
    [InlineData("01", "Alfa/Ctl2_P")]
    [InlineData("02", "Mg_P")]
    [InlineData("03", "bola_P")]
    [InlineData("04", "Sol - Extra/Pre2_P")]
    [InlineData("05", "Zebra_P")]
    [InlineData("06", "Éa_P")]
    [InlineData("07", "Zetb_2_P")]
    [InlineData("08", "Alfc_P")]
    [InlineData("09", "Zetd_10_P")]
    [InlineData("10", "Alfe_3_P")]
    [InlineData("11", "Zetf_1.3_P")]
    [InlineData("12", "Zetg_P")]
    [InlineData("13", "Alfh")]
    [InlineData("14", "Zeti_p")]
    [InlineData("15", "Zetj_P")]
    [InlineData("16", "Alfk_P")]
    [InlineData("17", "Base/Dentro_P")]
    [InlineData("18", "10x_P")]
    [InlineData("19", "#a_P")]
    [InlineData("20", "Zetl_P")]
    [InlineData("22", "Zetm_P")]
    public void Da_o_mesmo_vencedor_do_teste_11_no_jogo(string id, string measured)
    {
        var test = OrderProbe.Cases.Single(c => c.Id == id);
        var mods = test.Candidates.Select(c => AsMod(test, c)).ToList();

        var winners = new[] { LoadOrder.Of(mods, [test.Asset]), LoadOrder.Of([.. mods.AsEnumerable().Reverse()], [test.Asset]) };

        Assert.All(winners, w => Assert.Equal((test.Candidates.Single(c => c.File.EndsWith("/" + measured, StringComparison.Ordinal)).Name, null), (w.Winner?.Name, w.Doubt)));

        static ModPackage AsMod(OrderCase test, OrderCandidate candidate)
        {
            var isLogic = candidate.File.StartsWith("LogicMods/", StringComparison.Ordinal);
            return Mod(isLogic ? candidate.File : candidate.File["~mods/".Length..]) with
            {
                Kind = isLogic ? ModKind.LogicMod : candidate.Content == OrderContent.Container ? ModKind.Zen : ModKind.LegacyPak,
                Assets = [new ProvidedAsset(test.Asset, candidate.Content == OrderContent.Texts ? "SB/Content/Game.locres" : "SB/Content/Caso.uasset", candidate.Content == OrderContent.Container ? 1UL : null, "", true, 0, false)],
            };
        }
    }

    /// <summary>Nomes de mods de verdade, com números que não estão sozinhos antes do _P.</summary>
    [Theory]
    [InlineData("CombatOverhaul/CombatOverhaul_v1.3_P")]
    [InlineData("Orca/orcaSuit-aMat-Collar-435_P")]
    [InlineData("40A/40A Cyber Magician Edit-4014_P")]
    [InlineData("Suit/PlanetDivingSuit6thV3(Type2)_P")]
    [InlineData("Dodge/PerfectDodge__NoSlowMo_P")]
    [InlineData("x_2/_P")]
    public void So_um_numero_sozinho_antes_do_P_passa_na_frente(string id) =>
        Assert.Equal("0/0_P", LoadOrder.Of([Mod(id), Mod("0/0_P")], [Effect]).Winner?.Id);

    [Fact]
    public void Um_mod_com_numero_vence_o_pacote_de_um_merge()
    {
        var hair = Mod("Hair/A2_Hair_Red_2_P");

        Assert.Same(hair, LoadOrder.Of([Mod($"{PackageName.DefaultMerge}/{PackageName.DefaultMerge}"), hair], [Effect]).Winner);
    }

    [Theory]
    [InlineData("Z/Z_1.3_P", "Z/Y_2_P", "tem um ponto")]
    [InlineData("Z/Z_0.5_P", "Z/Y_P", "formato que o teste no jogo não mediu")]
    [InlineData("Z/Z_-2_P", "Z/Y_P", "formato que o teste no jogo não mediu")]
    [InlineData("イヴ/A_P", "Z/Y_P", "ideograma")]
    public void Nao_afirma_o_que_nenhum_teste_mediu(string id, string other, string doubt)
    {
        var precedence = LoadOrder.Of([Mod(id), Mod(other)], [Effect]);

        Assert.Null(precedence.Winner);
        Assert.Contains(doubt, precedence.Doubt);
    }

    [Fact]
    public void Nos_arquivos_soltos_no_pak_vale_o_ultimo_e_so_entre_nomes_de_mesmo_final()
    {
        const string ini = "/SB/Config/DefaultGame.ini";
        ModPackage WithIni(string id) => Mod(id) with { Assets = [Asset(Effect), new ProvidedAsset(ini, ini, null, "Ini", true, 10, false)] };
        var intro = WithIni("Intro/Fast-Intro_P");
        var other = WithIni("Other/Other_P");

        Assert.Same(other, LoadOrder.Of([intro, other], [ini]).Winner);
        Assert.Same(intro, LoadOrder.Of([intro, other], [Effect]).Winner);
        // Nos dois juntos, não há um só vencedor.
        Assert.Equal("nos assets vale o Fast-Intro_P, e nos arquivos soltos no .pak, como DefaultGame.ini, o Other_P", LoadOrder.Of([intro, other], [Effect, ini]).Doubt);
        Assert.Contains("só comparou nomes com o mesmo final", LoadOrder.Of([intro, WithIni("Other/Other_2_P")], [ini]).Doubt);
    }

    [Fact]
    public void Um_asset_fora_de_container_nao_vale_nem_sozinho()
    {
        ModPackage Legacy(string id) => Mod(id) with { Kind = ModKind.LegacyPak, Assets = [new ProvidedAsset(Effect, "SB/Content/Local/Data/EffectTable.uasset", null, "DataTable", false, 0, false)] };
        var container = Mod("Z/Z");

        Assert.Same(container, LoadOrder.Of([Legacy("A/A_2_P"), container], [Effect]).Winner);
        Assert.Contains("num container (.utoc)", LoadOrder.Of([Legacy("A/A_P"), Legacy("B/B_P")], [Effect]).Doubt);
    }

    [Fact]
    public void Conta_os_arquivos_em_que_vale_outro_mod()
    {
        var aio = Mod("Modified Execution Damage/Eve-All-in-One-Mod_P", Effect, "/Game/Local/Data/SkillResultTable");
        var med = Mod("Modified Execution Damage/Modified Execution Damage_P", "/Game/Local/Data/SkillResultTable");
        var shield = Mod("ESE-Shield/ESE-Shield_P", Effect);
        var g = Mod("Eva/イ_P", "/Game/Art/X");
        var gr = Mod("Eva/ヴ_P", "/Game/Art/X");

        var losses = LoadOrder.LossesOf(Inventory.OverlapsOf([aio, med, shield, g, gr]));

        Assert.Equal((1, 0, 2, false), (losses[aio.Id].Lost, losses[aio.Id].Unsure, losses[aio.Id].Files, losses[aio.Id].HasNoEffect));
        Assert.Same(shield, Assert.Single(losses[aio.Id].Winners));
        Assert.True(losses[med.Id].HasNoEffect);
        Assert.Same(aio, Assert.Single(losses[med.Id].Winners));
        Assert.False(losses.ContainsKey(shield.Id));
        Assert.Equal((0, 1), (losses[g.Id].Lost, losses[g.Id].Unsure));
    }

    [Fact]
    public void O_pacote_instalado_fica_numa_pasta_com_o_nome_dele()
    {
        var manifest = Interface.Samples.Manifest("00_Merged_P", PackageKind.Merge, Interface.Samples.Build) with
        {
            Assets = [new ManifestAsset(Effect, AssetOrigin.Patched, ["A"], 3), new ManifestAsset("/SB/Config/DefaultGame.ini", AssetOrigin.LooseFile, ["B"], 1)],
        };

        var package = LoadOrder.Installed(manifest);

        Assert.Equal("00_Merged_P/00_Merged_P", package.Id);
        Assert.Same(package, LoadOrder.Of([Mod("ESE-Shield/ESE-Shield_P"), package], [Effect]).Winner);
        // No arquivo solto, vale o último.
        var ini = "/SB/Config/DefaultGame.ini";
        var intro = Mod("Intro/Fast-Intro_P") with { Assets = [new ProvidedAsset(ini, ini, null, "Ini", true, 10, false)] };
        Assert.Same(intro, LoadOrder.Of([intro, package], [ini]).Winner);
    }

    [Fact]
    public void Junta_os_nomes_como_numa_frase() =>
        Assert.Equal(["", "A_P", "A_P e B_P", "A_P, B_P e C_P"], new[] { 0, 1, 2, 3 }.Select(n => LoadOrder.NamesOf(new[] { "A/A_P", "B/B_P", "C/C_P" }.Take(n).Select(id => Mod(id)))));

    private static ModPackage Mod(string id, params string[] assets) => new()
    {
        Id = id,
        Name = id[(id.LastIndexOf('/') + 1)..],
        Folder = "/jogo/SB/Content/Paks/~mods/" + id,
        Kind = ModKind.Zen,
        Files = [],
        Fingerprint = id,
        Assets = [.. (assets.Length == 0 ? [Effect] : assets).Select(Asset)],
    };

    private static ProvidedAsset Asset(string gamePath) => new(gamePath, gamePath, 1, "DataTable", false, 0, false);
}

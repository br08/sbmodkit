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

    [Fact]
    public void Nao_afirma_quando_um_caractere_que_o_teste_nao_mediu_decide()
    {
        // "_" vem antes das letras se o jogo compara em minúsculas e depois delas se compara em maiúsculas.
        var underscore = LoadOrder.Of([Mod("MR09/MR09G_P"), Mod("MR09/MR09GR_P")], [Effect]);
        // Uma pasta cujo nome é o começo do de outra: depende de o jogo ordenar o caminho inteiro ou pasta por pasta.
        var prefix = LoadOrder.Of([Mod("Smooth Combat/A_P"), Mod("Smooth Combat - No Slow Motion/B_P")], [Effect]);
        var accent = LoadOrder.Of([Mod("Éclair/A_P"), Mod("Zeta/B_P")], [Effect]);

        Assert.All(new[] { underscore, prefix, accent }, p =>
        {
            Assert.Null(p.Winner);
            Assert.Contains("o teste no jogo não mediu", p.Doubt);
        });
    }

    [Theory]
    [InlineData("LogicMods/Quick/QuickSprintAnywhere", ModKind.LogicMod, "fica em LogicMods")]
    [InlineData("Legacy/Old_P", ModKind.LegacyPak, "não tem container")]
    [InlineData("Plain/Plain", ModKind.Zen, "não termina em _P")]
    [InlineData("Hair/A2_Hair_Red_2_P", ModKind.Zen, "número antes do _P")]
    public void Nao_afirma_nos_casos_que_o_teste_nao_cobriu(string id, ModKind kind, string doubt)
    {
        var precedence = LoadOrder.Of([Mod("A/A_P"), Mod(id) with { Kind = kind }], [Effect]);

        Assert.Null(precedence.Winner);
        Assert.Contains(doubt, precedence.Doubt);
    }

    [Fact]
    public void Arquivo_do_pak_fora_do_container_nao_tem_regra_medida()
    {
        const string ini = "/SB/Config/DefaultGame.ini";
        var intro = Mod("Intro/Fast-Intro_P") with { Assets = [Asset(Effect), new ProvidedAsset(ini, ini, null, "Ini", true, 10, false)] };
        var other = Mod("Other/Other_P") with { Assets = [Asset(Effect), new ProvidedAsset(ini, ini, null, "Ini", true, 10, false)] };

        Assert.Contains("fora do container", LoadOrder.Of([intro, other], [ini]).Doubt);
        Assert.Same(intro, LoadOrder.Of([intro, other], [Effect]).Winner);
    }

    [Fact]
    public void Conta_os_arquivos_em_que_vale_outro_mod()
    {
        var aio = Mod("Modified Execution Damage/Eve-All-in-One-Mod_P", Effect, "/Game/Local/Data/SkillResultTable");
        var med = Mod("Modified Execution Damage/Modified Execution Damage_P", "/Game/Local/Data/SkillResultTable");
        var shield = Mod("ESE-Shield/ESE-Shield_P", Effect);
        var g = Mod("MR09/MR09G_P", "/Game/Art/X");
        var gr = Mod("MR09/MR09GR_P", "/Game/Art/X");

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
        Assert.Contains("fora do container", LoadOrder.Of([Mod("Intro/Fast-Intro_P"), package], ["/SB/Config/DefaultGame.ini"]).Doubt);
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

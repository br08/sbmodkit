using SbModKit.Core.Domain;
using SbModKit.Toolchain;
using SbModKit.Workspace;

namespace SbModKit.Tests.Workspace;

/// <summary>
/// De que mods um pacote gerado precisa ligados, como o original precisava, e o que o programa diz ao gerar e ao instalar
/// (docs/tasks/F9_TRAJES.md, item 4).
/// </summary>
public sealed class PackageNeedsTests
{
    private const ulong Suit = 1;
    private const ulong Skin = 10;
    private const ulong Hair = 11;
    private const ulong InGame = 99;

    [Fact]
    public void Precisa_de_quem_traz_o_que_o_pacote_usa_e_nao_traz()
    {
        var skin = Mod("Pele_P", brings: [Skin]);
        var hair = Mod("Cabelo_P", brings: [Hair]);
        var unrelated = Mod("Outro_P", brings: [50]);

        var needs = PackageNeeds.Find([Package(Suit, uses: [Skin, Hair, InGame])], [unrelated, skin, hair]);

        Assert.Equal([("Pele_P", new[] { Skin }), ("Cabelo_P", new[] { Hair })], needs.Select(n => (n.Mod, n.Packages.ToArray())));
    }

    [Fact]
    public void O_que_ja_esta_no_pacote_nao_faz_falta()
    {
        // A pele entrou no pacote junto com o traje.
        var needs = PackageNeeds.Find([Package(Suit, uses: [Skin]), Package(Skin, uses: [])], [Mod("Pele_P", brings: [Skin])]);

        Assert.Empty(needs);
    }

    [Fact]
    public void Entre_duas_versoes_do_mesmo_mod_basta_uma_e_vale_a_ligada()
    {
        var off = Mod("Pele antiga_P", enabled: false, brings: [Skin]);
        var on = Mod("Pele_P", brings: [Skin]);

        var needs = PackageNeeds.Find([Package(Suit, uses: [Skin])], [off, on]);

        Assert.Equal("Pele_P", Assert.Single(needs).Mod);
    }

    [Fact]
    public void Um_mod_que_traz_tudo_basta_e_os_addons_que_repetem_parte_dele_nao_entram()
    {
        var addon = Mod("Addon_P", brings: [Skin]);
        var materials = Mod("Materiais_P", brings: [Skin, Hair]);

        var needs = PackageNeeds.Find([Package(Suit, uses: [Skin, Hair])], [addon, materials]);

        Assert.Equal("Materiais_P", Assert.Single(needs).Mod);
    }

    [Fact]
    public void Ao_gerar_diz_quais_mods_deixar_ligados()
    {
        Assert.Empty(PackageNeeds.Describe(Manifest()));
        Assert.Equal(
            ["O Traje_P usa arquivos do Pele_P, como o mod original. Deixe o Pele_P ligado, ou o pacote pode aparecer com defeito."],
            PackageNeeds.Describe(Manifest(new ManifestNeed("Pele_P", "Pele_P", [Skin]))));
        Assert.Equal(
            ["O Traje_P usa arquivos de outros mods, como os originais: Pele_P e Cabelo_P. Deixe-os ligados, ou o pacote pode aparecer com defeito."],
            PackageNeeds.Describe(Manifest(new ManifestNeed("Pele_P", "Pele_P", [Skin]), new ManifestNeed("Cabelo_P", "Cabelo_P", [Hair]))));
    }

    [Fact]
    public void Ao_instalar_avisa_do_mod_que_nao_vai_estar_ligado()
    {
        var manifest = Manifest(new ManifestNeed("Pele_P", "Pele_P", [Skin]), new ManifestNeed("Cabelo_P", "Cabelo_P", [Hair]));
        var hair = Mod("Cabelo_P", brings: [Hair]);

        Assert.Equal(
            ["O Traje_P usa arquivos do Pele_P, que não está ligado. Ligue também o Pele_P, ou o pacote pode aparecer com defeito."],
            PackageNeeds.FindMissing(manifest, [hair], []));
    }

    [Fact]
    public void Ao_instalar_avisa_quando_a_propria_instalacao_desliga_o_mod()
    {
        var skin = Mod("Pele_P", brings: [Skin]);

        Assert.Equal(
            ["O Traje_P usa arquivos do Pele_P, que esta instalação desliga. Ligue o Pele_P de novo depois, ou o pacote pode aparecer com defeito."],
            PackageNeeds.FindMissing(Manifest(new ManifestNeed("Pele_P", "Pele_P", [Skin])), [], [skin]));
    }

    [Fact]
    public void Ao_instalar_outro_mod_com_os_mesmos_pacotes_serve()
    {
        var other = Mod("Pele nova_P", brings: [Skin]);

        Assert.Empty(PackageNeeds.FindMissing(Manifest(new ManifestNeed("Pele_P", "Pele_P", [Skin])), [other], []));
    }

    [Fact]
    public void Manifesto_antigo_sem_a_lista_carrega_sem_nada_a_dizer()
    {
        using var folder = new TempDirectory(Path.GetTempPath(), "manifesto");
        var file = folder.Combine(BuildManifest.FileName);
        Manifest().Save(file);
        File.WriteAllText(file, File.ReadAllText(file).Replace("\"needs\": [],", "", StringComparison.Ordinal));
        Assert.DoesNotContain("needs", File.ReadAllText(file), StringComparison.Ordinal);

        Assert.Empty(BuildManifest.Load(file).Needs);
    }

    private static ContainerChunk Package(ulong id, ulong[] uses) =>
        new("pacote", $"{id}", ContainerChunk.ExportBundle, id, 1, null, $"SB/Content/Mods/{id}.uasset", uses);

    private static ModPackage Mod(string name, bool enabled = true, ulong[]? brings = null) => new()
    {
        Id = name,
        Name = name,
        Folder = name,
        Kind = ModKind.Zen,
        Files = [$"{name}.utoc"],
        Fingerprint = $"{name}-conteudo".PadRight(16, '0'),
        Enabled = enabled,
        Assets = [.. (brings ?? []).Select(id => new ProvidedAsset($"/Game/Mods/{name}/{id}", $"SB/Content/Mods/{name}/{id}.uasset", id, "SkeletalMesh", false, 1, false))],
    };

    private static BuildManifest Manifest(params ManifestNeed[] needs) => new()
    {
        Package = "Traje_P", Kind = PackageKind.Edit, CreatedAt = DateTimeOffset.UnixEpoch, Game = new GameBuild(new string('0', 64), DateTimeOffset.UnixEpoch), Rules = "1",
        Tools = new Dictionary<string, string>(), Inputs = [], Decisions = [], Assets = [], Outputs = [], Needs = needs,
    };
}

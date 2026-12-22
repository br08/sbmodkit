using SbModKit.Core.Domain;
using SbModKit.Toolchain;
using SbModKit.Workspace;

namespace SbModKit.Tests.Workspace;

/// <summary>Quais mods ficam ao lado de um mod na extração: os que têm os pacotes que ele importa e o jogo não tem.</summary>
public sealed class ModNeighborsTests
{
    private const ulong Skin = 10;
    private const ulong Hair = 11;
    private const ulong Physics = 12;
    private const ulong InGame = 99;

    private readonly Dictionary<string, HashSet<ulong>> _uses = [];
    private readonly List<ModPackage> _installed = [];
    private readonly List<ModPackage> _siblings = [];
    private int _siblingCalls;

    private CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private ModNeighbors Neighbors()
    {
        var index = new PackageIndex([new ContainerChunk("jogo", "", ContainerChunk.ExportBundle, InGame, 1, null, "SB/Content/Art/Malha.uasset", [])]);
        return new ModNeighbors(
            _ => Task.FromResult<IPackageIndex>(index),
            (mod, _) => Task.FromResult<IReadOnlySet<ulong>>(_uses.GetValueOrDefault(mod.Fingerprint) ?? []),
            _ => Task.FromResult<IReadOnlyList<ModPackage>>(_installed),
            (_, _) =>
            {
                _siblingCalls++;
                return Task.FromResult<IReadOnlyList<ModPackage>>(_siblings);
            });
    }

    [Fact]
    public async Task Sao_os_mods_que_tem_o_que_falta_ligados_primeiro()
    {
        var dress = Mod("Traje", uses: [Skin, InGame]);
        var off = Mod("Pele antiga", enabled: false, brings: [Skin]);
        var on = Mod("Pele", brings: [Skin]);
        _installed.AddRange([dress, Mod("Outro", brings: [Hair]), off, on]);

        var found = await Neighbors().FindAsync(dress, Cancellation);

        Assert.Equal(["Pele", "Pele antiga"], found.Select(m => m.Name));
        Assert.Equal(0, _siblingCalls);
    }

    [Fact]
    public async Task O_que_o_jogo_tem_nao_pede_vizinho()
    {
        var dress = Mod("Traje", uses: [InGame]);
        _installed.AddRange([dress, Mod("Malha", brings: [InGame])]);

        Assert.Empty(await Neighbors().FindAsync(dress, Cancellation));
    }

    [Fact]
    public async Task Duas_copias_do_mesmo_mod_contam_uma_vez_e_o_proprio_mod_nao_conta()
    {
        var dress = Mod("Traje", uses: [Skin], brings: [Skin]);
        var copy = dress with { Name = "Traje copiado" };
        var skin = Mod("Pele", brings: [Skin]);
        _installed.AddRange([dress, copy, skin, skin with { Name = "Pele copiada" }]);

        var found = await Neighbors().FindAsync(dress, Cancellation);

        Assert.Equal(["Pele"], found.Select(m => m.Name));
    }

    [Fact]
    public async Task Os_do_mesmo_arquivo_baixado_so_contam_para_o_que_nenhum_instalado_tem()
    {
        var dress = Mod("Traje", uses: [Skin, Physics]);
        _installed.Add(Mod("Pele", brings: [Skin]));
        _siblings.AddRange([Mod("Pele do pacote", brings: [Skin]), Mod("Física", brings: [Physics])]);

        var found = await Neighbors().FindAsync(dress, Cancellation);

        Assert.Equal(["Pele", "Física"], found.Select(m => m.Name));
    }

    [Fact]
    public async Task Pak_sem_container_nao_tem_vizinhos()
    {
        var dress = Mod("Traje", uses: [Skin]) with { Kind = ModKind.LegacyPak };
        _installed.Add(Mod("Pele", brings: [Skin]));

        Assert.Empty(await Neighbors().FindAsync(dress, Cancellation));
    }

    private ModPackage Mod(string name, bool enabled = true, ulong[]? uses = null, ulong[]? brings = null)
    {
        var fingerprint = $"{name}-conteudo".PadRight(16, '0');
        _uses[fingerprint] = [.. uses ?? []];
        return new ModPackage
        {
            Id = name,
            Name = name,
            Folder = name,
            Kind = ModKind.Zen,
            Files = [$"{name}.utoc"],
            Fingerprint = fingerprint,
            Enabled = enabled,
            Assets = [.. (brings ?? []).Select(id => new ProvidedAsset($"/Game/Mods/{name}/{id}", $"SB/Content/Mods/{name}/{id}.uasset", id, "SkeletalMesh", false, 1, false))],
        };
    }
}

using Microsoft.Data.Sqlite;
using SbModKit.Cache;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Scanner;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;
using SbModKit.Workspace;

namespace SbModKit.Tests.Workspace;

/// <summary>Mods abertos de dentro de um arquivo baixado, com as ferramentas de verdade e sem o jogo.</summary>
public sealed class ArchivedModTests : IDisposable
{
    private const string Effects = "/Game/Local/Data/EffectTable";
    private const string Skills = "/Game/Local/Data/SkillResultTable";

    private readonly GameFixture _fixture;
    private readonly TempDirectory _root = new(Path.GetTempPath(), "sbmodkit-avulsos");
    private readonly LooseMods _loose;

    public ArchivedModTests(GameFixture fixture)
    {
        fixture.RequireTools();
        _fixture = fixture;
        var database = new CacheDatabase(_root.Combine("cache", "cache.db"));
        var index = new ModIndex(database, "jogo");
        var archives = new ArchiveIndex(database);
        _loose = new LooseMods(
            new GameScanner(fixture.Retoc, fixture.Repak, FileHasher.Instance, known: index, archives: archives),
            new DownloadScanner(fixture.Retoc, fixture.Repak, null, index, archives, _root.Combine("cache", "tmp")),
            FileHasher.Instance, Store);
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private string Store => _root.Combine("cache", "avulsos");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        _root.Dispose();
    }

    [Theory]
    [InlineData("zip", "zip")]
    [InlineData("zip-lzma", "zip")]
    [InlineData("7z", "7z")]
    [InlineData("rar", "rar")]
    public async Task Abre_o_mod_de_cada_formato(string format, string extension)
    {
        var trio = await SyntheticMod.CreateAsync(_fixture.Retoc, "Azul_P", 1, Effects);
        var file = Archives.Write(_root.Combine($"Cabelo Azul-77-1-0-1755820800.{extension}"), format, [.. trio.In("Pasta"), ("leia.txt", [1])]);

        var mod = await _loose.OpenAsync(file, Cancellation);

        Assert.Equal(("Pasta/Azul_P", "Azul_P", false, "fora da instalação"), (mod.Id, mod.Name, mod.Enabled, mod.EnabledSource));
        Assert.Equal([Effects], mod.Assets.Select(a => a.GamePath));
        Assert.Equal(77, mod.Archive?.NexusId);
        // Os arquivos estão no cache, iguais aos do download, e só os do mod.
        Assert.Equal(trio.Select(f => Convert.ToHexString(f.Content)).Order(), Directory.EnumerateFiles(Store, "*", SearchOption.AllDirectories).Select(f => Convert.ToHexString(File.ReadAllBytes(f))).Order());
        Assert.All(mod.Files, f => Assert.True(File.Exists(f)));
        Assert.Equal(mod.Files, (await _loose.OpenAsync(file, Cancellation)).Files);
    }

    [Fact]
    public async Task Com_mais_de_um_mod_o_nome_do_que_se_quer_vem_no_fim_do_caminho()
    {
        var blue = await SyntheticMod.CreateAsync(_fixture.Retoc, "Azul_P", 1, Effects);
        var pink = await SyntheticMod.CreateAsync(_fixture.Retoc, "Rosa_P", 2, Skills);
        var file = Archives.Write(_root.Combine("Cabelos.7z"), "7z", [.. blue.In("Cores/Azul"), .. pink.In("Cores/Rosa"), .. pink.In("Extra"), ("Luz/Scripts/main.lua", [1])]);

        Assert.Equal([Effects], (await _loose.OpenAsync(Path.Combine(file, "Azul_P"), Cancellation)).Assets.Select(a => a.GamePath));
        // Só o mod pedido foi extraído.
        Assert.Equal(3, Directory.EnumerateFiles(Store, "*", SearchOption.AllDirectories).Count());
        Assert.Equal("Extra/Rosa_P", (await _loose.OpenAsync(Path.Combine(file, "Extra", "Rosa_P"), Cancellation)).Id);
        Assert.Equal("Cores/Rosa/Rosa_P", (await _loose.OpenArchivedAsync(file, "cores/rosa/rosa_p", Cancellation)).Id);

        var unnamed = await FailAsync(file);
        Assert.StartsWith($"Há mais de um mod em \"{file}\"", unnamed);
        Assert.Contains("\"Cabelos.7z/Azul_P\"", unnamed);
        Assert.EndsWith("  Cores/Azul/Azul_P\n  Cores/Rosa/Rosa_P\n  Extra/Rosa_P", unnamed);
        Assert.EndsWith("\n  Cores/Rosa/Rosa_P\n  Extra/Rosa_P", await FailAsync(Path.Combine(file, "Rosa_P")));
        Assert.StartsWith("Não há nenhum mod \"Verde_P\"", await FailAsync(Path.Combine(file, "Verde_P")));
    }

    [Fact]
    public async Task Um_download_danificado_nao_vira_um_mod_errado()
    {
        // O .ucas é grande e não se comprime: o byte trocado no meio é dele, e a lista do download não o lê.
        var trio = await SyntheticMod.CreateAsync(_fixture.Retoc, "Azul_P", 1, Effects);
        var padded = trio.Select(f => f.Name.EndsWith(".ucas", StringComparison.Ordinal) ? (f.Name, [.. f.Content, .. Archives.Noise(100_000, 5)]) : f).ToArray();
        var file = Archives.Write(_root.Combine("Mod.zip"), "zip", padded);
        var bytes = File.ReadAllBytes(file);
        bytes[bytes.Length / 2] ^= 1;
        File.WriteAllBytes(file, bytes);

        var error = await Assert.ThrowsAsync<ModArchiveException>(() => _loose.OpenAsync(file, Cancellation));

        Assert.Equal("Não consegui ler \"Mod.zip\": está incompleto ou corrompido. Baixe-o de novo.", error.Message);
        Assert.True(error.IsForUser());
        Assert.Empty(Directory.EnumerateFileSystemEntries(Store));
    }

    [Fact]
    public async Task Mod_compactado_depois_de_desativado_abre_com_os_nomes_de_sempre()
    {
        var trio = await SyntheticMod.CreateAsync(_fixture.Retoc, "Azul_P", 1, Effects);
        var file = Archives.Write(_root.Combine("Azul_P.zip"), "zip", [.. trio.Select(f => (f.Name + GameLayout.DisabledSuffix, f.Content))]);

        var mod = await _loose.OpenAsync(file, Cancellation);

        Assert.Equal([Effects], mod.Assets.Select(a => a.GamePath));
        Assert.Equal([".pak", ".ucas", ".utoc"], mod.Files.Select(Path.GetExtension).Order());
    }

    [Fact]
    public async Task Um_Blueprint_de_LogicMods_continua_sendo_um()
    {
        var file = Archives.Write(_root.Combine("Corrida.zip"), "zip", await SyntheticMod.CreateAsync(_fixture.Retoc, "Corrida_P", 1, "/Game/Mods/Corrida_P/ModActor"));
        Assert.Equal(ModKind.LogicMod, (await _loose.OpenAsync(file, Cancellation)).Kind);

        // Fora de um download também, quando só o conteúdo pode dizer.
        var folder = Directory.CreateDirectory(_root.Combine("solto")).FullName;
        foreach (var (name, content) in await SyntheticMod.CreateAsync(_fixture.Retoc, "Copia_P", 1, "/Game/Mods/Corrida_P/ModActor")) File.WriteAllBytes(Path.Combine(folder, name), content);
        Assert.Equal(ModKind.Zen, (await _loose.OpenAsync(folder, Cancellation)).Kind);
    }

    [Fact]
    public async Task Sem_nenhum_mod_em_pak_diz_o_que_ha()
    {
        Assert.EndsWith(": é um programa (StellarTool.exe).", await FailAsync(Archives.Write(_root.Combine("Ferramenta.zip"), "zip", ("StellarTool.exe", [1]))));
        Assert.EndsWith(": só há camera.cps, e o programa não compara o que esses mods fazem.", await FailAsync(Archives.Write(_root.Combine("Camera.zip"), "zip", ("CPS/Plugins/camera.cps", [1]))));
        Assert.EndsWith(": o arquivo está vazio. Baixe-o de novo.", await FailAsync(Touch("Vazio.rar")));
        Assert.StartsWith("Não sei abrir", await FailAsync(Touch("foto.png")));
    }

    [Fact]
    public void O_caminho_so_e_dividido_num_arquivo_compactado_que_existe()
    {
        var file = Touch("Mod.7z");
        Directory.CreateDirectory(_root.Combine("pasta.zip"));

        Assert.Equal((file, (string?)null), LooseMods.SplitPath(file));
        Assert.Equal((file, "Pasta/Mod_P"), LooseMods.SplitPath(Path.Combine(file, "Pasta", "Mod_P")));
        Assert.Null(LooseMods.SplitPath(_root.Combine("outro.7z", "Mod_P")));
        Assert.Null(LooseMods.SplitPath(_root.Combine("pasta.zip", "Mod_P")));
        Assert.Null(LooseMods.SplitPath(_root.Combine("Mod_P.utoc")));
    }

    private async Task<string> FailAsync(string path) => (await Assert.ThrowsAsync<WorkspaceException>(() => _loose.OpenAsync(path, Cancellation))).Message;

    private string Touch(string name)
    {
        File.WriteAllBytes(_root.Combine(name), []);
        return _root.Combine(name);
    }
}

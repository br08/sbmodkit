using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Toolchain;

namespace SbModKit.Tests.Install;

/// <summary>Sempre numa instalação falsa, em pasta temporária. Nenhum teste toca na pasta do jogo de verdade.</summary>
public sealed class InstallerTests : IDisposable
{
    private const string Package = "ZZ_Merged_P";

    private readonly TempDirectory _root = new(Path.GetTempPath(), "sbmodkit-instalar");
    private readonly GameLayout _game;
    private readonly Installer _installer;
    private readonly ModPackage _first;
    private readonly ModPackage _second;

    public InstallerTests()
    {
        _game = new GameLayout(_root.Combine("Stellar Blade"));
        _installer = new Installer(_game, FileHasher.Instance);
        _first = AddMod("Pasta A/Um_P", "um");
        _second = AddMod("Dois_P", "dois");
        AddMod("Fica_P", "fica");
        File.WriteAllText(Path.Combine(_game.Mods, "Pasta A", "leia-me.txt"), "do autor");
    }

    public void Dispose() => _root.Dispose();

    [Fact]
    public async Task Planejar_nao_toca_em_nada()
    {
        var before = Snapshot();

        var plan = await PlanAsync(CreatePackage("v1"), _first, _second);

        Assert.Equal(before, Snapshot());
        Assert.Equal(10, plan.Steps.Count);
        Assert.Equal([_first.Id, _second.Id], plan.Disabled);
        Assert.EndsWith(".utoc", plan.Steps[^1].Source);
    }

    [Theory]
    [InlineData("")]
    [InlineData("sim")]
    [InlineData("00000000")]
    public async Task Sem_a_confirmacao_do_plano_nada_acontece(string confirmation)
    {
        var plan = await PlanAsync(CreatePackage("v1"), _first);
        var before = Snapshot();

        Assert.Contains("confirmação não corresponde", Assert.Throws<InstallException>(() => { _installer.Execute(plan, confirmation); }).Message);

        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public async Task Confirmacao_de_um_plano_nao_vale_para_outro()
    {
        var package = CreatePackage("v1");
        Assert.NotEqual((await PlanAsync(package, _first)).Code, (await PlanAsync(package, _first, _second)).Code);
    }

    [Fact]
    public async Task O_pacote_entra_e_os_mods_substituidos_saem_com_outro_nome()
    {
        var before = Snapshot();
        var plan = await PlanAsync(CreatePackage("v1"), _first, _second);

        var record = _installer.Execute(plan, plan.Code);

        var after = Snapshot();
        Assert.Equal("v1.utoc", after[$"~mods/{Package}/{Package}.utoc"]);
        Assert.Contains($"~mods/{Package}/manifest.json", after.Keys);
        Assert.Equal("um.pak", after["~mods_disabled/Pasta A/Um_P.pak.disabled"]);
        Assert.Equal("dois.ucas", after["~mods_disabled/Dois_P.ucas.disabled"]);
        Assert.DoesNotContain("~mods/Dois_P.pak", after.Keys);
        // O que não é dos mods continua onde estava.
        Assert.Equal("fica.pak", after["~mods/Fica_P.pak"]);
        Assert.Equal("do autor", after["~mods/Pasta A/leia-me.txt"]);
        // O jogo carrega qualquer .pak debaixo de Paks.
        Assert.DoesNotContain(after.Keys, f => f.StartsWith("~mods_disabled") && f.EndsWith(".pak"));
        AssertNothingLost(before, after);
        Assert.Equal((record, Package), Assert.Single(_installer.Records().Select(r => (r.Path, r.Record.Package))));
    }

    [Fact]
    public async Task Desfazer_devolve_a_pasta_de_mods_ao_que_era()
    {
        var before = Snapshot();
        var plan = await PlanAsync(CreatePackage("v1"), _first, _second);
        var record = _installer.Execute(plan, plan.Code);
        var installed = Snapshot();

        Assert.Throws<InstallException>(() => _installer.Rollback(record, "errado"));
        Assert.Equal(installed, Snapshot());
        _installer.Rollback(record, _installer.PlanRollback(record).Code);

        var after = Snapshot();
        Assert.Equal(before, Mods(after));
        Assert.Equal("v1.pak", after[$"~mods_disabled/{Package}/{Package}.pak.disabled"]);
        Assert.Contains("já foi desfeita", Assert.Throws<InstallException>(() => { _installer.PlanRollback(record); }).Message);
    }

    [Fact]
    public async Task Falha_no_meio_devolve_tudo_ao_lugar()
    {
        var before = Snapshot();
        var package = CreatePackage("v1");
        var plan = await PlanAsync(package, _first, _second);
        // Some depois do plano feito: os mods já foram tirados quando a cópia falha.
        File.Move(Path.Combine(package, Package + ".ucas"), Path.Combine(package, "sumiu"));

        Assert.Contains("falhou e foi desfeita", Assert.Throws<InstallException>(() => { _installer.Execute(plan, plan.Code); }).Message);

        Assert.Equal(before, Mods(Snapshot()));
        Assert.NotNull(Assert.Single(_installer.Records()).Record.UndoneAt);
    }

    [Fact]
    public async Task Instalacao_interrompida_pode_ser_desfeita()
    {
        var before = Snapshot();
        var plan = await PlanAsync(CreatePackage("v1"), _first);
        var record = _installer.Execute(plan, plan.Code);
        // Como se a energia tivesse caído antes de copiar o último arquivo e de fechar o registro.
        (InstallRecord.Load(record) with { FinishedAt = null }).Save(record);
        File.Move(Path.Combine(_game.Mods, Package, Package + ".utoc"), _root.Combine("nunca-copiado"));

        _installer.Rollback(record, _installer.PlanRollback(record).Code);

        Assert.Equal(before, Mods(Snapshot()));
    }

    [Fact]
    public async Task Versao_anterior_do_mesmo_pacote_sai_e_nada_e_sobrescrito()
    {
        foreach (var version in new[] { "v1", "v2", "v3" })
        {
            var plan = await PlanAsync(CreatePackage(version));
            _installer.Execute(plan, plan.Code);
        }

        var after = Snapshot();
        Assert.Equal("v3.pak", after[$"~mods/{Package}/{Package}.pak"]);
        Assert.Equal("v1.pak", after[$"~mods_disabled/{Package}/{Package}.pak.disabled"]);
        Assert.Equal("v2.pak", after[$"~mods_disabled/outra cópia 2/{Package}/{Package}.pak.disabled"]);
    }

    [Fact]
    public async Task Pacote_alterado_depois_de_gerado_e_recusado()
    {
        var package = CreatePackage("v1");
        File.WriteAllText(Path.Combine(package, Package + ".ucas"), "outra coisa");

        Assert.Contains("não é o arquivo que o manifesto descreve", (await Assert.ThrowsAsync<InstallException>(() => PlanAsync(package))).Message);
    }

    [Fact]
    public async Task Nao_desfaz_por_cima_de_um_mod_posto_de_volta()
    {
        var plan = await PlanAsync(CreatePackage("v1"), _second);
        var record = _installer.Execute(plan, plan.Code);
        AddMod("Dois_P", "nova versão");

        Assert.Contains("já existe outro arquivo", Assert.Throws<InstallException>(() => { _installer.PlanRollback(record); }).Message);
    }

    [Fact]
    public async Task Mod_fora_da_pasta_de_mods_nao_pode_ser_tirado()
    {
        var outside = _first with { Files = [_root.Combine("Downloads", "Um_P.pak")] };

        Assert.Contains("não está em", (await Assert.ThrowsAsync<InstallException>(() => PlanAsync(CreatePackage("v1"), outside))).Message);
    }

    private Task<InstallPlan> PlanAsync(string package, params ModPackage[] disable) =>
        _installer.PlanAsync(package, BuildManifest.Load(Path.Combine(package, BuildManifest.FileName)), disable, TestContext.Current.CancellationToken);

    private ModPackage AddMod(string id, string content)
    {
        var stem = Path.Combine(_game.Mods, id.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(stem)!);
        foreach (var extension in (string[])["pak", "ucas", "utoc"]) File.WriteAllText($"{stem}.{extension}", $"{content}.{extension}");
        return new ModPackage
        {
            Id = id, Name = Path.GetFileName(stem), Folder = Path.GetDirectoryName(stem)!, Kind = ModKind.Zen, Fingerprint = content, Files = [stem + ".pak", stem + ".ucas", stem + ".utoc"],
        };
    }

    private string CreatePackage(string content)
    {
        var directory = _root.Combine("out " + content, Package);
        Directory.CreateDirectory(directory);
        var outputs = new List<FileRecord>();
        foreach (var extension in (string[])["pak", "ucas", "utoc"])
        {
            var file = Path.Combine(directory, $"{Package}.{extension}");
            File.WriteAllText(file, $"{content}.{extension}");
            outputs.Add(new FileRecord(Path.GetFileName(file), new FileInfo(file).Length, FileHasher.Instance.Sha256Async(file).GetAwaiter().GetResult()));
        }
        new BuildManifest
        {
            Package = Package, Kind = PackageKind.Merge, CreatedAt = DateTimeOffset.UtcNow, Game = new GameBuild(new string('a', 64), DateTimeOffset.UnixEpoch), Rules = "1",
            Tools = new Dictionary<string, string>(), Inputs = [], Decisions = [], Assets = [], Outputs = outputs,
        }.Save(Path.Combine(directory, BuildManifest.FileName));
        return directory;
    }

    /// <summary>Todos os arquivos debaixo de Paks, com o conteúdo. Os registros de instalação ficam de fora.</summary>
    private SortedDictionary<string, string> Snapshot() => new(Directory.GetFiles(_game.Paks, "*", SearchOption.AllDirectories)
        .Where(f => !f.EndsWith(InstallRecord.FileSuffix, StringComparison.Ordinal))
        .ToDictionary(f => Path.GetRelativePath(_game.Paks, f).Replace('\\', '/'), File.ReadAllText));

    private static SortedDictionary<string, string> Mods(SortedDictionary<string, string> files) => new(files.Where(f => f.Key.StartsWith("~mods/", StringComparison.Ordinal)).ToDictionary());

    private static void AssertNothingLost(SortedDictionary<string, string> before, SortedDictionary<string, string> after)
    {
        var left = after.Values.ToList();
        Assert.All(before.Values, content => Assert.True(left.Remove(content), $"\"{content}\" sumiu."));
    }
}

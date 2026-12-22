using System.IO.Compression;
using System.Text.Json.Nodes;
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
    private readonly string _records;
    private readonly Installer _installer;
    private readonly ModPackage _first;
    private readonly ModPackage _second;

    public InstallerTests()
    {
        _game = new GameLayout(_root.Combine("Stellar Blade"));
        _records = _root.Combine("registros");
        _installer = new Installer(_game, FileHasher.Instance, _records);
        _first = AddMod("Pasta A/Um_P", "um");
        _second = AddMod("Dois_P", "dois");
        AddMod("Fica_P", "fica");
        File.WriteAllText(Path.Combine(_game.Mods, "Pasta A", "leia-me.txt"), "do autor");
    }

    public void Dispose() => _root.Dispose();

    [Theory]
    [InlineData(DisableMethod.Move)]
    [InlineData(DisableMethod.Rename)]
    [InlineData(DisableMethod.Zip)]
    public async Task Planejar_nao_toca_em_nada(DisableMethod method)
    {
        var before = Snapshot();

        var plan = await PlanAsync(CreatePackage("v1"), method, _first, _second);

        Assert.Equal(before, Snapshot());
        Assert.Equal(10, plan.Steps.Count);
        Assert.Equal(method, plan.Method);
        Assert.Equal([_first.Id, _second.Id], plan.Disabled);
        Assert.EndsWith(".utoc", plan.Steps[^1].Source);
    }

    [Theory]
    [InlineData("")]
    [InlineData("sim")]
    [InlineData("00000000")]
    public async Task Sem_a_confirmacao_do_plano_nada_acontece(string confirmation)
    {
        var plan = await PlanAsync(CreatePackage("v1"), DisableMethod.Move, _first);
        var before = Snapshot();

        Assert.Contains("confirmação não corresponde", Assert.Throws<InstallException>(() => { _installer.Execute(plan, confirmation); }).Message);

        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public async Task Confirmacao_de_um_plano_nao_vale_para_outro()
    {
        var package = CreatePackage("v1");
        Assert.NotEqual((await PlanAsync(package, DisableMethod.Move, _first)).Code, (await PlanAsync(package, DisableMethod.Move, _first, _second)).Code);
    }

    [Fact]
    public async Task O_codigo_de_confirmacao_muda_com_o_metodo()
    {
        var package = CreatePackage("v1");
        var codes = new List<string>();
        foreach (var method in Enum.GetValues<DisableMethod>())
        {
            codes.Add((await PlanAsync(package, method, _first)).Code);
            // Mesmo quando nenhum mod sai, a confirmação é do método que estava na tela.
            codes.Add((await PlanAsync(package, method)).Code);
        }
        Assert.Equal(codes.Count, codes.Distinct().Count());
    }

    [Fact]
    public async Task O_pacote_entra_e_os_mods_substituidos_saem_com_outro_nome()
    {
        var before = Snapshot();
        var plan = await PlanAsync(CreatePackage("v1"), DisableMethod.Move, _first, _second);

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
        Assert.Equal(DisableMethod.Move, InstallRecord.Load(record).Method);
    }

    [Fact]
    public async Task Renomear_deixa_os_mods_onde_estao_com_disabled_no_nome()
    {
        var before = Snapshot();
        var plan = await PlanAsync(CreatePackage("v1"), DisableMethod.Rename, _first, _second);

        _installer.Execute(plan, plan.Code);

        var after = Snapshot();
        Assert.Equal("um.pak", after["~mods/Pasta A/Um_P.pak.disabled"]);
        Assert.Equal("dois.utoc", after["~mods/Dois_P.utoc.disabled"]);
        Assert.DoesNotContain(after.Keys, f => f.EndsWith(".pak", StringComparison.Ordinal) && f.Contains("/Um_P") || f == "~mods/Dois_P.pak");
        Assert.DoesNotContain(after.Keys, f => f.StartsWith("~mods_disabled/", StringComparison.Ordinal));
        Assert.Equal("v1.pak", after[$"~mods/{Package}/{Package}.pak"]);
        Assert.Equal("do autor", after["~mods/Pasta A/leia-me.txt"]);
        AssertNothingLost(before, after);
        Assert.Equal(DisableMethod.Rename, Assert.Single(_installer.Records()).Record.Method);
    }

    [Fact]
    public async Task Compactar_poe_cada_mod_num_zip_conferido_e_so_entao_tira_os_originais()
    {
        var before = Snapshot();
        var plan = await PlanAsync(CreatePackage("v1"), DisableMethod.Zip, _first, _second);

        _installer.Execute(plan, plan.Code);

        var after = Snapshot();
        // Os arquivos ficam na raiz do zip, que fica na pasta do mod e tem o nome dele.
        Assert.Equal("um.pak", after["~mods/Pasta A/Um_P.zip!Um_P.pak"]);
        Assert.Equal("um.utoc", after["~mods/Pasta A/Um_P.zip!Um_P.utoc"]);
        Assert.Equal("dois.ucas", after["~mods/Dois_P.zip!Dois_P.ucas"]);
        Assert.Equal(3, after.Keys.Count(k => k.StartsWith("~mods/Dois_P.zip!", StringComparison.Ordinal)));
        Assert.DoesNotContain(after.Keys, f => f.StartsWith("~mods/Pasta A/Um_P.", StringComparison.Ordinal) && !f.Contains(".zip!"));
        Assert.DoesNotContain("~mods/Dois_P.pak", after.Keys);
        Assert.Equal("fica.pak", after["~mods/Fica_P.pak"]);
        Assert.Equal("do autor", after["~mods/Pasta A/leia-me.txt"]);
        Assert.DoesNotContain(after.Keys, f => f.EndsWith(".sbmodkit-tmp", StringComparison.Ordinal));
        AssertNothingLost(before, after);
    }

    [Theory]
    [InlineData(DisableMethod.Move)]
    [InlineData(DisableMethod.Rename)]
    [InlineData(DisableMethod.Zip)]
    public async Task Desfazer_devolve_a_pasta_de_mods_ao_que_era(DisableMethod method)
    {
        var before = Snapshot();
        var package = CreatePackage("v1");
        var plan = await PlanAsync(package, method, _first, _second);
        var record = _installer.Execute(plan, plan.Code);
        var installed = Snapshot();

        Assert.Throws<InstallException>(() => _installer.Rollback(record, "errado"));
        Assert.Equal(installed, Snapshot());
        var undo = _installer.PlanRollback(record);
        Assert.Equal(DisableMethod.Move, undo.Method);
        Assert.Equal(package, undo.PackageFolder);
        // A cópia instalada é apagada, porque a pasta de saída guarda os mesmos arquivos.
        Assert.Equal(4, undo.Steps.Count(s => s.Kind == StepKind.Delete && GameLayout.IsIn(package, s.Target)));
        _installer.Rollback(record, undo.Code);

        // Exatamente o que era, sem um zip, um .disabled ou uma cópia do pacote em ~mods_disabled.
        Assert.Equal(before, Snapshot());
        Assert.Equal("v1.pak", File.ReadAllText(Path.Combine(package, Package + ".pak")));
        Assert.Empty(EmptyFolders());
        Assert.Contains("já foi desfeita", Assert.Throws<InstallException>(() => { _installer.PlanRollback(record); }).Message);
    }

    /// <summary>
    /// O caso do teste 5 no jogo: com o zip, desfazer deixava o pacote compactado numa pasta em ~mods, a reinstalação
    /// entrava nessa pasta, e o segundo desfazer deixava outro zip, com (2) no nome. Agora nada do pacote fica na pasta
    /// do jogo.
    /// </summary>
    [Theory]
    [InlineData(DisableMethod.Move)]
    [InlineData(DisableMethod.Rename)]
    [InlineData(DisableMethod.Zip)]
    public async Task Instalar_e_desfazer_de_novo_nao_deixa_nada_em_mods(DisableMethod method)
    {
        var before = Snapshot();
        var package = CreatePackage("v1");
        for (var round = 1; round <= 2; round++)
        {
            var plan = await PlanAsync(package, method, _first, _second);
            var record = _installer.Execute(plan, plan.Code);
            _installer.Rollback(record, _installer.PlanRollback(record).Code);

            Assert.Equal(before, Snapshot());
        }

        Assert.Equal("v1.pak", File.ReadAllText(Path.Combine(package, Package + ".pak")));
        Assert.Empty(EmptyFolders());
    }

    [Fact]
    public async Task Desfazer_tira_so_as_pastas_vazias_que_a_instalacao_criou()
    {
        var before = Folders();
        var plan = await PlanAsync(CreatePackage("v1"), DisableMethod.Move, _first, _second);
        var record = _installer.Execute(plan, plan.Code);
        Assert.Equal(new[] { "~mods/" + Package, "~mods_disabled", "~mods_disabled/Pasta A" }, Relative(InstallRecord.Load(record).CreatedFolders!));

        var undo = _installer.PlanRollback(record);
        Assert.Equal(new[] { "~mods/" + Package, "~mods_disabled", "~mods_disabled/Pasta A" }, Relative(undo.EmptyFolders));
        var removed = _installer.Rollback(record, undo.Code).RemovedFolders;

        Assert.Equal(undo.EmptyFolders, removed);
        // ~mods_disabled também: a instalação a criou para os mods que tirou, e o registro fica fora do jogo.
        Assert.Equal(before, Folders());
        Assert.Empty(EmptyFolders());
    }

    [Fact]
    public async Task Pasta_que_ja_existia_ou_que_recebeu_outro_arquivo_fica()
    {
        // Já existia, vazia, antes da instalação.
        var existing = Path.Combine(_game.Mods, Package);
        Directory.CreateDirectory(existing);
        var plan = await PlanAsync(CreatePackage("v1"), DisableMethod.Move, _first);
        var record = _installer.Execute(plan, plan.Code);
        // Foi criada pela instalação, mas o usuário pôs um arquivo nela.
        var note = Path.Combine(_game.DisabledMods, "Pasta A", "nota.txt");
        File.WriteAllText(note, "do usuário");

        var undo = _installer.PlanRollback(record);
        Assert.Empty(undo.EmptyFolders);
        Assert.Empty(_installer.Rollback(record, undo.Code).RemovedFolders);

        Assert.True(Directory.Exists(existing));
        Assert.Equal("do usuário", File.ReadAllText(note));
    }

    [Fact]
    public async Task Registro_sem_a_lista_de_pastas_nao_tira_nenhuma()
    {
        var plan = await PlanAsync(CreatePackage("v1"), DisableMethod.Move, _first);
        var record = _installer.Execute(plan, plan.Code);
        // Como as versões anteriores gravavam.
        var json = JsonNode.Parse(File.ReadAllText(record))!.AsObject();
        Assert.True(json.Remove("createdFolders"));
        File.WriteAllText(record, json.ToJsonString());

        var undo = _installer.PlanRollback(record);
        Assert.Empty(undo.EmptyFolders);
        Assert.Empty(_installer.Rollback(record, undo.Code).RemovedFolders);

        Assert.True(Directory.Exists(Path.Combine(_game.Mods, Package)));
        Assert.True(Directory.Exists(Path.Combine(_game.DisabledMods, "Pasta A")));
    }

    [Fact]
    public async Task Registro_editado_nao_consegue_tirar_pasta_fora_de_mods()
    {
        var plan = await PlanAsync(CreatePackage("v1"), DisableMethod.Move, _first);
        var record = _installer.Execute(plan, plan.Code);
        string[] outside = [_root.Combine("fora do jogo"), Path.Combine(_game.Paks, "fora de mods"), _game.Mods + " parecida"];
        foreach (var folder in outside) Directory.CreateDirectory(folder);
        (InstallRecord.Load(record) with { CreatedFolders = outside }).Save(record);

        var undo = _installer.PlanRollback(record);
        Assert.Empty(undo.EmptyFolders);
        Assert.Empty(_installer.Rollback(record, undo.Code).RemovedFolders);

        Assert.All(outside, folder => Assert.True(Directory.Exists(folder), folder));
    }

    /// <summary>
    /// O que se viu no teste 6 no jogo: a instalação levava o mod para ~mods_disabled e deixava a pasta dele vazia em
    /// ~mods, com cara de mod instalado.
    /// </summary>
    [Fact]
    public async Task Instalar_tira_a_pasta_que_o_mod_deixou_vazia_e_desfazer_a_devolve()
    {
        var alone = AddMod("Grupo/Sozinho/So_P", "so");
        var files = Snapshot();
        var folders = Folders();
        var plan = await PlanAsync(CreatePackage("v1"), DisableMethod.Move, _first, alone);
        // A Pasta A fica: o leia-me do autor está nela.
        Assert.Equal(new[] { "~mods/Grupo", "~mods/Grupo/Sozinho" }, Relative(plan.EmptyFolders));
        Assert.Contains("desfazer a instalação as cria de novo", plan.FoldersPromise);
        Assert.Equal(folders, Folders());

        var record = _installer.Execute(plan, plan.Code);

        Assert.False(Directory.Exists(Path.Combine(_game.Mods, "Grupo")));
        Assert.Equal("do autor", Snapshot()["~mods/Pasta A/leia-me.txt"]);
        Assert.Empty(EmptyFolders());
        _installer.Rollback(record, _installer.PlanRollback(record).Code);

        Assert.Equal(files, Snapshot());
        Assert.Equal(folders, Folders());
    }

    [Theory]
    [InlineData(DisableMethod.Rename)]
    [InlineData(DisableMethod.Zip)]
    public async Task A_pasta_em_que_o_mod_desativado_continua_nao_sai(DisableMethod method)
    {
        var alone = AddMod("Sozinho/So_P", "so");
        var plan = await PlanAsync(CreatePackage("v1"), method, alone);
        Assert.Empty(plan.EmptyFolders);
        Assert.Null(plan.FoldersPromise);

        _installer.Execute(plan, plan.Code);

        Assert.NotEmpty(Directory.GetFiles(alone.Folder));
    }

    [Fact]
    public async Task Instalar_so_tira_as_pastas_que_os_mods_esvaziaram()
    {
        var leaving = AddMod("Grupo/Sai/Sai_P", "sai");
        AddMod("Grupo/Fica/Outro_P", "outro");
        // Uma pasta vazia que já era do usuário não é da instalação, nem a que a contém fica vazia.
        var nested = AddMod("Com subpasta/Sai_P", "sai também");
        var own = Directory.CreateDirectory(Path.Combine(nested.Folder, "do usuário")).FullName;
        var noted = AddMod("Com nota/Sai_P", "sai depois");
        var plan = await PlanAsync(CreatePackage("v1"), DisableMethod.Move, leaving, nested, noted);
        Assert.Equal(new[] { "~mods/Com nota", "~mods/Grupo/Sai" }, Relative(plan.EmptyFolders));
        // Posto ali depois do plano.
        File.WriteAllText(Path.Combine(noted.Folder, "nota.txt"), "do usuário");

        _installer.Execute(plan, plan.Code);

        Assert.False(Directory.Exists(leaving.Folder));
        Assert.Equal("outro.pak", Snapshot()["~mods/Grupo/Fica/Outro_P.pak"]);
        Assert.True(Directory.Exists(own));
        Assert.Equal("do usuário", Snapshot()["~mods/Com nota/nota.txt"]);
    }

    [Fact]
    public async Task Um_atalho_para_outra_pasta_nao_sai_de_mods()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Criar um atalho de pasta exige permissão no Windows.");
        // Quem guarda os mods em outro disco liga a pasta deles a ~mods. Sem o atalho, desfazer criaria uma pasta comum.
        var elsewhere = Directory.CreateDirectory(_root.Combine("outro disco")).FullName;
        var link = Path.Combine(_game.Mods, "Ligada");
        Directory.CreateSymbolicLink(link, elsewhere);
        var linked = AddMod("Ligada/So_P", "so");
        var plan = await PlanAsync(CreatePackage("v1"), DisableMethod.Move, linked);
        Assert.Empty(plan.EmptyFolders);

        var record = _installer.Execute(plan, plan.Code);
        Assert.Equal(elsewhere, new DirectoryInfo(link).LinkTarget);
        _installer.Rollback(record, _installer.PlanRollback(record).Code);

        Assert.Equal("so.pak", File.ReadAllText(Path.Combine(elsewhere, "So_P.pak")));
    }

    [Fact]
    public async Task Instalacao_que_falha_deixa_a_pasta_do_mod_onde_estava()
    {
        var alone = AddMod("Sozinho/So_P", "so");
        var folders = Folders();
        var package = CreatePackage("v1");
        var plan = await PlanAsync(package, DisableMethod.Move, alone);
        // Some depois do plano feito: o mod já foi tirado quando a cópia falha.
        File.Move(Path.Combine(package, Package + ".ucas"), Path.Combine(package, "sumiu"));

        Assert.Contains("falhou e foi desfeita", Assert.Throws<InstallException>(() => { _installer.Execute(plan, plan.Code); }).Message);

        Assert.Equal(folders, Folders());
    }

    /// <summary>
    /// No Linux e no WSL, um arquivo que não podia sair do lugar, como com o jogo aberto, ficava também no destino: um mod
    /// ligado ganhava uma cópia em ~mods_disabled.
    /// </summary>
    [Fact]
    public async Task Arquivo_que_nao_sai_do_lugar_nao_fica_nos_dois()
    {
        Assert.SkipWhen(Environment.IsPrivilegedProcess, "Com privilégio de administrador, a pasta protegida não impede nada.");
        var stuck = AddMod("Sozinho/So_P", "so");
        var (files, folders) = (Snapshot(), Folders());
        var plan = await PlanAsync(CreatePackage("v1"), DisableMethod.Move, _second, stuck);

        WhileStuck(stuck.Folder, "So_P.pak", () =>
            Assert.Contains("falhou e foi desfeita", Assert.Throws<InstallException>(() => { _installer.Execute(plan, plan.Code); }).Message));

        Assert.Equal(files, Snapshot());
        Assert.Equal(folders, Folders());
    }

    [Fact]
    public async Task Desfazer_que_falha_nao_deixa_vazia_a_pasta_do_mod_que_ia_voltar()
    {
        Assert.SkipWhen(Environment.IsPrivilegedProcess, "Com privilégio de administrador, a pasta protegida não impede nada.");
        var alone = AddMod("Sozinho/So_P", "so");
        var plan = await PlanAsync(CreatePackage("v1"), DisableMethod.Move, alone, _second);
        var record = _installer.Execute(plan, plan.Code);
        var (files, folders) = (Snapshot(), Folders());
        var undo = _installer.PlanRollback(record);

        // O Dois_P volta, e o So_P não sai de ~mods_disabled.
        WhileStuck(Path.Combine(_game.DisabledMods, "Sozinho"), "So_P.pak.disabled", () =>
            Assert.Contains("nada mudou", Assert.Throws<InstallException>(() => { _installer.Rollback(record, undo.Code); }).Message));

        Assert.Equal(files, Snapshot());
        Assert.Equal(folders, Folders());
    }

    [Theory]
    [InlineData(DisableMethod.Move)]
    [InlineData(DisableMethod.Rename)]
    [InlineData(DisableMethod.Zip)]
    public async Task Falha_no_meio_devolve_tudo_ao_lugar(DisableMethod method)
    {
        var before = Snapshot();
        var package = CreatePackage("v1");
        var plan = await PlanAsync(package, method, _first, _second);
        // Some depois do plano feito: os mods já foram tirados quando a cópia falha.
        File.Move(Path.Combine(package, Package + ".ucas"), Path.Combine(package, "sumiu"));

        Assert.Contains("falhou e foi desfeita", Assert.Throws<InstallException>(() => { _installer.Execute(plan, plan.Code); }).Message);

        // O que já tinha sido copiado é apagado: o pacote continua inteiro na pasta de saída.
        Assert.Equal(before, Snapshot());
        Assert.NotNull(Assert.Single(_installer.Records()).Record.UndoneAt);
        Assert.Empty(EmptyFolders());
    }

    [Theory]
    [InlineData(DisableMethod.Move)]
    [InlineData(DisableMethod.Rename)]
    [InlineData(DisableMethod.Zip)]
    public async Task Instalacao_interrompida_pode_ser_desfeita(DisableMethod method)
    {
        var before = Snapshot();
        var plan = await PlanAsync(CreatePackage("v1"), method, _first);
        var record = _installer.Execute(plan, plan.Code);
        // Como se a energia tivesse caído antes de copiar o último arquivo e de fechar o registro.
        (InstallRecord.Load(record) with { FinishedAt = null }).Save(record);
        File.Move(Path.Combine(_game.Mods, Package, Package + ".utoc"), _root.Combine("nunca-copiado"));

        Assert.Equal(record, _installer.FindRecord(Package));
        _installer.Rollback(record, _installer.PlanRollback(record).Code);

        Assert.Equal(before, Mods(Snapshot()));
        Assert.Empty(EmptyFolders());
    }

    [Theory]
    [InlineData(DisableMethod.Move)]
    [InlineData(DisableMethod.Rename)]
    [InlineData(DisableMethod.Zip)]
    public async Task Desfazer_a_reinstalacao_devolve_a_versao_anterior_do_pacote(DisableMethod method)
    {
        var before = Snapshot();
        var plan = await PlanAsync(CreatePackage("v1"), method, _first);
        var first = _installer.Execute(plan, plan.Code);
        var installed = Snapshot();
        plan = await PlanAsync(CreatePackage("v2"), method);
        var second = _installer.Execute(plan, plan.Code);

        _installer.Rollback(second, _installer.PlanRollback(second).Code);
        Assert.Equal(Mods(installed), Mods(Snapshot()));
        _installer.Rollback(first, _installer.PlanRollback(first).Code);

        // As duas versões saíram apagadas: a pasta de saída de cada uma guarda os mesmos arquivos.
        Assert.Equal(before, Snapshot());
        Assert.Empty(EmptyFolders());
    }

    [Fact]
    public async Task Pelo_nome_do_pacote_vale_a_instalacao_mais_recente_que_nao_foi_desfeita()
    {
        var records = new List<string>();
        foreach (var version in new[] { "v1", "v2" })
        {
            var plan = await PlanAsync(CreatePackage(version), DisableMethod.Move);
            records.Add(_installer.Execute(plan, plan.Code));
        }

        Assert.Equal(records[1], _installer.FindRecord(Package));
        Assert.Equal(records[1], _installer.FindRecord(Package.ToLowerInvariant()));
        _installer.Rollback(records[1], _installer.PlanRollback(records[1]).Code);
        Assert.Equal(records[0], _installer.FindRecord(Package));
        _installer.Rollback(records[0], _installer.PlanRollback(records[0]).Code);

        Assert.Contains($"Não há instalação de {Package}", Assert.Throws<InstallException>(() => _installer.FindRecord(Package)).Message);
        Assert.Contains("Não há instalação de Outro_P", Assert.Throws<InstallException>(() => _installer.FindRecord("Outro_P")).Message);
        // O caminho de um registro continua valendo, mesmo o de uma instalação já desfeita: quem recusa é o plano.
        Assert.Equal(records[0], _installer.FindRecord(records[0]));
    }

    [Fact]
    public async Task Caminho_copiado_em_mais_de_uma_linha_e_recusado_com_a_explicacao()
    {
        var plan = await PlanAsync(CreatePackage("v1"), DisableMethod.Move, _first);
        var record = _installer.Execute(plan, plan.Code);
        // Como o terminal mostra um caminho longo: quebrado num espaço, com o espaço no fim da linha.
        var space = record.LastIndexOf(' ');
        var pasted = record[..(space + 1)] + "\n" + record[(space + 1)..];
        var installed = Snapshot();

        Assert.Contains("quebra de linha", Assert.Throws<InstallException>(() => _installer.FindRecord(pasted)).Message);
        Assert.Equal(installed, Snapshot());
    }

    [Theory]
    [InlineData("00_Merged_P", "sbmod rollback 00_Merged_P")]
    [InlineData("Modified-Execution.Damage_edited_P", "sbmod rollback Modified-Execution.Damage_edited_P")]
    [InlineData("Meu pacote_P", "sbmod rollback \"Meu pacote_P\"")]
    public void O_comando_de_desfazer_usa_o_nome_do_pacote(string package, string command) => Assert.Equal(command, Installer.RollbackCommand(package));

    [Theory]
    [InlineData(DisableMethod.Move)]
    [InlineData(DisableMethod.Rename)]
    [InlineData(DisableMethod.Zip)]
    public async Task Versao_anterior_do_mesmo_pacote_e_apagada_e_nada_vai_para_mods_disabled(DisableMethod method)
    {
        foreach (var version in new[] { "v1", "v2", "v3" })
        {
            var plan = await PlanAsync(CreatePackage(version), method);
            // Cada versão anterior ainda está na pasta de saída dela, e o plano diz onde.
            Assert.Empty(plan.UniqueFiles);
            _installer.Execute(plan, plan.Code);
        }

        // Reinstalar não é desativar: na pasta do pacote, só os 4 arquivos da versão nova, e nada em ~mods_disabled.
        var after = Snapshot();
        Assert.Equal("v3.pak", after[$"~mods/{Package}/{Package}.pak"]);
        Assert.Equal(4, after.Keys.Count(k => k.StartsWith($"~mods/{Package}/", StringComparison.Ordinal)));
        Assert.Empty(FilesIn(_game.DisabledMods));
    }

    [Theory]
    [InlineData(DisableMethod.Move)]
    [InlineData(DisableMethod.Zip)]
    public async Task Reinstalar_avisa_quando_a_versao_anterior_e_a_unica_e_desfazer_diz_que_ela_nao_volta(DisableMethod method)
    {
        var before = Snapshot();
        var package = CreatePackage("v1");
        var plan = await PlanAsync(package, method, _first);
        var first = _installer.Execute(plan, plan.Code);
        // Gerado de novo no mesmo lugar: a versão instalada só existe em ~mods.
        CreatePackage("v2", package);

        plan = await PlanAsync(package, method);
        Assert.Equal(4, plan.UniqueFiles.Count);
        Assert.Contains("não existe em nenhum outro lugar", plan.PreviousPromise);
        var second = _installer.Execute(plan, plan.Code);
        Assert.Equal("v2.pak", Snapshot()[$"~mods/{Package}/{Package}.pak"]);
        Assert.DoesNotContain(FilesIn(_game.DisabledMods), f => f.Contains(Package, StringComparison.Ordinal));

        var undo = _installer.PlanRollback(second);
        // Só os arquivos de jogo contam: o manifesto não faz falta ao jogo.
        Assert.Equal(3, undo.MissingFiles.Count);
        _installer.Rollback(second, undo.Code);
        Assert.DoesNotContain(Snapshot().Keys, k => k.StartsWith($"~mods/{Package}/", StringComparison.Ordinal));
        // A primeira instalação ainda devolve os mods que tirou.
        _installer.Rollback(first, _installer.PlanRollback(first).Code);

        Assert.Equal(before, Snapshot());
        Assert.Empty(EmptyFolders());
    }

    [Theory]
    [InlineData(DisableMethod.Move)]
    [InlineData(DisableMethod.Zip)]
    public async Task Reinstalar_pode_mandar_a_versao_anterior_para_uma_pasta_e_desfazer_a_traz_de_volta(DisableMethod method)
    {
        var package = CreatePackage("v1");
        var plan = await PlanAsync(package, method, _first);
        _installer.Execute(plan, plan.Code);
        var installed = Snapshot();
        CreatePackage("v2", package);
        var backups = _root.Combine("cópias");

        plan = await PlanAsync(package, method, backups);
        Assert.Empty(plan.UniqueFiles);
        Assert.Equal(Path.Combine(backups, Package), plan.BackupDirectory);
        var second = _installer.Execute(plan, plan.Code);
        Assert.Equal("v1.pak", File.ReadAllText(Path.Combine(backups, Package, Package + ".pak")));
        Assert.DoesNotContain(FilesIn(_game.DisabledMods), f => f.Contains(Package, StringComparison.Ordinal));

        var undo = _installer.PlanRollback(second);
        Assert.Empty(undo.MissingFiles);
        _installer.Rollback(second, undo.Code);

        // A versão anterior voltou, e a cópia dela continua na pasta escolhida.
        Assert.Equal(Mods(installed), Mods(Snapshot()));
        Assert.Equal(4, Directory.GetFiles(Path.Combine(backups, Package)).Length);
    }

    [Fact]
    public async Task Reinstalacao_que_falha_devolve_a_versao_anterior_e_nao_deixa_copia()
    {
        var package = CreatePackage("v1");
        var plan = await PlanAsync(package, DisableMethod.Move, _first);
        _installer.Execute(plan, plan.Code);
        var installed = Snapshot();
        CreatePackage("v2", package);
        var backups = _root.Combine("cópias");
        plan = await PlanAsync(package, DisableMethod.Move, backups);
        // Some depois do plano: a versão anterior já foi guardada e escondida quando a cópia da nova falha.
        File.Move(Path.Combine(package, Package + ".ucas"), Path.Combine(package, "sumiu"));

        Assert.Contains("falhou e foi desfeita", Assert.Throws<InstallException>(() => { _installer.Execute(plan, plan.Code); }).Message);

        Assert.Equal(installed, Snapshot());
        Assert.False(Directory.Exists(Path.Combine(backups, Package)));
    }

    [Fact]
    public async Task Reinstalacao_interrompida_devolve_a_versao_anterior_que_estava_escondida()
    {
        var package = CreatePackage("v1");
        var plan = await PlanAsync(package, DisableMethod.Move);
        _installer.Execute(plan, plan.Code);
        var installed = Snapshot();
        CreatePackage("v2", package);
        plan = await PlanAsync(package, DisableMethod.Move);
        var second = _installer.Execute(plan, plan.Code);
        // Como se a energia tivesse caído depois de esconder a versão anterior e antes de apagá-la.
        foreach (var hidden in InstallRecord.Load(second).Steps.Where(s => s.Kind == StepKind.Delete))
        {
            File.WriteAllText(Installer.HiddenPath(hidden.Source, hidden.Sha256), installed[Path.GetRelativePath(_game.Paks, hidden.Source).Replace('\\', '/')]);
        }
        (InstallRecord.Load(second) with { FinishedAt = null }).Save(second);

        var undo = _installer.PlanRollback(second);
        Assert.Empty(undo.MissingFiles);
        _installer.Rollback(second, undo.Code);

        Assert.Equal(Mods(installed), Mods(Snapshot()));
    }

    [Fact]
    public async Task Reinstalacao_interrompida_antes_de_esconder_a_versao_anterior_inteira_a_devolve()
    {
        var package = CreatePackage("v1");
        var plan = await PlanAsync(package, DisableMethod.Move);
        _installer.Execute(plan, plan.Code);
        var installed = Snapshot();
        var previous = Directory.GetFiles(Path.Combine(_game.Mods, Package)).ToDictionary(f => f, File.ReadAllBytes);
        CreatePackage("v2", package);
        plan = await PlanAsync(package, DisableMethod.Move);
        var second = _installer.Execute(plan, plan.Code);
        // Como se a energia tivesse caído logo depois de esconder o .pak da versão anterior: o resto dela ainda estava no
        // lugar, e nada da versão nova tinha sido copiado.
        foreach (var step in InstallRecord.Load(second).Steps.Where(s => s.Kind == StepKind.Delete))
        {
            var pak = step.Source.EndsWith(".pak", StringComparison.Ordinal);
            File.WriteAllBytes(pak ? Installer.HiddenPath(step.Source, step.Sha256) : step.Source, previous[step.Source]);
            if (pak) File.Delete(step.Source);
        }
        (InstallRecord.Load(second) with { FinishedAt = null }).Save(second);

        var undo = _installer.PlanRollback(second);
        Assert.Empty(undo.MissingFiles);
        _installer.Rollback(second, undo.Code);

        Assert.Equal(Mods(installed), Mods(Snapshot()));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Desfazer_a_reinstalacao_deixa_no_lugar_o_pak_igual_e_devolve_o_resto(bool backupOnReinstall)
    {
        var package = CreatePackage("v1", samePak: true);
        var plan = await PlanAsync(package, DisableMethod.Move, _first);
        _installer.Execute(plan, plan.Code);
        var installed = Snapshot();
        // Com a cópia, a versão nova é gerada no mesmo lugar, como na pasta de saída; sem ela, a anterior fica na pasta dela.
        plan = backupOnReinstall
            ? await PlanAsync(CreatePackage("v2", package, samePak: true), DisableMethod.Move, _root.Combine("cópias"))
            : await PlanAsync(CreatePackage("v2", samePak: true), DisableMethod.Move);
        var second = _installer.Execute(plan, plan.Code);
        var undoBackups = _root.Combine("cópias do desfazer");

        var undo = _installer.PlanRollback(second, backupFolder: undoBackups);
        Assert.Empty(undo.MissingFiles);
        Assert.DoesNotContain(undo.Steps, s => s.Kind == StepKind.Delete && s.Source.EndsWith(".pak", StringComparison.Ordinal));
        _installer.Rollback(second, undo.Code, backupFolder: undoBackups);

        Assert.Equal(Mods(installed), Mods(Snapshot()));
        // A cópia da versão desfeita leva o pacote inteiro, com o .pak que ficou no jogo.
        Assert.Equal(4, Directory.GetFiles(Path.Combine(undoBackups, Package)).Length);
    }

    [Fact]
    public async Task Desfazer_a_reinstalacao_sem_copia_da_versao_anterior_tira_o_pacote_inteiro()
    {
        var before = Snapshot();
        var package = CreatePackage("v1", samePak: true);
        var plan = await PlanAsync(package, DisableMethod.Move, _first);
        var first = _installer.Execute(plan, plan.Code);
        // Gerado de novo no mesmo lugar e reinstalado sem cópia: da versão anterior, só o .pak tem outro igual.
        CreatePackage("v2", package, samePak: true);
        plan = await PlanAsync(package, DisableMethod.Move);
        var second = _installer.Execute(plan, plan.Code);

        var undo = _installer.PlanRollback(second);
        Assert.Equal(2, undo.MissingFiles.Count);
        _installer.Rollback(second, undo.Code);

        // Nem o .pak, igual ao de antes, fica: um pacote pela metade não volta para o jogo.
        Assert.DoesNotContain(Snapshot().Keys, k => k.StartsWith($"~mods/{Package}/", StringComparison.Ordinal));
        _installer.Rollback(first, _installer.PlanRollback(first).Code);
        Assert.Equal(before, Snapshot());
        Assert.Empty(EmptyFolders());
    }

    [Theory]
    [InlineData(DisableMethod.Move)]
    [InlineData(DisableMethod.Rename)]
    [InlineData(DisableMethod.Zip)]
    public async Task A_versao_instalada_do_proprio_pacote_nunca_e_desativada(DisableMethod method)
    {
        var package = CreatePackage("v1");
        var plan = await PlanAsync(package, method);
        _installer.Execute(plan, plan.Code);
        CreatePackage("v2", package);
        // Para o inventário ela é um mod como os outros, e pode chegar aqui como um mod a tirar: pedida com --disable, ou
        // porque o pacote novo é uma edição dela.
        var folder = Path.Combine(_game.Mods, Package);
        var installed = _first with { Id = $"{Package}/{Package}", Name = Package, Folder = folder, Files = [.. new[] { "pak", "ucas", "utoc" }.Select(e => Path.Combine(folder, $"{Package}.{e}"))] };

        plan = await PlanAsync(package, method, installed, _first);
        Assert.Equal([_first.Id], plan.Disabled);
        _installer.Execute(plan, plan.Code);

        // Reinstalar não é desativar: ela é apagada, e o outro mod, sim, é desativado.
        Assert.Equal(4, Snapshot().Keys.Count(k => k.Contains(Package, StringComparison.Ordinal)));
        Assert.Equal("v2.pak", Snapshot()[$"~mods/{Package}/{Package}.pak"]);
        Assert.DoesNotContain($"~mods/{_first.Id}.pak", Snapshot().Keys);
    }

    [Fact]
    public async Task O_que_o_usuario_pos_na_pasta_do_pacote_fica_onde_esta_na_reinstalacao()
    {
        var package = CreatePackage("v1");
        var plan = await PlanAsync(package, DisableMethod.Move);
        _installer.Execute(plan, plan.Code);
        AddMod($"{Package}/De_outra_pessoa_P", "outro");
        AddMod($"{Package}/Mais fundo/{Package}", "fundo");
        var before = Snapshot().Where(f => f.Value.StartsWith("outro", StringComparison.Ordinal) || f.Value.StartsWith("fundo", StringComparison.Ordinal)).ToDictionary();
        Assert.Equal(6, before.Count);
        CreatePackage("v2", package);

        plan = await PlanAsync(package, DisableMethod.Move);
        Assert.Equal(4, plan.Steps.Count(s => s.Kind == StepKind.Delete));
        var second = _installer.Execute(plan, plan.Code);
        Assert.All(before, f => Assert.Equal(f.Value, Snapshot().GetValueOrDefault(f.Key)));
        _installer.Rollback(second, _installer.PlanRollback(second).Code);

        Assert.All(before, f => Assert.Equal(f.Value, Snapshot().GetValueOrDefault(f.Key)));
    }

    /// <summary>
    /// O caso do teste 5 no jogo: o pacote gerado de novo com as mesmas escolhas só muda no manifesto, e desfazer a
    /// reinstalação tirava o pacote inteiro do jogo.
    /// </summary>
    [Fact]
    public async Task Desfazer_a_reinstalacao_de_uma_versao_igual_deixa_o_pacote_no_jogo()
    {
        var before = Snapshot();
        var package = CreatePackage("v1");
        var plan = await PlanAsync(package, DisableMethod.Move, _first);
        Assert.False(plan.IsSameVersion);
        var first = _installer.Execute(plan, plan.Code);
        CreatePackage("v1", package);

        plan = await PlanAsync(package, DisableMethod.Move);
        Assert.True(plan.IsSameVersion);
        // O jogo não lê o manifesto, e os arquivos de jogo são os da versão nova: nada se perde.
        Assert.Empty(plan.UniqueFiles);
        var second = _installer.Execute(plan, plan.Code);
        var installed = Snapshot();
        var undo = _installer.PlanRollback(second);
        Assert.True(undo.IsSameVersion);
        Assert.Empty(undo.MissingFiles);
        Assert.Empty(undo.Steps);
        Assert.Null(undo.PackageFolder);
        _installer.Rollback(second, undo.Code);

        Assert.Equal(installed, Snapshot());
        Assert.NotNull(InstallRecord.Load(second).UndoneAt);
        // Com a reinstalação desfeita, vale a primeira instalação, que ainda devolve os mods que tirou.
        Assert.Equal(first, _installer.FindRecord(Package));
        _installer.Rollback(first, _installer.PlanRollback(first).Code);
        Assert.Equal(before, Snapshot());
        Assert.Empty(EmptyFolders());
    }

    [Fact]
    public async Task A_versao_anterior_volta_mesmo_sem_o_manifesto_dela()
    {
        var package = CreatePackage("v1");
        var plan = await PlanAsync(package, DisableMethod.Move);
        _installer.Execute(plan, plan.Code);
        var installed = Mods(Snapshot());
        CreatePackage("v2", package);
        var backups = _root.Combine("cópias");
        plan = await PlanAsync(package, DisableMethod.Move, backups);
        var second = _installer.Execute(plan, plan.Code);
        File.Delete(Path.Combine(backups, Package, BuildManifest.FileName));

        var undo = _installer.PlanRollback(second);
        Assert.False(undo.IsSameVersion);
        Assert.Empty(undo.MissingFiles);
        _installer.Rollback(second, undo.Code);

        // O manifesto da versão nova não descreve a que voltou, e sai com ela.
        installed.Remove($"~mods/{Package}/{BuildManifest.FileName}");
        Assert.Equal(installed, Mods(Snapshot()));
    }

    [Fact]
    public async Task Sem_a_versao_anterior_a_pasta_do_pacote_sai_com_ele()
    {
        var package = CreatePackage("v1");
        var plan = await PlanAsync(package, DisableMethod.Move);
        _installer.Execute(plan, plan.Code);
        CreatePackage("v2", package);
        plan = await PlanAsync(package, DisableMethod.Move);
        var second = _installer.Execute(plan, plan.Code);

        var undo = _installer.PlanRollback(second);
        Assert.Equal([Path.Combine(_game.Mods, Package)], undo.EmptyFolders);
        _installer.Rollback(second, undo.Code);

        Assert.False(Directory.Exists(Path.Combine(_game.Mods, Package)));
    }

    [Fact]
    public async Task Sabe_que_pasta_guarda_uma_copia_e_quando_ela_deixa_de_guardar()
    {
        var package = CreatePackage("v1");
        var plan = await PlanAsync(package, DisableMethod.Move);
        _installer.Execute(plan, plan.Code);
        CreatePackage("v2", package);
        var backups = _root.Combine("cópias");
        plan = await PlanAsync(package, DisableMethod.Move, backups);
        var second = _installer.Execute(plan, plan.Code);
        _installer.Rollback(second, _installer.PlanRollback(second, backupFolder: backups).Code, backupFolder: backups);
        var (previous, undone) = (Path.Combine(backups, Package), Path.Combine(backups, Package + " (2)"));

        // A da versão anterior, guardada na reinstalação, e a da nova, guardada ao desfazer.
        Assert.Equal(InstallRecord.Load(second).StartedAt, _installer.FindBackup(previous));
        Assert.Equal(InstallRecord.Load(second).UndoneAt, _installer.FindBackup(undone));
        Assert.Equal(InstallRecord.Load(second).UndoneAt, _installer.FindBackup(undone + Path.DirectorySeparatorChar));
        Assert.Null(_installer.FindBackup(package));
        Assert.Null(_installer.FindBackup(backups));

        // Trocada por outro pacote, a pasta já não é a cópia.
        CreatePackage("v3", previous);
        Assert.Null(_installer.FindBackup(previous));
    }

    [Fact]
    public async Task Pacote_refeito_na_pasta_de_saida_e_apagado_com_aviso_ao_desfazer()
    {
        var before = Snapshot();
        var package = CreatePackage("v1");
        var plan = await PlanAsync(package, DisableMethod.Zip, _second);
        var record = _installer.Execute(plan, plan.Code);
        // Gerado de novo com o mesmo nome: a pasta de saída já não guarda a versão instalada.
        File.WriteAllText(Path.Combine(package, Package + ".ucas"), "v2.ucas");

        var undo = _installer.PlanRollback(record);
        Assert.Null(undo.PackageFolder);
        Assert.Equal([Path.Combine(_game.Mods, Package, Package + ".ucas")], undo.UniqueFiles);
        Assert.Contains("não existe em nenhum outro lugar", undo.UndoPromise);
        Assert.Contains("não guarda mais", Assert.Throws<InstallException>(() => _installer.PlanRollback(record, deletePackage: true)).Message);
        _installer.Rollback(record, undo.Code);

        // Nada vai para ~mods_disabled, que é só para mods desativados: o plano avisou que esta versão se perde.
        Assert.Equal(before, Snapshot());
        Assert.Equal("v2.ucas", File.ReadAllText(Path.Combine(package, Package + ".ucas")));
    }

    [Fact]
    public async Task Copia_instalada_que_mudou_e_apagada_com_aviso_ao_desfazer()
    {
        var before = Snapshot();
        var plan = await PlanAsync(CreatePackage("v1"), DisableMethod.Move, _second);
        var record = _installer.Execute(plan, plan.Code);
        File.WriteAllText(Path.Combine(_game.Mods, Package, Package + ".ucas"), "mexido à mão");

        var undo = _installer.PlanRollback(record);
        Assert.Equal([Path.Combine(_game.Mods, Package, Package + ".ucas")], undo.UniqueFiles);
        _installer.Rollback(record, undo.Code);

        Assert.Equal(before, Snapshot());
        Assert.Empty(EmptyFolders());
    }

    [Fact]
    public async Task Desfazer_pode_guardar_uma_copia_da_versao_instalada_antes_de_apagar()
    {
        var before = Snapshot();
        var package = CreatePackage("v1");
        var plan = await PlanAsync(package, DisableMethod.Zip, _second);
        var record = _installer.Execute(plan, plan.Code);
        File.WriteAllText(Path.Combine(package, Package + ".ucas"), "v2.ucas");
        var backups = _root.Combine("cópias");

        var without = _installer.PlanRollback(record);
        var with = _installer.PlanRollback(record, backupFolder: backups);
        Assert.Empty(with.UniqueFiles);
        Assert.Equal(Path.Combine(backups, Package), with.BackupDirectory);
        Assert.All(with.Steps.Where(s => s.Kind == StepKind.Delete), s => Assert.True(GameLayout.IsIn(with.BackupDirectory!, s.Target), s.Target));
        // A confirmação de um não vale para o outro.
        Assert.NotEqual(without.Code, with.Code);
        _installer.Rollback(record, with.Code, backupFolder: backups);

        Assert.Equal(before, Snapshot());
        Assert.Equal("v1.ucas", File.ReadAllText(Path.Combine(backups, Package, Package + ".ucas")));
        Assert.Equal(4, Directory.GetFiles(Path.Combine(backups, Package)).Length);
    }

    [Fact]
    public async Task Copia_guardada_nao_passa_por_cima_de_outra_nem_fica_dentro_do_jogo()
    {
        var plan = await PlanAsync(CreatePackage("v1"), DisableMethod.Move, _first);
        var record = _installer.Execute(plan, plan.Code);
        var backups = _root.Combine("cópias");
        Directory.CreateDirectory(Path.Combine(backups, Package));
        File.WriteAllText(Path.Combine(backups, Package, "de antes.txt"), "do usuário");

        Assert.Equal(Path.Combine(backups, Package + " (2)"), _installer.PlanRollback(record, backupFolder: backups).BackupDirectory);
        Assert.Contains("dentro da pasta do jogo", Assert.Throws<InstallException>(() => _installer.PlanRollback(record, backupFolder: Path.Combine(_game.Paks, "cópias"))).Message);
        _installer.Rollback(record, _installer.PlanRollback(record, backupFolder: backups).Code, backupFolder: backups);

        Assert.Equal("do usuário", File.ReadAllText(Path.Combine(backups, Package, "de antes.txt")));
        Assert.Single(Directory.GetFiles(Path.Combine(backups, Package)));
        Assert.Equal(4, Directory.GetFiles(Path.Combine(backups, Package + " (2)")).Length);
    }

    [Theory]
    [InlineData(DisableMethod.Move)]
    [InlineData(DisableMethod.Rename)]
    [InlineData(DisableMethod.Zip)]
    public async Task So_mods_desativados_vao_para_mods_disabled(DisableMethod method)
    {
        var package = CreatePackage("v1");
        var plan = await PlanAsync(package, method, _first, _second);
        var record = _installer.Execute(plan, plan.Code);
        CreatePackage("v2", package);
        plan = await PlanAsync(package, method);
        var again = _installer.Execute(plan, plan.Code);

        // Nem o registro, nem a versão anterior do pacote: o registro fica fora da pasta do jogo, e reinstalar não é desativar.
        Assert.False(_game.Contains(record));
        Assert.All(FilesIn(_game.DisabledMods), f => Assert.True(GameLayout.IsDisabledName(f) && !f.Contains(Package, StringComparison.Ordinal), f));
        _installer.Rollback(again, _installer.PlanRollback(again).Code);
        _installer.Rollback(record, _installer.PlanRollback(record).Code);

        Assert.False(Directory.Exists(_game.DisabledMods));
    }

    [Fact]
    public async Task Registro_antigo_em_mods_disabled_continua_podendo_ser_desfeito()
    {
        var plan = await PlanAsync(CreatePackage("v1"), DisableMethod.Move, _first);
        var record = _installer.Execute(plan, plan.Code);
        // Onde as versões anteriores gravavam.
        var old = Path.Combine(_game.DisabledMods, Path.GetFileName(record));
        File.Move(record, old);

        Assert.Equal(old, Assert.Single(_installer.Records()).Path);
        _installer.Rollback(old, _installer.PlanRollback(old).Code);

        Assert.NotNull(InstallRecord.Load(old).UndoneAt);
    }

    [Fact]
    public async Task Registros_de_outro_jogo_nao_aparecem()
    {
        var other = new GameLayout(_root.Combine("Outro jogo"));
        Directory.CreateDirectory(other.Mods);
        var plan = await PlanAsync(CreatePackage("v1"), DisableMethod.Move, _first);
        _installer.Execute(plan, plan.Code);

        Assert.Single(_installer.Records());
        Assert.Empty(new Installer(other, FileHasher.Instance, _records).Records());
    }

    [Fact]
    public async Task Arquivo_do_pacote_trocado_depois_do_plano_nao_entra_em_mods()
    {
        var before = Snapshot();
        var package = CreatePackage("v1");
        var plan = await PlanAsync(package, DisableMethod.Move, _first);
        File.WriteAllText(Path.Combine(package, Package + ".ucas"), "trocado");

        Assert.Contains("não é o arquivo do plano", Assert.Throws<InstallException>(() => { _installer.Execute(plan, plan.Code); }).Message);

        // A cópia passa por um arquivo temporário, e nenhum fica para trás.
        Assert.Equal(before, Snapshot());
        Assert.Empty(EmptyFolders());
    }

    [Fact]
    public async Task Desfazer_pode_apagar_o_pacote_tambem_da_pasta_de_saida()
    {
        var before = Snapshot();
        var package = CreatePackage("v1");
        var plan = await PlanAsync(package, DisableMethod.Zip, _first, _second);
        var record = _installer.Execute(plan, plan.Code);

        var keep = _installer.PlanRollback(record);
        var delete = _installer.PlanRollback(record, deletePackage: true);
        Assert.Empty(keep.PackageFiles);
        Assert.Equal(4, delete.PackageFiles.Count);
        Assert.All(delete.PackageFiles, f => Assert.True(GameLayout.IsIn(package, f), f));
        // A confirmação de desfazer sem apagar o pacote não vale para apagá-lo.
        Assert.NotEqual(keep.Code, delete.Code);
        Assert.Throws<InstallException>(() => _installer.Rollback(record, keep.Code, deletePackage: true));
        var result = _installer.Rollback(record, delete.Code, deletePackage: true);

        Assert.Empty(result.UndeletedFiles);
        Assert.False(Directory.Exists(package));
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public async Task Pasta_do_pacote_com_outro_arquivo_fica_na_pasta_de_saida()
    {
        var package = CreatePackage("v1");
        var plan = await PlanAsync(package, DisableMethod.Move, _first);
        var record = _installer.Execute(plan, plan.Code);
        // O merge deixa o modelo de decisões ao lado do pacote.
        File.WriteAllText(Path.Combine(package, "res.json"), "{}");

        var result = _installer.Rollback(record, _installer.PlanRollback(record, deletePackage: true).Code, deletePackage: true);

        Assert.Empty(result.UndeletedFiles);
        Assert.Equal(["res.json"], Directory.GetFiles(package).Select(Path.GetFileName));
    }

    [Fact]
    public async Task Arquivo_do_pacote_que_nao_sai_da_pasta_de_saida_e_avisado_e_o_jogo_volta_ao_que_era()
    {
        Assert.SkipWhen(Environment.IsPrivilegedProcess, "Com privilégio de administrador, a pasta protegida não impede nada.");
        var before = Snapshot();
        var package = CreatePackage("v1");
        var plan = await PlanAsync(package, DisableMethod.Move, _first);
        var record = _installer.Execute(plan, plan.Code);
        var undo = _installer.PlanRollback(record, deletePackage: true);
        Protect(package, true);
        try
        {
            var result = _installer.Rollback(record, undo.Code, deletePackage: true);

            Assert.Equal(undo.PackageFiles.Order(StringComparer.Ordinal), result.UndeletedFiles.Order(StringComparer.Ordinal));
        }
        finally
        {
            Protect(package, false);
        }

        Assert.Equal(before, Snapshot());
        Assert.NotNull(InstallRecord.Load(record).UndoneAt);
    }

    [Fact]
    public async Task Pacote_alterado_depois_de_gerado_e_recusado()
    {
        var package = CreatePackage("v1");
        File.WriteAllText(Path.Combine(package, Package + ".ucas"), "outra coisa");

        Assert.Contains("não é o arquivo que o manifesto descreve", (await Assert.ThrowsAsync<InstallException>(() => PlanAsync(package, DisableMethod.Move))).Message);
    }

    [Theory]
    [InlineData(DisableMethod.Move)]
    [InlineData(DisableMethod.Rename)]
    [InlineData(DisableMethod.Zip)]
    public async Task Nao_desfaz_por_cima_de_um_mod_posto_de_volta(DisableMethod method)
    {
        var plan = await PlanAsync(CreatePackage("v1"), method, _second);
        var record = _installer.Execute(plan, plan.Code);
        AddMod("Dois_P", "nova versão");

        Assert.Contains("já existe outro arquivo", Assert.Throws<InstallException>(() => { _installer.PlanRollback(record); }).Message);
    }

    [Fact]
    public async Task Mod_fora_da_pasta_de_mods_nao_pode_ser_tirado()
    {
        var outside = _first with { Files = [_root.Combine("Downloads", "Um_P.pak")] };

        Assert.Contains("não está em", (await Assert.ThrowsAsync<InstallException>(() => PlanAsync(CreatePackage("v1"), DisableMethod.Move, outside))).Message);
    }

    [Fact]
    public async Task Zip_com_o_nome_ocupado_ganha_outro_nome()
    {
        File.WriteAllText(Path.Combine(_game.Mods, "Dois_P.zip"), "o zip de sempre do usuário");
        var plan = await PlanAsync(CreatePackage("v1"), DisableMethod.Zip, _second);

        _installer.Execute(plan, plan.Code);

        var after = Snapshot();
        Assert.Equal("o zip de sempre do usuário", File.ReadAllText(Path.Combine(_game.Mods, "Dois_P.zip")));
        Assert.Equal("dois.pak", after["~mods/Dois_P (2).zip!Dois_P.pak"]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Zip_que_aparece_depois_do_plano_nao_e_sobrescrito_nem_tirado(bool sameNames)
    {
        var before = Snapshot();
        var plan = await PlanAsync(CreatePackage("v1"), DisableMethod.Zip, _first, _second);
        var zip = Path.Combine(_game.Mods, "Dois_P.zip");
        // O pior caso é um zip do usuário com os mesmos nomes de arquivo, mas outro conteúdo.
        if (sameNames)
        {
            using var archive = ZipFile.Open(zip, ZipArchiveMode.Create);
            foreach (var name in (string[])["Dois_P.pak", "Dois_P.ucas", "Dois_P.utoc"])
            {
                using var writer = new StreamWriter(archive.CreateEntry(name).Open());
                writer.Write("versão do usuário");
            }
        }
        else
        {
            File.WriteAllText(zip, "do usuário");
        }
        var users = File.ReadAllBytes(zip);

        Assert.Contains("falhou e foi desfeita", Assert.Throws<InstallException>(() => { _installer.Execute(plan, plan.Code); }).Message);

        Assert.Equal(users, File.ReadAllBytes(zip));
        Assert.Equal(before, Mods(Mods(Snapshot()).Where(f => !f.Key.StartsWith("~mods/Dois_P.zip", StringComparison.Ordinal))));
    }

    [Fact]
    public async Task Mod_que_mudou_depois_do_plano_nao_e_compactado()
    {
        var before = Snapshot();
        var plan = await PlanAsync(CreatePackage("v1"), DisableMethod.Zip, _second);
        File.WriteAllText(Path.Combine(_game.Mods, "Dois_P.ucas"), "trocado depois do plano");

        Assert.Contains("não confere", Assert.Throws<InstallException>(() => { _installer.Execute(plan, plan.Code); }).Message);

        var after = Mods(Snapshot());
        Assert.Equal("trocado depois do plano", after["~mods/Dois_P.ucas"]);
        Assert.Equal(before.Keys, after.Keys);
    }

    [Fact]
    public async Task Original_que_nao_sai_desfaz_o_zip_e_devolve_o_que_ja_tinha_saido()
    {
        Assert.SkipWhen(Environment.IsPrivilegedProcess, "Com privilégio de administrador, a pasta protegida não impede nada.");
        // O .pak sai primeiro; o .ucas, numa pasta protegida, não consegue sair.
        var stem = Path.Combine(_game.Mods, "Tres");
        Directory.CreateDirectory(Path.Combine(stem, "protegida"));
        File.WriteAllText(Path.Combine(stem, "Tres_P.pak"), "tres.pak");
        File.WriteAllText(Path.Combine(stem, "protegida", "Tres_P.ucas"), "tres.ucas");
        var mod = new ModPackage
        {
            Id = "Tres/Tres_P", Name = "Tres_P", Folder = stem, Kind = ModKind.Zen, Fingerprint = "tres",
            Files = [Path.Combine(stem, "Tres_P.pak"), Path.Combine(stem, "protegida", "Tres_P.ucas")],
        };
        var before = Snapshot();
        var plan = await PlanAsync(CreatePackage("v1"), DisableMethod.Zip, _second, mod);
        Protect(Path.Combine(stem, "protegida"), true);
        try
        {
            Assert.Contains("falhou e foi desfeita", Assert.Throws<InstallException>(() => { _installer.Execute(plan, plan.Code); }).Message);
        }
        finally
        {
            Protect(Path.Combine(stem, "protegida"), false);
        }

        Assert.Equal(before, Mods(Snapshot()));
    }

    [Fact]
    public async Task Desfazer_que_falha_no_meio_nao_muda_nada()
    {
        Assert.SkipWhen(Environment.IsPrivilegedProcess, "Com privilégio de administrador, a pasta protegida não impede nada.");
        var plan = await PlanAsync(CreatePackage("v1"), DisableMethod.Zip, _first, _second);
        var record = _installer.Execute(plan, plan.Code);
        var installed = Snapshot();
        var undo = _installer.PlanRollback(record);
        // A cópia do pacote é apagada; o Dois_P não consegue voltar para ~mods, que ficou protegida, e a cópia volta da
        // pasta de saída.
        Protect(_game.Mods, true);
        try
        {
            Assert.Contains("nada mudou", Assert.Throws<InstallException>(() => _installer.Rollback(record, undo.Code)).Message);
        }
        finally
        {
            Protect(_game.Mods, false);
        }

        Assert.Equal(installed, Snapshot());
        Assert.Null(InstallRecord.Load(record).UndoneAt);
    }

    [Fact]
    public async Task Registro_de_formato_1_continua_podendo_ser_desfeito()
    {
        var before = Snapshot();
        var plan = await PlanAsync(CreatePackage("v1"), DisableMethod.Move, _first, _second);
        var record = _installer.Execute(plan, plan.Code);
        // Como a versão anterior gravava: sem método e sem hash.
        var json = JsonNode.Parse(File.ReadAllText(record))!.AsObject();
        json["format"] = 1;
        json.Remove("method");
        foreach (var step in json["steps"]!.AsArray()) step!.AsObject().Remove("sha256");
        File.WriteAllText(record, json.ToJsonString());

        var old = InstallRecord.Load(record);
        Assert.Equal((1, DisableMethod.Move), (old.Format, old.Method));
        var undo = _installer.PlanRollback(record);
        // Sem o hash no registro, a comparação é pelo conteúdo: a pasta de saída ainda guarda os mesmos arquivos.
        Assert.Empty(undo.UniqueFiles);
        _installer.Rollback(record, undo.Code);

        Assert.Equal(before, Snapshot());
    }

    /// <summary>
    /// Um pacote feito de outro já instalado, como uma edição do 00_Merged_P: o antigo sai de ~mods inteiro, com o
    /// manifesto. Sozinho, o manifesto deixava o antigo na lista de instalados, e a pasta dele não saía.
    /// </summary>
    [Theory]
    [InlineData(DisableMethod.Move, "~mods_disabled/00_Merged_P/manifest.json.disabled")]
    [InlineData(DisableMethod.Rename, "~mods/00_Merged_P/manifest.json.disabled")]
    [InlineData(DisableMethod.Zip, "~mods/00_Merged_P/00_Merged_P.zip!manifest.json")]
    public async Task Pacote_desativado_pela_instalacao_sai_com_o_manifesto(DisableMethod method, string manifest)
    {
        var old = AddPackage("00_Merged_P", "antigo");
        var before = Snapshot();
        Assert.Equal(["00_Merged_P"], InstalledPackages());

        var plan = await PlanAsync(CreatePackage("v1"), method, old);
        Assert.Equal(4, plan.Steps.Count(s => s.Mod == old.Id));
        var record = _installer.Execute(plan, plan.Code);

        var after = Snapshot();
        Assert.Equal([Package], InstalledPackages());
        Assert.Equal(before["~mods/00_Merged_P/manifest.json"], after[manifest]);
        Assert.DoesNotContain("~mods/00_Merged_P/manifest.json", after.Keys);
        // Movido, o pacote deixa a pasta vazia, e ela sai.
        Assert.Equal(method != DisableMethod.Move, Directory.Exists(Path.Combine(_game.Mods, "00_Merged_P")));
        AssertNothingLost(before, after);

        _installer.Rollback(record, _installer.PlanRollback(record).Code);

        Assert.Equal(before, Snapshot());
        Assert.Equal(["00_Merged_P"], InstalledPackages());
        Assert.Empty(EmptyFolders());
    }

    [Theory]
    [InlineData(DisableMethod.Move)]
    [InlineData(DisableMethod.Rename)]
    [InlineData(DisableMethod.Zip)]
    public async Task Falha_no_meio_devolve_o_manifesto_do_pacote_que_saia(DisableMethod method)
    {
        var old = AddPackage("00_Merged_P", "antigo");
        var before = Snapshot();
        var package = CreatePackage("v1");
        var plan = await PlanAsync(package, method, old);
        // Some depois do plano feito: o pacote antigo já saiu quando a cópia falha.
        File.Move(Path.Combine(package, Package + ".ucas"), Path.Combine(package, "sumiu"));

        Assert.Contains("falhou e foi desfeita", Assert.Throws<InstallException>(() => { _installer.Execute(plan, plan.Code); }).Message);

        Assert.Equal(before, Snapshot());
        Assert.Equal(["00_Merged_P"], InstalledPackages());
        Assert.Empty(EmptyFolders());
    }

    /// <summary>O manifest.json de outro programa, ou de outro pacote, não é deste mod: fica onde está.</summary>
    [Theory]
    [InlineData(DisableMethod.Move, false)]
    [InlineData(DisableMethod.Move, true)]
    [InlineData(DisableMethod.Rename, true)]
    [InlineData(DisableMethod.Zip, true)]
    public async Task Manifesto_que_nao_e_do_mod_fica_onde_esta(DisableMethod method, bool isPackage)
    {
        var mod = AddMod("Outro_P/Outro_P", "outro");
        var file = Path.Combine(_game.Mods, "Outro_P", BuildManifest.FileName);
        if (isPackage) SaveManifest("Outro_Nome_P", [], file);
        else File.WriteAllText(file, "não é um manifesto");
        var before = Snapshot();

        var plan = await PlanAsync(CreatePackage("v1"), method, mod);
        Assert.Equal(3, plan.Steps.Count(s => s.Mod == mod.Id));
        var record = _installer.Execute(plan, plan.Code);

        Assert.Equal(before["~mods/Outro_P/manifest.json"], Snapshot()["~mods/Outro_P/manifest.json"]);
        _installer.Rollback(record, _installer.PlanRollback(record).Code);
        Assert.Equal(before, Snapshot());
    }

    /// <summary>
    /// Um manifesto que o usuário já renomeou à mão, com o pacote ligado. Renomeando, ele não ganha .disabled duas vezes;
    /// movendo, vai junto, e a pasta sai.
    /// </summary>
    [Theory]
    [InlineData(DisableMethod.Move, "~mods_disabled/00_Merged_P/manifest.json.disabled", 4)]
    [InlineData(DisableMethod.Rename, "~mods/00_Merged_P/manifest.json.disabled", 3)]
    public async Task Manifesto_ja_renomeado_a_mao_nao_ganha_disabled_duas_vezes(DisableMethod method, string manifest, int steps)
    {
        var old = AddPackage("00_Merged_P", "antigo");
        var folder = Path.Combine(_game.Mods, "00_Merged_P");
        File.Move(Path.Combine(folder, BuildManifest.FileName), Path.Combine(folder, BuildManifest.FileName + GameLayout.DisabledSuffix));
        var before = Snapshot();

        var plan = await PlanAsync(CreatePackage("v1"), method, old);
        Assert.Equal(steps, plan.Steps.Count(s => s.Mod == old.Id));
        var record = _installer.Execute(plan, plan.Code);

        var after = Snapshot();
        Assert.Equal(before["~mods/00_Merged_P/manifest.json.disabled"], after[manifest]);
        Assert.DoesNotContain(after.Keys, f => f.EndsWith(".disabled.disabled", StringComparison.Ordinal));
        Assert.Equal(method != DisableMethod.Move, Directory.Exists(folder));
        _installer.Rollback(record, _installer.PlanRollback(record).Code);
        Assert.Equal(before, Snapshot());
    }

    private Task<InstallPlan> PlanAsync(string package, DisableMethod method, params ModPackage[] disable) => PlanAsync(package, method, backup: null, disable);

    /// <param name="backup">Para onde vai a versão do pacote que já está instalada.</param>
    private Task<InstallPlan> PlanAsync(string package, DisableMethod method, string? backup, params ModPackage[] disable) =>
        _installer.PlanAsync(package, BuildManifest.Load(Path.Combine(package, BuildManifest.FileName)), disable, method, backup, TestContext.Current.CancellationToken);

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

    /// <param name="directory">Onde gerar; sem isto, numa pasta de saída só desta versão.</param>
    /// <param name="samePak">O .pak igual em toda versão, como o que o SBModKit gera.</param>
    private string CreatePackage(string content, string? directory = null, bool samePak = false)
    {
        directory ??= _root.Combine("out " + content, Package);
        Directory.CreateDirectory(directory);
        var outputs = new List<FileRecord>();
        foreach (var extension in (string[])["pak", "ucas", "utoc"])
        {
            var file = Path.Combine(directory, $"{Package}.{extension}");
            File.WriteAllText(file, samePak && extension == "pak" ? "pak" : $"{content}.{extension}");
            outputs.Add(new FileRecord(Path.GetFileName(file), new FileInfo(file).Length, FileHasher.Instance.Sha256Async(file).GetAwaiter().GetResult()));
        }
        SaveManifest(Package, outputs, Path.Combine(directory, BuildManifest.FileName));
        return directory;
    }

    private static void SaveManifest(string package, List<FileRecord> outputs, string file) => new BuildManifest
    {
        Package = package, Kind = PackageKind.Merge, CreatedAt = DateTimeOffset.UtcNow, Game = new GameBuild(new string('a', 64), DateTimeOffset.UnixEpoch), Rules = "1",
        Tools = new Dictionary<string, string>(), Inputs = [], Decisions = [], Assets = [], Outputs = outputs,
    }.Save(file);

    /// <summary>
    /// Um pacote do SBModKit já instalado, na pasta dele em ~mods. Como no inventário, o mod só tem os arquivos do trio;
    /// o manifesto fica ao lado.
    /// </summary>
    private ModPackage AddPackage(string package, string content)
    {
        var mod = AddMod($"{package}/{package}", content);
        SaveManifest(package, [.. mod.Files.Select(f => new FileRecord(Path.GetFileName(f), new FileInfo(f).Length, FileHasher.Instance.Sha256Async(f).GetAwaiter().GetResult()))], Path.Combine(mod.Folder, BuildManifest.FileName));
        return mod;
    }

    /// <summary>
    /// Os pacotes que a tela Pacotes mostra como instalados: as pastas de ~mods com um manifest.json, como em
    /// SbWorkspace.FindPackages.
    /// </summary>
    private List<string> InstalledPackages() =>
        [.. Directory.GetDirectories(_game.Mods).Where(d => File.Exists(Path.Combine(d, BuildManifest.FileName))).Select(d => Path.GetFileName(d)).Order(StringComparer.Ordinal)];

    /// <summary>
    /// Todos os arquivos debaixo de Paks, com o conteúdo; o de cada arquivo dentro de um zip aparece como
    /// <c>zip!arquivo</c>. Os registros de instalação ficam de fora.
    /// </summary>
    private SortedDictionary<string, string> Snapshot()
    {
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in Directory.GetFiles(_game.Paks, "*", SearchOption.AllDirectories).Where(f => !f.EndsWith(InstallRecord.FileSuffix, StringComparison.Ordinal)))
        {
            var name = Path.GetRelativePath(_game.Paks, file).Replace('\\', '/');
            if (!name.EndsWith(".zip", StringComparison.Ordinal) || !IsZip(file))
            {
                files[name] = File.ReadAllText(file);
                continue;
            }
            using var archive = ZipFile.OpenRead(file);
            foreach (var entry in archive.Entries)
            {
                using var reader = new StreamReader(entry.Open());
                files[$"{name}!{entry.FullName}"] = reader.ReadToEnd();
            }
        }
        return files;
    }

    private static string[] FilesIn(string folder) => Directory.Exists(folder) ? Directory.GetFiles(folder, "*", SearchOption.AllDirectories) : [];

    /// <summary>As pastas debaixo de Paks, a partir de Paks.</summary>
    private List<string> Folders() => Relative(Directory.GetDirectories(_game.Paks, "*", SearchOption.AllDirectories));

    /// <summary>As pastas vazias debaixo de Paks, a partir de Paks.</summary>
    private List<string> EmptyFolders() => Relative(Directory.GetDirectories(_game.Paks, "*", SearchOption.AllDirectories).Where(d => !Directory.EnumerateFileSystemEntries(d).Any()));

    private List<string> Relative(IEnumerable<string> folders) => [.. folders.Select(f => Path.GetRelativePath(_game.Paks, f).Replace('\\', '/')).Order(StringComparer.Ordinal)];

    private static bool IsZip(string file)
    {
        using var stream = File.OpenRead(file);
        return stream.ReadByte() == 'P' && stream.ReadByte() == 'K';
    }

    private static SortedDictionary<string, string> Mods(IEnumerable<KeyValuePair<string, string>> files) => new(files.Where(f => f.Key.StartsWith("~mods/", StringComparison.Ordinal)).ToDictionary(), StringComparer.Ordinal);

    /// <summary>
    /// Enquanto a ação roda, o arquivo não sai da pasta, como um que o jogo está lendo: no Windows, por estar aberto; no
    /// Linux, onde isso não impede nada, por a pasta estar protegida.
    /// </summary>
    private static void WhileStuck(string folder, string file, Action action)
    {
        Protect(folder, true);
        try
        {
            using var open = new FileStream(Path.Combine(folder, file), FileMode.Open, FileAccess.Read, FileShare.Read);
            action();
        }
        finally
        {
            Protect(folder, false);
        }
    }

    /// <summary>Impede que se crie ou apague qualquer coisa na pasta, no Linux e no Windows.</summary>
    private static void Protect(string folder, bool on)
    {
        foreach (var file in Directory.GetFiles(folder)) File.SetAttributes(file, on ? FileAttributes.ReadOnly : FileAttributes.Normal);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(folder, on
                ? UnixFileMode.UserRead | UnixFileMode.UserExecute
                : UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    private static void AssertNothingLost(SortedDictionary<string, string> before, SortedDictionary<string, string> after)
    {
        var left = after.Values.ToList();
        Assert.All(before.Values, content => Assert.True(left.Remove(content), $"\"{content}\" sumiu."));
    }
}

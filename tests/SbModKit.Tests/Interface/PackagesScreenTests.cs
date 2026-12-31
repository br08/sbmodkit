using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using SbModKit.App.ViewModels;
using SbModKit.App.Views;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Tests.Support;
using SbModKit.Workspace;

namespace SbModKit.Tests.Interface;

/// <summary>
/// A tela Pacotes: uma lista só, com os pacotes gerados e o que foi instalado, o escolhido ao lado, e dois cliques que abrem o mod na
/// tela Mods.
/// </summary>
public sealed class PackagesScreenTests : IDisposable
{
    private const string Merged = "00_Merged_P";

    private readonly FakeKit _kit = new();
    private ShellViewModel _shell = null!;
    private Screen? _screen;

    private Screen Screen => _screen!;

    private ModsViewModel Mods => _shell.Pages.OfType<ModsViewModel>().Single();

    private PackagesViewModel Packages => _shell.Pages.OfType<PackagesViewModel>().Single();

    public void Dispose() => _screen?.Dispose();

    [AvaloniaFact]
    [Triggers("PackagesView", "OnItemDoubleTapped")]
    public async Task Dois_cliques_num_pacote_instalado_o_escolhem_na_tela_Mods()
    {
        _kit.Mods.AddRange([Samples.Mod("Outro_P", Samples.Skills), Samples.Mod($"Meu merge/{Merged}", Samples.Skills)]);
        _kit.Packages.Add(Package(Merged, isInstalled: true));
        await OpenAsync();
        // O filtro e a busca de antes esconderiam o mod.
        Mods.Query = "Outro";
        Mods.Filter = 5;
        ShowPackages();

        Screen.Click(Card(Merged));
        Assert.IsType<PackagesViewModel>(_shell.Page);
        // Um clique sozinho, mais tarde, não pode contar como o segundo do anterior.
        await Task.Delay(700, TestContext.Current.CancellationToken);
        Screen.DoubleClick(Card(Merged));

        AssertShown($"Meu merge/{Merged}");
        Assert.Equal(("", 0), (Mods.Query, Mods.Filter));
        Assert.Empty(_shell.LooseMods);
        Assert.Null(_shell.Notice);
        Screen.Save("80-pacote-na-tela-mods");
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact]
    public async Task Um_pacote_que_nao_esta_no_jogo_abre_como_um_arquivo()
    {
        _kit.Mods.Add(Samples.Mod("Outro_P", Samples.Skills));
        _kit.Packages.Add(Package(Merged, isInstalled: false));
        _kit.Loose = Samples.Mod(Merged, Samples.Skills) with { Enabled = false, EnabledSource = ModPackage.NotInstalled };
        await OpenAsync();
        ShowPackages();

        Screen.DoubleClick(Card(Merged));

        AssertShown(Merged);
        Assert.Equal(Merged, Assert.Single(_shell.LooseMods).Id);
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact]
    public async Task Um_pacote_desligado_abre_onde_esta_e_nao_como_um_arquivo()
    {
        var off = Samples.Mod($"Meu merge/{Merged}", Samples.Skills) with { Enabled = false, EnabledSource = ModPackage.InDisabledFolder };
        _kit.Mods.AddRange([Samples.Mod("Outro_P", Samples.Skills), off]);
        _kit.Packages.Add(Package(Merged, isInstalled: false));
        _kit.Loose = Samples.Mod(Merged, Samples.Skills) with { Enabled = false, EnabledSource = ModPackage.NotInstalled, Fingerprint = off.Fingerprint };
        await OpenAsync();
        ShowPackages();

        Screen.DoubleClick(Card(Merged));

        AssertShown(off.Id);
        Assert.Empty(_shell.LooseMods);
    }

    [AvaloniaFact]
    public async Task Um_pacote_que_nao_abre_deixa_a_tela_como_esta_e_diz_por_que()
    {
        _kit.Packages.Add(Package(Merged, isInstalled: false));
        await OpenAsync();
        ShowPackages();

        Screen.DoubleClick(Card(Merged));

        Assert.IsType<PackagesViewModel>(_shell.Page);
        Assert.Equal(new Notice($"Não achei nenhum mod em \"/saida/{Merged}\".", IsError: true), _shell.Notice);
    }

    [AvaloniaFact]
    public async Task Dois_cliques_num_botao_nao_saem_da_tela()
    {
        _kit.Mods.Add(Samples.Mod(Merged, Samples.Skills));
        _kit.Packages.Add(Package(Merged, isInstalled: true));
        await OpenAsync();
        ShowPackages();

        Screen.DoubleClick(Screen.All<Button>(b => b.DataContext is PackageItem && b.Content is "Abrir a pasta").Single());
        Assert.IsType<PackagesViewModel>(_shell.Page);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Dois_cliques_numa_instalacao_abrem_o_que_foi_instalado(bool isWhereItWasPut)
    {
        var dress = Samples.Mod("Traje de Noite/Traje_P", Samples.Skills);
        var installed = isWhereItWasPut ? dress : dress with { Id = "Outra pasta/Traje_P", Files = [], Enabled = false, EnabledSource = ModPackage.InDisabledFolder };
        _kit.Mods.AddRange([Samples.Mod("Outro_P", Samples.Skills), installed]);
        _kit.Installations.Add(("/r/1", Record("Traje de Noite", dress) with { Archive = "/baixados/Traje de Noite.zip" }));
        await OpenAsync();
        ShowPackages();

        Screen.DoubleClick(Card("Traje de Noite"));

        AssertShown(installed.Id);
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact]
    public async Task Uma_instalacao_cujo_mod_nao_esta_mais_no_jogo_diz_isso()
    {
        _kit.Mods.Add(Samples.Mod("Outro_P", Samples.Skills));
        _kit.Installations.Add(("/r/1", Record("Traje de Noite", Samples.Mod("Traje_P")) with { Archive = "/baixados/Traje de Noite.zip" }));
        await OpenAsync();
        ShowPackages();

        Screen.DoubleClick(Card("Traje de Noite"));

        Assert.IsType<PackagesViewModel>(_shell.Page);
        Assert.Equal(new Notice("Não achei no jogo nenhum mod desta instalação de Traje de Noite.", IsError: false), _shell.Notice);
    }

    [AvaloniaFact]
    public async Task Cada_pacote_e_cada_download_tem_um_cartao_so_com_o_que_da_para_fazer_nele()
    {
        var dress = Samples.Mod("Traje de Noite/Traje_P", Samples.Skills);
        _kit.Mods.AddRange(
        [
            Samples.Mod($"Meu merge/{Merged}", Samples.Skills), dress,
            Samples.Mod("C_edited_P/C_edited_P", Samples.Skills) with { Enabled = false, EnabledSource = ModPackage.InDisabledFolder },
        ]);
        _kit.Packages.AddRange([Package("Novo_P", isInstalled: false), Package(Merged, isInstalled: true), Package("Copiado_P", isInstalled: true)]);
        _kit.Installations.AddRange(
        [
            ("/r/junto", Record(Merged, Samples.Mod(Merged)) with { StartedAt = Day(20), Disabled = ["B_P", "A_P"] }),
            ("/r/traje", Record("Traje de Noite", dress) with { StartedAt = Day(22), Archive = "/baixados/Traje de Noite.zip", Disabled = ["D_P"] }),
            // Do pacote, só sobrou o registro.
            ("/r/desligado", Record("C_edited_P", Samples.Mod("C_edited_P")) with { StartedAt = Day(21), Disabled = ["C_P"] }),
            ("/r/sumiu", Record("Sumiu_P", Samples.Mod("Sumiu_P")) with { StartedAt = Day(19) }),
        ]);
        await OpenAsync();
        ShowPackages();
        Screen.Save("81-pacotes-lista-unica");

        // Primeiro o que mudou por último.
        Assert.Equal(
        [
            ("Traje de Noite", "Instalado", "Mod baixado: Traje_P", $"instalado em {Text(Day(22))} · tirou D_P"),
            ("C_edited_P", "Desligado", null, $"instalado em {Text(Day(21))} · tirou C_P"),
            (Merged, "Instalado", "Junção de A_P, B_P", $"feito em {Text(Created)} · instalado em {Text(Day(20))}, no lugar dos mods originais"),
            ("Sumiu_P", "Não está mais no jogo", null, $"instalado em {Text(Day(19))}"),
            ("Novo_P", "Não instalado", "Junção de A_P, B_P", $"feito em {Text(Created)}"),
            ("Copiado_P", "Instalado", "Junção de A_P, B_P", $"feito em {Text(Created)} · sem registro da instalação"),
        ], Packages.Packages.Select(p => (p.Name, p.State, p.Contents, p.Dates)));
        // Nem um download nem o que só tem o registro têm números. Do segundo também não se sabe de que mods era feito.
        Assert.Equal(["Desfazer…"], ButtonsOf("Traje de Noite"));
        Assert.Equal((0, "O que veio nele"), (Rows<PackageFigure>().Count(), Titles().First()));
        Assert.Equal(["Desfazer…"], ButtonsOf("C_edited_P"));
        Assert.Equal((0, 0), (Rows<PackageFigure>().Count(), Rows<MergedMod>().Count()));
        Assert.DoesNotContain(Titles(), t => t is "Junção de" or "Versão editada de" or "O que veio nele");
        Assert.Equal(["Abrir a pasta", "Desfazer…"], ButtonsOf(Merged));
        Assert.Equal(["Abrir a pasta", "Instalar…"], ButtonsOf("Novo_P"));
        Assert.Equal(["Abrir a pasta"], ButtonsOf("Copiado_P"));
        Assert.Empty(Screen.All<TextBlock>(t => t.Text == "Instalações"));
        // O mesmo, como sai na lista: o nome, o que ele é e a situação.
        Assert.Equal(
        [
            $"Traje de Noite | Mod baixado · {Text(Day(22))} | Instalado", $"C_edited_P | Só o registro · {Text(Day(21))} | Desligado", $"{Merged} | Junção de 2 mods · {Text(Day(20))} | Instalado",
            $"Sumiu_P | Só o registro · {Text(Day(19))} | Não está mais no jogo", $"Novo_P | Junção de 2 mods · {Text(Created)} | Não instalado", $"Copiado_P | Junção de 2 mods · {Text(Created)} | Instalado",
        ], Screen.All<ListBoxItem>(i => i.DataContext is PackageItem).Select(i => string.Join(" | ", TextsIn(i))));
        foreach (var title in new[] { "Pacotes e instalações", "o mais recente primeiro" }) Screen.Find<TextBlock>(t => t.Text == title);

        Screen.Click(Card(Merged));
        Screen.Click(Screen.All<Button>(b => b.Content is "Desfazer…" && b.DataContext is PackageItem { Name: Merged }).Single());
        await Screen.HoldAsync("Segure para desfazer");
        Assert.Equal(["/r/junto"], _kit.RolledBack);
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact]
    [Triggers("PackagesView", "UndoCommand")]
    public async Task Um_pacote_instalado_mais_de_uma_vez_tem_um_cartao_e_cada_instalacao_pode_ser_desfeita()
    {
        _kit.Mods.Add(Samples.Mod(Merged, Samples.Skills));
        _kit.Packages.Add(Package(Merged, isInstalled: true));
        _kit.Installations.AddRange(
        [
            ("/r/1", Record(Merged, Samples.Mod(Merged)) with { StartedAt = Day(18), Disabled = ["A_P", "B_P"] }),
            ("/r/2", Record(Merged, Samples.Mod(Merged)) with { StartedAt = Day(20) }),
        ]);
        await OpenAsync();
        ShowPackages();
        Screen.Save("82-pacote-instalado-duas-vezes");

        var package = Assert.Single(Packages.Packages);
        Assert.EndsWith($" · instalado em {Text(Day(20))}", package.Dates);
        Assert.Equal([$"Antes, instalado em {Text(Day(18))} · tirou A_P, B_P | Desfazer…"], Rows<InstallationItem>());
        Screen.Find<TextBlock>(t => t.Text == "Instalações anteriores");
        Assert.Equal(["Abrir a pasta", "Desfazer…"], ButtonsOf(Merged));

        Screen.Click(Screen.All<Button>(b => b.Content is "Desfazer…" && b.DataContext is InstallationItem).Single());
        await Screen.HoldAsync("Segure para desfazer");
        Assert.Equal(["/r/1"], _kit.RolledBack);
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaTheory]
    [InlineData(", no lugar de outra versão", "Traje antigo/Traje_P")]
    [InlineData(", no lugar de outra versão · tirou D_P", "Traje antigo/Traje_P", "D_P")]
    [InlineData(" · tirou D_P", "D_P")]
    [InlineData("")]
    public async Task Outra_versao_do_mesmo_mod_nao_aparece_como_um_mod_que_saiu(string expected, params string[] disabled)
    {
        var dress = Samples.Mod("Traje de Noite/Traje_P", Samples.Skills);
        _kit.Mods.Add(dress);
        // Os que ela tirou continuam desligados.
        _kit.Mods.AddRange(disabled.Select(id => Samples.Mod(id, Samples.Skills) with { Enabled = false, EnabledSource = ModPackage.InDisabledFolder }));
        _kit.Installations.Add(("/r/1", Record("Traje de Noite", dress) with { StartedAt = Day(1), Archive = "/baixados/Traje de Noite.zip", Disabled = disabled }));
        await OpenAsync();
        ShowPackages();

        Assert.Equal($"instalado em {Text(Day(1))}{expected}", Assert.Single(Packages.Packages).Dates);
        Screen.Find<TextBlock>(t => t.Text == $"instalado em {Text(Day(1))}{expected}");
        Assert.Equal(["Traje_P | sai do jogo", .. disabled.Select(id => id == "D_P" ? "D_P | volta ao jogo" : "Traje_P | a outra versão volta ao jogo")], Rows<UndoneMod>());
    }

    [AvaloniaFact]
    public async Task As_instalacoes_desfeitas_nao_aparecem_e_a_interrompida_diz_isso()
    {
        var undone = Record("Desfeito_P", Samples.Mod("Desfeito_P")) with { UndoneAt = DateTimeOffset.Now };
        _kit.Installations.AddRange([("/r/1", undone), ("/r/2", Record("Parou_P", Samples.Mod("Parou_P")) with { StartedAt = Day(20), FinishedAt = null })]);
        await OpenAsync();
        ShowPackages();

        var stopped = Assert.Single(Packages.Packages);
        Assert.Equal(("Parou_P", "Instalação interrompida", $"a instalação começou em {Text(Day(20))}"), (stopped.Name, stopped.State, stopped.Dates));
        Assert.Equal(["Desfazer…"], ButtonsOf("Parou_P"));
        Assert.False(Packages.IsEmpty);

        // Se só há desfeitas, a lista fica vazia e diz como enchê-la.
        _kit.Installations.RemoveAt(1);
        await Packages.ReloadCommand.ExecuteAsync(null);
        Screen.Pump();
        Assert.Empty(Packages.Packages);
        Assert.Single(Screen.All<TextBlock>(t => t.Text?.StartsWith("Nada por aqui ainda.", StringComparison.Ordinal) == true));
        Screen.AssertNoBindingErrors();
    }

    /// <summary>
    /// O recado da abertura manda refazer o pacote nesta tela, e ela só pede isso quando a cópia mais nova é de outra versão do jogo. O
    /// recado, o ponto da aba e a tela dizem o mesmo.
    /// </summary>
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Um_pacote_ja_refeito_nao_pede_atencao(bool isRebuilt)
    {
        var old = new GameBuild(new string('b', 64), new DateTimeOffset(2025, 6, 1, 0, 0, 0, TimeSpan.Zero));
        var installed = Samples.Manifest(Merged, PackageKind.Merge, old, "A_P", "B_P") with { Assets = [new ManifestAsset(Samples.Skills, AssetOrigin.Patched, ["A_P", "B_P"], 2)] };
        // Feita depois da instalada: para a versão nova do jogo ou ainda para a antiga.
        var ready = installed with { CreatedAt = Day(1), Game = isRebuilt ? Samples.Build : old, Outputs = [new FileRecord(Merged + ".utoc", 10, "outro")] };
        _kit.Mods.Add(Samples.Mod(Merged, Samples.Skills));
        _kit.Packages.AddRange([new GeneratedPackage($"/saida/{Merged}", ready, IsCurrent: isRebuilt, IsInstalled: false), new GeneratedPackage($"/jogo/~mods/{Merged}", installed, IsCurrent: false, IsInstalled: true)]);
        await OpenAsync();

        // Com as duas cópias antigas, continua a ser um pacote só.
        Assert.Equal(isRebuilt ? null : "O jogo foi atualizado, e 1 pacote foi feito para uma versão anterior. Refaça esse pacote na tela Pacotes.", _shell.Notice?.Text);
        Assert.Equal(isRebuilt ? null : "1 pacote foi feito para uma versão anterior do jogo.", Packages.Attention);

        ShowPackages();
        Assert.Equal("Instalado, e há uma versão mais nova para instalar", Assert.Single(Packages.Packages).State);
        Assert.Equal(isRebuilt ? [] : ["Feito para a versão do jogo de 01/06/2025. Refaça-o para a atual."], Screen.All<TextBlock>(t => t.DataContext is PackageItem && t.Classes.Contains("warn")).Select(t => t.Text));
        Assert.Equal(["Abrir a pasta", isRebuilt ? "Instalar…" : "Refazer"], ButtonsOf(Merged));
        Assert.EndsWith(isRebuilt ? " | Instalado | há versão mais nova" : " | Instalado | para outra versão do jogo | há versão mais nova", string.Join(" | ", TextsIn(Screen.Find<ListBoxItem>(i => i.DataContext is PackageItem))));
        Assert.Equal(["2 | mudanças numa tabela", isRebuilt ? "12/09/2025 | versão do jogo, a atual" : "01/06/2025 | versão do jogo, uma anterior"], Rows<PackageFigure>());
        Screen.AssertNoBindingErrors();
    }

    /// <summary>O pacote escolhido na lista aparece ao lado, com o que o manifesto e o registro da instalação já dizem dele.</summary>
    [AvaloniaFact]
    [Triggers("MergedModsView", "OnDoubleTapped")]
    [Triggers("PackagesView", "Classes.enters", "ShowSourceCommand")]
    public async Task O_pacote_escolhido_diz_de_que_e_feito_e_o_que_desfazer_faria()
    {
        var alone = Samples.Mod("A_P", Samples.Skills) with { Enabled = false, EnabledSource = ModPackage.InDisabledFolder, CustomName = "Combate", IsOnlyOfName = true };
        _kit.Given["A_P"] = "Combate";
        _kit.Mods.AddRange([Samples.Mod(Merged, Samples.Skills), alone]);
        var manifest = Samples.Manifest(Merged, PackageKind.Merge, Samples.Build, "A_P", "B_P") with
        {
            Assets =
            [
                new ManifestAsset(Samples.Skills, AssetOrigin.Patched, ["A_P", "B_P"], 1200), new ManifestAsset(Samples.Effects, AssetOrigin.Patched, ["A_P"], 34),
                new ManifestAsset("/Game/Art/T_Eve", AssetOrigin.Copied, ["B_P"], 1),
            ],
            Decisions = [.. Enumerable.Range(1, 3).Select(i => new Decision(Samples.Set(Samples.Skills, $"Linha{i}", "Campo", 1, 2).Path, DecisionKind.Stale, "A_P"))],
        };
        _kit.Packages.AddRange([new GeneratedPackage($"/jogo/~mods/{Merged}", manifest, IsCurrent: true, IsInstalled: true), new GeneratedPackage($"/saida/{Merged}", manifest, IsCurrent: true, IsInstalled: false)]);
        _kit.Packages.Add(Package("Novo_P", isInstalled: false));
        _kit.Installations.Add(("/r/1", Record(Merged, Samples.Mod(Merged)) with { StartedAt = Day(1), Disabled = ["A_P", "B_P"] }));
        await OpenAsync();
        ShowPackages();
        Screen.Save("83-pacote-escolhido");

        // O que mudou por último já vem escolhido, ao lado da lista.
        Screen.AssertBesideList(Packages, [.. Screen.All<Border>(b => b.DataContext is PackageFigure or MergedMod or UndoneMod)]);
        Assert.Equal((Merged, Packages.Packages[0]), (Packages.Selected?.Name, Packages.Selected));
        Assert.Equal(["1234 | mudanças em 2 tabelas", "1 | arquivo copiado inteiro de um mod", "3 | mudanças suspeitas ignoradas", "12/09/2025 | versão do jogo, a atual"], Rows<PackageFigure>());
        Assert.Equal(["Combate | A_P | desligado", "B_P | não está mais no jogo"], Rows<MergedMod>());
        Assert.Equal([$"{Merged} | sai do jogo", "Combate | volta ao jogo", "B_P | não está mais lá para voltar"], Rows<UndoneMod>());
        // Um menos no que sai, um mais no que volta, e nada no que fica como está.
        Assert.Equal(["− laranja", "+ azul", ""], Signs());
        Assert.Equal(["Junção de", "Se você desfizer a instalação"], Titles());
        Assert.Equal("O pacote continua na pasta dos pacotes, e dá para instalá-lo de novo.", UndoNote());
        // Embaixo, a situação dele e o que protege o usuário.
        Screen.Find<TextBlock>(t => t.DataContext is PackageItem && t.Text == "Instalado");
        Screen.Find<TextBlock>(t => t.Text == "Nada muda no jogo antes de você ver cada arquivo e confirmar.");

        // Numa janela estreita, o que desfazer faria passa para baixo, e o botão continua à vista.
        (Screen.Window.Width, Screen.Window.Height) = (960, 600);
        Screen.Pump();
        Screen.Save("85-pacote-escolhido-janela-estreita");
        Assert.True(TopOf<UndoneMod>() > TopOf<MergedMod>() + 60, $"{TopOf<UndoneMod>()} e {TopOf<MergedMod>()}");
        var undo = Screen.All<Button>(b => b.Content is "Desfazer…" && b.DataContext is PackageItem).Single();
        Assert.InRange(undo.TranslatePoint(new Point(undo.Bounds.Width, undo.Bounds.Height), Screen.Window)!.Value.Y, 0, 600);
        (Screen.Window.Width, Screen.Window.Height) = (1280, 820);
        Screen.Pump();
        Assert.Equal(TopOf<UndoneMod>(), TopOf<MergedMod>());

        // Um pacote que não está no jogo não tem o que desfazer, e o de cima deixa o lugar para ele.
        Screen.Click(Card("Novo_P"));
        Assert.Equal("Novo_P", Packages.Selected?.Name);
        Assert.Empty(Rows<UndoneMod>());
        Assert.Equal(["Junção de"], Titles());
        Assert.Equal(["Combate | A_P | desligado", "B_P | não está mais no jogo"], Rows<MergedMod>());
        Assert.Equal(["Abrir a pasta", "Instalar…"], ButtonsOf("Novo_P"));

        // Lida de novo, a tela continua no mesmo pacote.
        await Packages.ReloadCommand.ExecuteAsync(null);
        Screen.Pump();
        Assert.Equal("Novo_P", Packages.Selected?.Name);

        // Dois cliques num dos mods o abrem na tela Mods.
        Screen.DoubleClick(Screen.Find<TextBlock>(t => t.DataContext is MergedMod && t.Text == "Combate"));
        AssertShown("A_P");
        Screen.AssertNoBindingErrors();

        double TopOf<T>() => Screen.All<Border>(b => b.DataContext is T).Min(b => b.TranslatePoint(default, Screen.Window)!.Value.Y);

    }

    /// <summary>
    /// Um pacote muda tabelas, shows de skill ou os dois, e o manifesto guarda os dois do mesmo jeito: um show não é contado como tabela.
    /// </summary>
    [AvaloniaTheory]
    [InlineData(new[] { 5 }, new int[0], new[] { "5 | mudanças numa tabela" })]
    [InlineData(new[] { 1, 1 }, new int[0], new[] { "2 | mudanças em 2 tabelas" })]
    [InlineData(new int[0], new[] { 1 }, new[] { "1 | mudança num show de skill" })]
    [InlineData(new int[0], new[] { 3 }, new[] { "3 | mudanças num show de skill" })]
    [InlineData(new int[0], new[] { 3, 4 }, new[] { "7 | mudanças em 2 shows de skill" })]
    [InlineData(new[] { 5 }, new[] { 3, 4 }, new[] { "12 | mudanças em 1 tabela e 2 shows de skill" })]
    [InlineData(new[] { 5, 1 }, new[] { 3 }, new[] { "9 | mudanças em 2 tabelas e 1 show de skill" })]
    public async Task Os_numeros_do_pacote_distinguem_os_shows_das_tabelas(int[] tables, int[] shows, string[] expected)
    {
        var package = Package(Merged, isInstalled: false);
        _kit.Packages.Add(package with
        {
            Manifest = package.Manifest with
            {
                Assets =
                [
                    .. tables.Select((n, i) => new ManifestAsset($"{GamePath.TablesFolder}Tabela{i}", AssetOrigin.Patched, ["A_P"], n)),
                    .. shows.Select((n, i) => new ManifestAsset($"/Game/Art/Show/CH_P_EVE_01/Skill/P_Eve_Golpe{i}", AssetOrigin.Patched, ["B_P"], n)),
                    new ManifestAsset("/Game/Art/T_Eve", AssetOrigin.Copied, ["B_P"], 1),
                ],
                Decisions = [new Decision(Samples.Set(Samples.Skills, "Linha", "Campo", 1, 2).Path, DecisionKind.Stale, "A_P")],
            },
        });
        await OpenAsync();
        ShowPackages();
        Screen.Save($"90-numeros-{tables.Length}-tabelas-{shows.Length}-shows-{shows.Sum()}");

        Assert.Equal([.. expected, "1 | arquivo copiado inteiro de um mod", "1 | mudança suspeita ignorada", "12/09/2025 | versão do jogo, a atual"], Rows<PackageFigure>());
        Screen.AssertNoBindingErrors();
    }

    /// <summary>Numa versão editada, ou numa junção em que só um deles tem arquivos inteiros, todos vêm do mesmo mod.</summary>
    [AvaloniaTheory]
    [InlineData("A_P", "2 | arquivos copiados inteiros de um mod")]
    [InlineData("B_P", "2 | arquivos copiados inteiros de mods")]
    public async Task Os_arquivos_copiados_so_sao_de_varios_mods_se_vieram_de_mais_de_um(string second, string expected)
    {
        var package = Package(Merged, isInstalled: false);
        _kit.Packages.Add(package with
        {
            Manifest = package.Manifest with { Assets = [new ManifestAsset("/Game/Art/T_Eve", AssetOrigin.Copied, ["A_P"], 1), new ManifestAsset("/Game/Art/T_Adam", AssetOrigin.Copied, [second], 1)] },
        });
        await OpenAsync();
        ShowPackages();

        Assert.Equal([expected, "12/09/2025 | versão do jogo, a atual"], Rows<PackageFigure>());
    }

    /// <summary>Desfazer a instalação de um pacote reinstalado, desligado ou apagado não faz o mesmo que a de um que está no jogo.</summary>
    [AvaloniaTheory]
    [InlineData("instalado", "sai do jogo", null)]
    [InlineData("reinstalado", "volta à versão anterior", "A versão anterior só volta se ainda há uma cópia dela.")]
    [InlineData("desligado", null, "Está desligado. Para desfazer a instalação, ligue-o antes.")]
    [InlineData("apagado", null, null)]
    public async Task O_que_desfazer_faria_depende_de_como_o_pacote_esta(string state, string? package, string? note)
    {
        var mod = Samples.Mod(Merged, Samples.Skills);
        if (state != "apagado") _kit.Mods.Add(state == "desligado" ? mod with { Enabled = false, EnabledSource = ModPackage.InDisabledFolder } : mod);
        // Dos que ela tirou, um continua desligado, um foi ligado depois e outro foi apagado.
        _kit.Mods.AddRange([Samples.Mod("D_P") with { Enabled = false, EnabledSource = ModPackage.InDisabledFolder }, Samples.Mod("E_P")]);
        var record = Record(Merged, mod) with { Disabled = ["D_P", "E_P", "F_P"] };
        if (state == "reinstalado") record = record with { Steps = [new InstallStep(StepKind.Delete, Merged, mod.Files[0], "/copia"), .. record.Steps] };
        _kit.Installations.Add(("/r/1", record));
        await OpenAsync();
        ShowPackages();

        string[] others = ["D_P | volta ao jogo", "E_P | já está no jogo", "F_P | não está mais lá para voltar"];
        Assert.Equal(state == "desligado" ? [] : package is null ? others : [$"{Merged} | {package}", .. others], Rows<UndoneMod>());
        // Do que volta à versão anterior também há um mais: alguma coisa volta ao jogo.
        string[] signs = ["+ azul", "", ""];
        Assert.Equal(state == "desligado" ? [] : package is null ? signs : [package == "sai do jogo" ? "− laranja" : "+ azul", .. signs], Signs());
        Assert.Equal(["Se você desfizer a instalação"], Titles());
        Assert.Equal(note, UndoNote());
        // O botão continua lá: é a confirmação que diz o que dá para fazer, com o plano, e só ela desfaz.
        Assert.Equal(["Desfazer…"], ButtonsOf(Merged));
        Screen.Click(Screen.Button("Desfazer…"));
        await Screen.WaitAsync();
        Assert.Equal("Desfazer a instalação", _shell.Dialog?.Title);
        Assert.Empty(_kit.RolledBack);
        Screen.AssertNoBindingErrors();
    }

    /// <summary>
    /// Num download com vários mods, cada um é visto à parte. Com um deles desligado, o plano recusa desfazer a instalação, e a tela diz
    /// qual é preciso ligar antes. O instalador é o de verdade: o que a tela promete é o que o plano faz.
    /// </summary>
    [AvaloniaTheory(Timeout = 60000)]
    [InlineData("", "", new[] { "Azul_P | ligado", "Rosa_P | ligado" }, new[] { "Azul_P | sai do jogo", "Rosa_P | sai do jogo" }, null)]
    [InlineData("Rosa_P", "", new[] { "Azul_P | ligado", "Rosa_P | não está mais no jogo" }, new[] { "Azul_P | sai do jogo" }, null)]
    [InlineData("", "Rosa_P", new[] { "Azul_P | ligado", "Rosa_P | desligado" }, new string[0], "O Rosa_P está desligado. Para desfazer a instalação, ligue-o antes.")]
    [InlineData("Azul_P", "Rosa_P", new[] { "Azul_P | não está mais no jogo", "Rosa_P | desligado" }, new string[0], "O Rosa_P está desligado. Para desfazer a instalação, ligue-o antes.")]
    [InlineData("", "Azul_P Rosa_P", new[] { "Azul_P | desligado", "Rosa_P | desligado" }, new string[0], "Azul_P e Rosa_P estão desligados. Para desfazer a instalação, ligue-os antes.")]
    public async Task Desfazer_um_download_de_varios_mods_olha_um_por_um(string deleted, string off, string[] sources, string[] undone, string? note)
    {
        var none = TestContext.Current.CancellationToken;
        using var kit = new DiskKit();
        var download = kit.AddDownload("Cabelos-12-1-0-1755820800.zip", 5, [("Azul/Azul_P", "azul"), ("Rosa/Rosa_P", "rosa")]);
        await kit.InstallAsync((await kit.PlanDownloadAsync(download.File, ["Azul/Azul_P", "Rosa/Rosa_P"], [], DisableMethod.Move, none)).Plan);
        foreach (var file in Directory.GetFiles(kit.Game.Mods, "*", SearchOption.AllDirectories).Where(f => Path.GetFileNameWithoutExtension(f) == deleted)) System.IO.File.Delete(file);
        foreach (var name in off.Split(' ', StringSplitOptions.RemoveEmptyEntries)) await kit.SwitchAsync(await kit.PlanToggleAsync(DiskMods.Scan(kit.Game).Single(m => m.Name == name), false, none));
        await OpenAsync(kit);
        ShowPackages();
        Screen.Save($"86-download-de-dois-mods{(deleted == "" ? "" : "-apagado-" + deleted)}{(off == "" ? "" : "-desligado-" + off.Replace(' ', '-'))}");

        Assert.Equal(sources, Rows<MergedMod>());
        Assert.Equal(undone, Rows<UndoneMod>());
        Assert.Equal(["O que veio nele", "Se você desfizer a instalação"], Titles());
        Assert.Equal(note, UndoNote());

        var record = Assert.Single(await kit.FindInstallationsAsync(none)).Path;
        if (note is null) Assert.Equal(undone, (await kit.PlanRollbackAsync(record, false, null, none)).Steps.Where(s => s.Kind == StepKind.Delete).Select(s => $"{Path.GetFileName(s.Mod)} | sai do jogo").Distinct().Order());
        else await Assert.ThrowsAsync<InstallException>(() => kit.PlanRollbackAsync(record, false, null, none));
        Screen.AssertNoBindingErrors();
    }

    /// <summary>
    /// O que volta ao desfazer é o que o plano do instalador de verdade traria, qualquer que seja o jeito de desligar e o que tenha
    /// acontecido depois com o mod que saiu: a tela é comparada com o plano e com a pasta do jogo depois de desfazer.
    /// </summary>
    [AvaloniaTheory(Timeout = 60000)]
    [InlineData(DisableMethod.Move, "intacto", "volta ao jogo")]
    [InlineData(DisableMethod.Rename, "intacto", "volta ao jogo")]
    [InlineData(DisableMethod.Zip, "intacto", "volta ao jogo")]
    [InlineData(DisableMethod.Move, "apagado", "não está mais lá para voltar")]
    [InlineData(DisableMethod.Rename, "apagado", "não está mais lá para voltar")]
    [InlineData(DisableMethod.Zip, "apagado", "não está mais lá para voltar")]
    [InlineData(DisableMethod.Move, "trocado", "volta ao jogo")]
    [InlineData(DisableMethod.Rename, "trocado", "volta ao jogo")]
    [InlineData(DisableMethod.Zip, "trocado", "não está mais lá para voltar")]
    [InlineData(DisableMethod.Move, "de volta à mão", "já está no jogo")]
    [InlineData(DisableMethod.Rename, "de volta à mão", "já está no jogo")]
    [InlineData(DisableMethod.Zip, "de volta à mão", "já está no jogo")]
    [InlineData(DisableMethod.Move, "levado para outra pasta", "continua desligado")]
    [InlineData(DisableMethod.Rename, "levado para outra pasta", "continua desligado")]
    [InlineData(DisableMethod.Zip, "levado para outra pasta", "não está mais lá para voltar")]
    [InlineData(DisableMethod.Move, "com o lugar ocupado", null)]
    [InlineData(DisableMethod.Rename, "com o lugar ocupado", null)]
    [InlineData(DisableMethod.Zip, "com o lugar ocupado", null)]
    public async Task O_mod_que_saiu_so_volta_na_tela_se_o_plano_o_traz_de_volta(DisableMethod method, string state, string? expected)
    {
        var none = TestContext.Current.CancellationToken;
        using var kit = new DiskKit();
        DiskMods.Add(kit.Game, "Velhos/Velho_P", "velho");
        var old = Assert.Single(DiskMods.Scan(kit.Game));
        await kit.InstallAsync((await kit.PlanInstallAsync(kit.Generate(kit.Outside("saida"), Merged, "junto"), [old], method, null, none)).Plan);
        var (record, installed) = Assert.Single(await kit.FindInstallationsAsync(none));
        foreach (var step in installed.Steps.Where(s => s.Mod == old.Id).DistinctBy(s => s.Kind == StepKind.Compress ? s.Target : s.Source))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(step.Source)!);
            switch (state)
            {
                case "apagado": File.Delete(step.Target); break;
                case "trocado": File.WriteAllText(step.Target, "outro conteúdo"); break;
                case "de volta à mão" when step.Kind == StepKind.Compress: System.IO.Compression.ZipFile.ExtractToDirectory(step.Target, Path.GetDirectoryName(step.Source)!); break;
                case "de volta à mão": File.Move(step.Target, step.Source); break;
                case "levado para outra pasta":
                    var elsewhere = Path.Combine(Path.GetDirectoryName(step.Target)!, "Guardados", Path.GetFileName(step.Target));
                    Directory.CreateDirectory(Path.GetDirectoryName(elsewhere)!);
                    File.Move(step.Target, elsewhere);
                    break;
                case "com o lugar ocupado": File.WriteAllText(step.Source, "outro arquivo"); break;
            }
        }
        await OpenAsync(kit);
        ShowPackages();
        Screen.Save($"88-desfazer-{method}-{state.Replace(' ', '-')}");

        Assert.Equal(expected is null ? [] : [$"{Merged} | sai do jogo", $"Velho_P | {expected}"], Rows<UndoneMod>());
        if (expected is null)
        {
            Assert.Equal((await Assert.ThrowsAsync<InstallException>(() => kit.PlanRollbackAsync(record, false, null, none))).Message, UndoNote());
            return;
        }
        var plan = await kit.PlanRollbackAsync(record, false, null, none);
        // Um arquivo que já voltou do zip continua no plano, mas não muda nada.
        Assert.Equal(expected == "volta ao jogo", plan.Steps.Any(s => s.Mod == old.Id && !File.Exists(s.Target)));
        await kit.RollbackAsync(record, plan);
        Assert.Equal(expected is "volta ao jogo" or "já está no jogo" ? [old.Id] : [], DiskMods.Scan(kit.Game).Where(m => m.Enabled).Select(m => m.Id));
        Screen.AssertNoBindingErrors();
    }

    /// <summary>
    /// O mesmo para o pacote: ele só "sai do jogo" se o plano o apaga, e só "volta à versão anterior" se o plano a traz. O instalador é o
    /// de verdade.
    /// </summary>
    [AvaloniaTheory(Timeout = 60000)]
    [InlineData("instalado", "sai do jogo", null)]
    [InlineData("com a pasta renomeada na tela", "sai do jogo", null)]
    [InlineData("levado para outra pasta à mão", "fica no jogo, porque está em outra pasta", null)]
    [InlineData("reinstalado, com cópia da anterior", "volta à versão anterior", "A versão anterior só volta se ainda há uma cópia dela.")]
    [InlineData("reinstalado, sem cópia da anterior", "sai do jogo", "Não há uma cópia da versão anterior para trazer de volta.")]
    [InlineData("reinstalado igual", "fica no jogo, porque a versão anterior tem os mesmos arquivos", null)]
    [InlineData("apagado à mão", null, "Não há nada a desfazer: nenhum dos arquivos desta instalação está onde ela os deixou.")]
    public async Task O_pacote_so_sai_na_tela_se_o_plano_o_tira(string state, string? expected, string? note)
    {
        var none = TestContext.Current.CancellationToken;
        using var kit = new DiskKit();
        var isMoved = state == "levado para outra pasta à mão";
        if (isMoved) DiskMods.Add(kit.Game, "Velhos/Velho_P", "velho");
        await InstallAsync("junto", null, [.. DiskMods.Scan(kit.Game)]);
        var folder = Path.Combine(kit.Game.Mods, Merged);
        switch (state)
        {
            case "com a pasta renomeada na tela": await kit.SwitchAsync((await kit.PlanRenameAsync(Merged, "Tudo junto", none))!); break;
            case "levado para outra pasta à mão": Directory.Move(folder, Path.Combine(kit.Game.Mods, "Guardados")); break;
            case "reinstalado, com cópia da anterior": await InstallAsync("outro", kit.Outside("copias")); break;
            case "reinstalado, sem cópia da anterior": await InstallAsync("outro", null); break;
            case "reinstalado igual": await InstallAsync("junto", null); break;
            case "apagado à mão": Directory.Delete(folder, recursive: true); break;
        }
        await OpenAsync(kit);
        ShowPackages();
        Screen.Save($"89-desfazer-pacote-{state.Replace(",", "").Replace(' ', '-')}");

        var name = kit.Given.GetValueOrDefault(Merged, Merged);
        Assert.Equal([.. expected is null ? [] : (string[])[$"{name} | {expected}"], .. isMoved ? (string[])["Velho_P | volta ao jogo"] : []], Rows<UndoneMod>());
        Assert.Equal(note, UndoNote());
        var record = (await kit.FindInstallationsAsync(none))[0].Path;
        if (expected is null)
        {
            Assert.Equal(note, (await Assert.ThrowsAsync<InstallException>(() => kit.PlanRollbackAsync(record, false, null, none))).Message);
            return;
        }
        var plan = await kit.PlanRollbackAsync(record, false, null, none);
        await kit.RollbackAsync(record, plan);
        var after = DiskMods.Scan(kit.Game).SingleOrDefault(m => m.Name == Merged && m.Enabled);
        Assert.Equal(expected == "sai do jogo" ? null : "junto.ucas", after is null ? null : File.ReadAllText(after.Files.Single(f => f.EndsWith(".ucas", StringComparison.Ordinal))));
        Screen.AssertNoBindingErrors();

        async Task InstallAsync(string content, string? backup, params ModPackage[] disable) =>
            await kit.InstallAsync((await kit.PlanInstallAsync(kit.Generate(kit.Outside("saida"), Merged, content), disable, DisableMethod.Move, backup, none)).Plan);
    }

    /// <summary>Um mod de um download que o usuário levou para outra pasta, ainda ligado, não é apagado ao desfazer, e a tela não diz que é.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Um_mod_do_download_levado_para_outra_pasta_nao_sai_ao_desfazer()
    {
        var none = TestContext.Current.CancellationToken;
        using var kit = new DiskKit();
        var download = kit.AddDownload("Cabelos-12-1-0-1755820800.zip", 5, [("Azul/Azul_P", "azul"), ("Rosa/Rosa_P", "rosa")]);
        await kit.InstallAsync((await kit.PlanDownloadAsync(download.File, ["Azul/Azul_P", "Rosa/Rosa_P"], [], DisableMethod.Move, none)).Plan);
        Directory.Move(Path.GetDirectoryName(DiskMods.Scan(kit.Game).Single(m => m.Name == "Rosa_P").Files[0])!, Path.Combine(kit.Game.Mods, "Guardados"));
        await OpenAsync(kit);
        ShowPackages();

        Assert.Equal(["Azul_P | sai do jogo", "Rosa_P | fica no jogo, porque está em outra pasta"], Rows<UndoneMod>());
        var record = Assert.Single(await kit.FindInstallationsAsync(none)).Path;
        await kit.RollbackAsync(record, await kit.PlanRollbackAsync(record, false, null, none));
        Assert.Equal("Rosa_P", Assert.Single(DiskMods.Scan(kit.Game)).Name);
        Screen.AssertNoBindingErrors();
    }

    /// <summary>Só dá para instalar de novo a versão que sai se é ela que está na pasta dos pacotes, e se ela serve para o jogo de agora.</summary>
    [AvaloniaTheory]
    [InlineData("a mesma", "O pacote continua na pasta dos pacotes, e dá para instalá-lo de novo.")]
    [InlineData("outra", null)]
    [InlineData("de outra versão do jogo", null)]
    [InlineData("nenhuma", null)]
    public async Task O_pacote_so_pode_ser_instalado_de_novo_se_a_pasta_ainda_tem_essa_versao(string ready, string? note)
    {
        var mod = Samples.Mod(Merged, Samples.Skills);
        _kit.Mods.Add(mod);
        var installed = Package(Merged, isInstalled: true) with { IsCurrent = ready != "de outra versão do jogo" };
        var kept = installed with { IsInstalled = false };
        if (ready == "outra") kept = kept with { Manifest = kept.Manifest with { CreatedAt = Day(1), Outputs = [new FileRecord(Merged + ".utoc", 10, "outro")] } };
        _kit.Packages.AddRange(ready == "nenhuma" ? [installed] : [kept, installed]);
        _kit.Installations.Add(("/r/1", Record(Merged, mod)));
        await OpenAsync();
        ShowPackages();

        Assert.Equal([$"{Merged} | sai do jogo"], Rows<UndoneMod>());
        Assert.Equal(note, UndoNote());
        Screen.AssertNoBindingErrors();
    }

    /// <summary>O nome quebra em linhas no espaço que há: ele não passa por cima do botão ao lado, e o lápis continua junto dele.</summary>
    [AvaloniaTheory]
    [InlineData("Traje_de_Noite_com_Asas_e_Sem_Jaqueta_nem_Luvas_P")]
    [InlineData("Traje de Noite com Asas, sem Jaqueta e em Alta Resolução, para a Eve e para a Kaya")]
    public async Task Um_nome_comprido_nao_passa_por_cima_do_botao(string name)
    {
        _kit.Given[Merged] = name;
        _kit.Packages.Add(Package(Merged, isInstalled: true));
        await OpenAsync();
        ShowPackages();
        foreach (var width in new[] { 1280, 960 })
        {
            Screen.Window.Width = width;
            Screen.Save($"87-pacote-com-nome-{(name.Contains(' ') ? "comprido" : "de-arquivo")}-{width}");
            var title = Screen.Find<SelectableTextBlock>(t => t.Text == name && t.Classes.Contains("title"));
            var pencil = Screen.Find<Button>(b => b.Classes.Contains("icon") && b.DataContext is RenameViewModel);
            Screen.AssertApart(Screen.Find<ListBox>(l => l.DataContext == Packages), title, pencil, Screen.Find<Button>(b => b.Content is "Abrir a pasta" && b.DataContext is PackageItem));
            Screen.AssertBesideList(Packages, title);
            Screen.AssertPencilBeside(title, pencil);
            Assert.True(title.TextLayout.TextLines.Count > 1, $"Com {width} px, o nome saiu numa linha só.");
        }
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact]
    public async Task F2_muda_o_nome_do_pacote_escolhido_e_um_download_nao_tem_essa_tecla()
    {
        _kit.Mods.Add(Samples.Mod(Merged, Samples.Skills));
        _kit.Packages.Add(Package(Merged, isInstalled: true));
        _kit.Installations.Add(("/r/1", Record("Traje de Noite", Samples.Mod("Traje_P")) with { StartedAt = Day(3), Archive = "/baixados/Traje de Noite.zip" }));
        await OpenAsync();
        ShowPackages();
        Assert.Equal(["F5"], Packages.Shortcuts.Select(s => s.Key));
        Assert.Empty(Screen.All<TextBox>());
        // Nem o lápis, que num pacote fica ao lado do nome.
        Assert.Empty(Pencils());

        Screen.Click(Card(Merged));
        Assert.Equal(["F2", "F5"], Packages.Shortcuts.Select(s => s.Key));
        Assert.Single(Pencils());
        Screen.Window.KeyPressQwerty(PhysicalKey.F2, RawInputModifiers.None);
        Screen.Pump();
        var field = Assert.IsType<TextBox>(Screen.Window.FocusManager!.GetFocusedElement());
        Assert.Equal(Merged, field.Text);
        Screen.Save("84-renomear-pacote");
        // O nome de agora já vem selecionado, e o novo entra no lugar dele.
        Screen.Window.KeyTextInput("Tudo junto");
        Screen.Window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await Screen.WaitAsync();

        Assert.Equal("Tudo junto", _kit.Given[Merged]);
        Assert.Equal(("Tudo junto", Merged), (Packages.Selected?.Name, Packages.Selected?.FileName));
        // Na tela, o nome novo na lista e no título, e o do arquivo embaixo dele.
        Assert.Equal(2, Screen.All<TextBlock>(t => t.DataContext is PackageItem && t.Text == "Tudo junto").Count());
        Assert.NotEmpty(Screen.All<TextBlock>(t => t.DataContext is PackageItem && t.Text == Merged));
        Screen.AssertNoBindingErrors();

        IEnumerable<Button> Pencils() => Screen.All<Button>(b => ToolTip.GetTip(b) is "Mudar o nome");
    }

    [AvaloniaFact]
    [Triggers("PackagesView", "StartCommand")]
    public Task O_lapis_ao_lado_do_nome_do_pacote_abre_o_campo() => RenameAsync(() => Screen.Click(Screen.Find<Button>(b => ToolTip.GetTip(b) is "Mudar o nome")));

    [AvaloniaFact]
    [Triggers("PackagesView", "OnNameDoubleTapped")]
    public Task Dois_cliques_no_nome_do_pacote_abrem_o_campo() => RenameAsync(() => Screen.DoubleClick(Screen.Find<SelectableTextBlock>(t => t.Classes.Contains("title") && t.Text == Merged)));

    private async Task RenameAsync(Action open)
    {
        _kit.Mods.Add(Samples.Mod(Merged, Samples.Skills));
        _kit.Packages.Add(Package(Merged, isInstalled: true));
        await OpenAsync();
        ShowPackages();
        Screen.Click(Card(Merged));
        Assert.Empty(Screen.All<TextBox>());

        open();

        // O campo já está com o teclado, na mesma tela, e o nome de agora vem selecionado.
        Assert.Same(Packages, _shell.Page);
        var field = Assert.Single(Screen.All<TextBox>());
        Assert.Equal((Merged, true), (field.Text, field.IsFocused));
        Screen.Window.KeyTextInput("Tudo junto");
        Screen.Window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await Screen.WaitAsync();
        Assert.Equal("Tudo junto", _kit.Given[Merged]);
        Screen.AssertNoBindingErrors();
    }

    /// <summary>Os botões à vista no pacote, depois de escolhê-lo na lista, fora os das instalações anteriores.</summary>
    private IEnumerable<string?> ButtonsOf(string name)
    {
        Screen.Click(Card(name));
        return Screen.All<Button>(b => b.DataContext is PackageItem item && item.Name == name).Select(b => b.Content as string);
    }

    /// <summary>O que está escrito em cada linha do pacote escolhido que mostra um destes dados, como sai na tela.</summary>
    private IEnumerable<string> Rows<T>() => Screen.All<Border>(b => b.DataContext is T && b.FindAncestorOfType<Border>()?.DataContext is not T).Select(b => string.Join(" | ", TextsIn(b)));

    /// <summary>O nome é o que se vê: o que o usuário deu ou, sem ele, o do arquivo.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task O_leitor_de_tela_diz_o_nome_de_cada_pacote()
    {
        _kit.Given["Outro_P"] = "Minha junção";
        _kit.Packages.AddRange([Package(Merged, isInstalled: true), Package("Outro_P", isInstalled: false)]);
        await OpenAsync();
        ShowPackages();

        Assert.Equal([Merged, "Minha junção"], Screen.SpokenIn(Packages).Order(StringComparer.Ordinal));
        Screen.AssertNoBindingErrors();
    }

    /// <summary>O sinal de cada linha do que desfazer faria.</summary>
    private IEnumerable<string> Signs() => Screen.All<Border>(b => b.DataContext is UndoneMod && b.Classes.Contains("row")).Select(Screen.SignOf);

    /// <summary>Os títulos das partes do pacote escolhido.</summary>
    private IEnumerable<string?> Titles() => Screen.All<SectionTitle>(t => t.DataContext is PackageItem).SelectMany(TextsIn);

    /// <summary>A frase embaixo do que desfazer faria; nula se não há uma.</summary>
    private string? UndoNote() => Screen.All<StackPanel>(p => p.Name == "Undo").SelectMany(p => p.Children.OfType<TextBlock>()).SingleOrDefault(t => t.IsEffectivelyVisible)?.Text;

    private static IEnumerable<string?> TextsIn(Visual part) => part.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text)).Select(t => t.Text);

    private static DateTimeOffset Created => Package(Merged, isInstalled: false).Manifest.CreatedAt;

    /// <summary>Um dia depois de os pacotes serem feitos.</summary>
    private static DateTimeOffset Day(int days) => Created.AddDays(days);

    private static string Text(DateTimeOffset date) => $"{date.ToLocalTime():dd/MM/yyyy HH:mm}";

    private void AssertShown(string id)
    {
        Assert.Same(Mods, _shell.Page);
        Assert.Equal(id, Mods.Selected?.Mod.Id);
        Assert.Same(Mods.Selected, Mods.Detail?.Item);
    }

    private TextBlock Card(string name) => Screen.Find<TextBlock>(t => t.DataContext is PackageItem && t.Text == name);

    private void ShowPackages() => Screen.Click(Screen.Find<TabStripItem>(i => i.DataContext is PackagesViewModel));

    private static GeneratedPackage Package(string name, bool isInstalled) =>
        new($"/saida/{name}", Samples.Manifest(name, PackageKind.Merge, Samples.Build, "A_P", "B_P"), IsCurrent: true, IsInstalled: isInstalled);

    private static InstallRecord Record(string package, ModPackage mod) => new()
    {
        Package = package,
        StartedAt = DateTimeOffset.UnixEpoch,
        FinishedAt = DateTimeOffset.UnixEpoch,
        Disabled = [],
        Steps = [.. mod.Files.Select(f => new InstallStep(StepKind.Copy, mod.Id, "/cache/" + Path.GetFileName(f), f))],
    };

    private async Task OpenAsync(FakeKit? kit = null)
    {
        _shell = new ShellViewModel(new FakePlatform(_ => kit ?? _kit));
        _screen = new Screen(_shell);
        await _shell.StartAsync();
        Screen.Pump();
    }
}

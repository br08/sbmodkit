using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using SbModKit.App.ViewModels;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Tests.Support;

namespace SbModKit.Tests.Interface;

/// <summary>De que mods um resultado de junção foi feito, e desfazê-la pela janela, com o instalador de verdade num jogo falso.</summary>
public sealed class UnmergeScreenTests : IDisposable
{
    private readonly DiskKit _kit = new();
    private readonly ShellViewModel _shell;
    private Screen? _screen;

    public UnmergeScreenTests() => _shell = new ShellViewModel(new FakePlatform(_ => _kit));

    private Screen Screen => _screen!;

    private ModsViewModel Page => _shell.Pages.OfType<ModsViewModel>().Single();

    public void Dispose()
    {
        _screen?.Dispose();
        _kit.Dispose();
    }

    [AvaloniaFact(Timeout = 60000)]
    [Triggers("ModDetailView", "UndoMergeCommand")]
    [Triggers("ConfirmationCard", "CancelCommand")]
    public async Task O_pacote_diz_o_que_junta_e_desfazer_traz_os_mods_de_volta()
    {
        Combat();
        await OpenAsync();
        var before = DiskMods.Snapshot(_kit.Game.Paks);
        Select("Combate do meu jeito");

        Assert.Equal(
        [
            ("Golpes", "Golpes_P", "desligado", true, false, null),
            ("ESE-Shield_P", null, "desligado", true, false, null),
            ("Sem Câmera Lenta", "00_SemLenta_P", "desligado", true, false, "Também é uma junção, de Tiros_P e Mortes_P"),
        ], Merge.Mods.Select(m => (m.Name, m.FileName, m.State, m.IsOff, m.IsMissing, m.Detail)));
        Assert.Equal("Junção de Golpes, ESE-Shield_P e Sem Câmera Lenta", Merge.Text);
        Assert.Contains("Junção de 3 mods", Texts());
        Assert.Contains("Desfazer desliga este pacote e liga de volta os mods originais.", Texts());
        Screen.Save("40-juncao-ligada");

        await ClickAsync("Desfazer a junção…");
        Assert.Contains("Desfazer a junção do Combate do meu jeito", Texts());
        Assert.Contains("3 mods passam a valer", Texts());
        Assert.Contains("1 mod deixa de valer", Texts());
        Assert.Contains(Texts(), t => t.StartsWith("Nenhum arquivo é apagado: o pacote fica desligado", StringComparison.Ordinal));
        Assert.Empty(_shell.SwitchDialog!.Notes);
        Screen.Save("41-desfazer-a-juncao");
        await ClickAsync("Agora não");
        // Até confirmar, nada muda.
        Assert.Equal(before, DiskMods.Snapshot(_kit.Game.Paks));

        await ClickAsync("Desfazer a junção…");
        await Screen.HoldAsync("Segure para desfazer a junção");
        Assert.Null(_shell.SwitchDialog);
        Assert.Equal("A junção do Combate do meu jeito foi desfeita. 3 mods foram ligados e o Combate do meu jeito foi desligado. Para voltar atrás, use Desfazer na tela Perfis.", _shell.Notice?.Text);
        Assert.Equal(["00_SemLenta_P", "ESE-Shield_P", "Golpes_P", "Outro_P"], DiskMods.Scan(_kit.Game).Where(m => m.Enabled).Select(m => m.Name).Order(StringComparer.Ordinal));

        // O pacote continua aberto, agora desligado, e o cartão diz que não falta nada.
        Assert.Equal(("Combate do meu jeito", true), (Page.Detail!.Item.Name, Page.Detail.Item.IsOff));
        Assert.All(Merge.Mods, m => Assert.Equal("ligado", m.State));
        Assert.Contains(Texts(), t => t.StartsWith("A junção está desfeita", StringComparison.Ordinal));
        Assert.DoesNotContain(Screen.All<Button>(), b => b.Content is "Desfazer a junção…");
        Screen.Save("42-juncao-desfeita");

        // Na tela Perfis, a mudança inteira volta de uma vez.
        await _shell.UndoSwitchAsync();
        await Screen.HoldAsync("Segure para desfazer");
        Assert.Equal(before, DiskMods.Snapshot(_kit.Game.Paks));
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task Um_original_que_nao_existe_mais_aparece_no_cartao_e_na_confirmacao()
    {
        DiskMods.Add(_kit.Game, "Escudo/ESE-Shield_P", "ese", "~mods_disabled");
        DiskMods.AddMerge(_kit.Game, "Combate/00_Combate_P", "combate", [("AllInOne_SemTraje_P", "aio", null), ("ESE/ESE-Shield_P", "ese", null), ("Traje/Baixado_P", "x", "Baixado-12-1-0.zip")]);
        // O nome que o usuário deu vale também para o que saiu do jogo, no cartão e na confirmação.
        _kit.Given["AllInOne_SemTraje_P"] = "Golpes sem traje";
        await OpenAsync(width: 960, height: 600);
        Select("00_Combate_P");

        Assert.Equal(["não está mais no jogo", "desligado", "não está mais no jogo"], Merge.Mods.Select(m => m.State));
        Assert.Equal(("Golpes sem traje", "AllInOne_SemTraje_P"), (Merge.Mods[0].Name, Merge.Mods[0].FileName));
        Assert.Equal("Veio de Baixado-12-1-0.zip", Merge.Mods[2].Detail);
        Assert.Contains("Desfazer desliga este pacote e liga de volta os mods originais. 2 deles não estão mais no jogo e não voltam.", Texts());
        Screen.Save("43-juncao-sem-dois-originais");
        Screen.AssertDark();
        await ClickAsync("Desfazer a junção…");
        Assert.Equal(["2 mods não estão mais em ~mods nem em ~mods_disabled e não voltam: Golpes sem traje e Baixado_P. Sem o pacote, as mudanças deles deixam de valer."], _shell.SwitchDialog!.Notes);
        Screen.Save("44-desfazer-sem-dois-originais");
        Screen.AssertDark();
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task Sem_nenhum_original_nao_ha_botao_e_o_cartao_diz_por_que()
    {
        DiskMods.AddMerge(_kit.Game, "00_Combate_P", "combate", [("A_P", "a", null), ("B_P", "b", null)]);
        DiskMods.Add(_kit.Game, "Pasta/Solto_P", "solto");
        await OpenAsync();
        Select("00_Combate_P");
        Assert.Contains("Nenhum deles está mais em ~mods ou em ~mods_disabled, então não há o que restaurar.", Texts());
        Assert.DoesNotContain(Screen.All<Button>(), b => b.Content is "Desfazer a junção…");

        // Um mod comum não tem o cartão.
        Select("Solto_P");
        Assert.Null(Page.Detail!.Item.Merge);
        Assert.DoesNotContain(Texts(), t => t.StartsWith("Junção de ", StringComparison.Ordinal));
        Screen.AssertNoBindingErrors();
    }

    /// <summary>Vale na linha inteira do mod, e abre também um que a busca ou o filtro da lista esconde.</summary>
    [AvaloniaFact(Timeout = 60000)]
    [Triggers("MergedModsView", "OnDoubleTapped")]
    [Triggers("ModDetailView", "ShowSourceCommand")]
    public async Task Dois_cliques_num_dos_originais_abrem_o_mod()
    {
        Combat();
        await OpenAsync();
        Page.Query = "do meu jeito";
        Select("Combate do meu jeito");
        Assert.Single(Page.Items);

        Screen.Click(Row("Sem Câmera Lenta"));
        await Screen.WaitAsync();
        Assert.Equal("Combate do meu jeito", Page.Detail!.Item.Name);

        Screen.DoubleClick(Row("Golpes"));
        await Screen.WaitAsync();
        Assert.Equal(("Golpes", "Golpes", ""), (Page.Selected?.Name, Page.Detail.Item.Name, Page.Query));
        Assert.DoesNotContain(Texts(), t => t.StartsWith("Junção de ", StringComparison.Ordinal));

        // Um que também é uma junção abre com o cartão dele, e de lá se chega aos que ele junta.
        Select("Combate do meu jeito");
        Screen.DoubleClick(Screen.Find<SelectableTextBlock>(t => t.DataContext is MergedMod && t.Text == "Sem Câmera Lenta"));
        await Screen.WaitAsync();
        Assert.Equal("Sem Câmera Lenta", Page.Selected?.Name);
        Assert.Contains("Junção de 2 mods", Texts());
        Screen.Save("45-original-aberto-com-dois-cliques");
        Screen.DoubleClick(Row("Mortes_P"));
        await Screen.WaitAsync();
        Assert.Equal("Mortes_P", Page.Selected?.Name);
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task Dois_cliques_num_que_nao_esta_mais_no_jogo_nao_fazem_nada()
    {
        DiskMods.Add(_kit.Game, "Escudo/ESE-Shield_P", "ese", "~mods_disabled");
        DiskMods.AddMerge(_kit.Game, "Combate/00_Combate_P", "combate", [("Sumiu_P", "x", null), ("ESE/ESE-Shield_P", "ese", null)]);
        await OpenAsync();
        Select("00_Combate_P");

        Assert.Equal([null, "Clique duas vezes para abrir este mod"], Merge.Mods.Select(m => m.Tip));
        Screen.DoubleClick(Row("Sumiu_P"));
        await Screen.WaitAsync();
        Assert.Equal("00_Combate_P", Page.Selected?.Name);
        Assert.Null(_shell.Notice);
        Screen.AssertNoBindingErrors();
    }

    /// <summary>Um pacote feito de três mods desligados, um deles também um pacote, e um mod que não tem a ver com eles.</summary>
    private void Combat()
    {
        DiskMods.Add(_kit.Game, "Golpes/Golpes_P", "golpes", "~mods_disabled");
        DiskMods.Add(_kit.Game, "Escudo/ESE-Shield_P", "ese", "~mods_disabled");
        DiskMods.Add(_kit.Game, "Tiros_P", "tiros", "~mods_disabled");
        DiskMods.Add(_kit.Game, "Mortes_P", "mortes", "~mods_disabled");
        DiskMods.AddMerge(_kit.Game, "Lenta/00_SemLenta_P", "lenta", [("Tiros_P", "tiros", null), ("Mortes_P", "mortes", null)], "~mods_disabled");
        DiskMods.AddMerge(_kit.Game, "Combate/00_Combate_P", "combate", [("Golpes/Golpes_P", "golpes", null), ("ESE/ESE-Shield_P", "ese", null), ("Lenta/00_SemLenta_P", "lenta", null)]);
        DiskMods.Add(_kit.Game, "Outro_P", "outro");
        _kit.Given["00_Combate_P"] = "Combate do meu jeito";
        _kit.Given["00_SemLenta_P"] = "Sem Câmera Lenta";
        _kit.Given["Golpes_P"] = "Golpes";
    }

    private MergeDescription Merge => Page.Detail!.Item.Merge!;

    /// <summary>A linha de um dos mods, no cartão. O meio dela é a parte vazia, entre o nome e o estado.</summary>
    private Border Row(string name) => Screen.Find<Border>(b => b.Name == "MergedRow" && b.DataContext is MergedMod mod && mod.Name == name);

    private async Task OpenAsync(int width = 1280, int height = 820)
    {
        _screen = new Screen(_shell, width, height);
        await _shell.StartAsync();
        await Screen.WaitAsync();
    }

    private void Select(string name)
    {
        Page.Selected = Page.Items.Single(i => i.Name == name);
        Screen.Pump();
    }

    private async Task ClickAsync(string text)
    {
        Screen.Click(Screen.Button(text));
        await Screen.WaitAsync();
    }

    private List<string> Texts()
    {
        Screen.Pump();
        return [.. Screen.All<TextBlock>().Select(t => t.Text).OfType<string>()];
    }
}

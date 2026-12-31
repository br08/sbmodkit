using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.VisualTree;
using SbModKit.App.ViewModels;
using SbModKit.App.Views;
using SbModKit.Core.Domain;
using SbModKit.Scanner;

namespace SbModKit.Tests.Interface;

/// <summary>As teclas de um script, no teclado desenhado e na lista embaixo dele.</summary>
public class KeyboardScreenTests : IDisposable
{
    private const string Mine = "MeuScript";

    private readonly FakeKit _kit = new();
    private Screen? _screen;

    /// <summary>O arquivo de configuração do script; nulo se ele não tem um.</summary>
    private string? _config;

    private Screen Screen => _screen!;

    public void Dispose() => _screen?.Dispose();

    [AvaloniaFact(Timeout = 60000)]
    [Triggers("KeyboardView", "Classes.disputed", "Classes.long", "Classes.mine", "Classes.muted", "Classes.other", "Classes.warn")]
    public async Task O_teclado_mostra_as_teclas_e_a_disputada()
    {
        Add("LineTraceMod", "RegisterKeyBind(Key.F9, f)\nRegisterKeyBind(Key.F3, f)\nRegisterKeyBind(Key.J, f)");
        Add("Desligado", "RegisterKeyBind(Key.PAGE_UP, f)\nRegisterKeyBind(Key.K, f)", isOn: false);
        var keyboard = await OpenAsync("RegisterKeyBind(Key.F9, f)\nRegisterKeyBind(Key.J, {ModifierKey.CONTROL}, f)\nRegisterKeyBind(Key.PAGE_UP, f)");

        // Ctrl+J não é a mesma tecla que J, e um mod desligado não disputa nada.
        Assert.Equal(
            [("CONTROL", KeyUse.Mine), ("F3", KeyUse.Other), ("F9", KeyUse.Disputed), ("J", KeyUse.Mine), ("PAGE_UP", KeyUse.Mine)],
            keyboard.Blocks.SelectMany(b => b.Keys).Where(k => k.Use != KeyUse.None).Select(k => (k.Name, k.Use)).OrderBy(k => k.Name, StringComparer.Ordinal));
        Assert.Equal(["F9 | F9 também é usada pelo LineTraceMod, que está ligado.", "Ctrl | J | nenhum outro mod ligado a usa", "Page Up | nenhum outro mod ligado a usa"], Lines());
        Assert.Equal([true, false, false], keyboard.Shortcuts.Select(s => s.IsDisputed));
        Assert.Empty(Screen.All<TextBlock>(t => t.Text?.Contains("no desenho", StringComparison.Ordinal) == true));

        // O que se vê: branco nas dele, laranja na disputada, e nas de outro mod só o contorno, azul.
        Assert.Equal(Colors.White, FaceOf("PAGE_UP"));
        Assert.Equal(Colors.White, FaceOf("J"));
        Assert.Equal(Colors.White, FaceOf("CONTROL"));
        Assert.InRange(FaceOf("F9").ToHsv().H, 20, 40);
        Assert.True(Contrast.Luminance(FaceOf("F3")) < 0.1 && Contrast.Luminance(FaceOf("K")) < 0.1);
        Assert.InRange(EdgeOf("F3").ToHsv().H, 200, 220);
        Assert.True(EdgeOf("K").ToHsv().S < 0.4, $"O contorno de uma tecla livre saiu em {EdgeOf("K")}.");
        Assert.True(IsBlue(EdgeOf("F3")) && IsBlue(EdgeOf("J")), $"Os contornos saíram em {EdgeOf("F3")}, na de outro mod, e em {EdgeOf("J")}, na do script.");
        // O ponto, no canto, é só da disputada.
        Assert.Equal(["F9"], Screen.All<Border>(b => b.DataContext is KeyCap).Where(HasDot).Select(b => ((KeyCap)b.DataContext!).Name));
        // Na lista, a disputada sai em laranja, e as outras, na cor do texto de apoio.
        Assert.Equal(["WarnTextBrush", "MutedBrush", "MutedBrush"], Screen.All<TextBlock>(t => t.DataContext is ShortcutItem item && t.Text == item.Text).Select(t => new[] { "WarnTextBrush", "MutedBrush" }.Single(b => Screen.ColorOf(b) == Screen.Drawn(t).First().Color)));
        // Um nome comprido sai numa letra menor, para caber na tecla.
        Assert.True(LabelOf("PAGE_UP").Height < LabelOf("F9").Height - 2, $"\"Page Up\" tem {LabelOf("PAGE_UP").Height} de altura, e \"F9\", {LabelOf("F9").Height}.");
        Assert.All(Screen.All<Border>(b => b.DataContext is KeyCap && b.Child is Panel), b => Assert.True(LabelOf(((KeyCap)b.DataContext!).Name).Width <= AreaOf(b).Width - 2, $"{((KeyCap)b.DataContext!).Name}: o nome não cabe na tecla."));
        // Cada amostra da legenda tem a cara das teclas de que fala.
        var samples = Screen.All<Border>(b => b.Classes.Contains("sample")).ToList();
        Assert.Equal([FaceOf("J"), FaceOf("F9")], new[] { samples[0], samples[2] }.Select(FaceOf));
        Assert.True(IsBlue(EdgeOf(samples[1])), $"O contorno da amostra saiu em {EdgeOf(samples[1])}.");
        Assert.Equal([false, false, true], samples.Select(HasDot));
        foreach (var text in new[] { "3 atalhos", "deste script", "de outro mod ligado: F3 do LineTraceMod, J do LineTraceMod", "disputada: F9" }) Screen.Find<TextBlock>(t => t.Text == text);
        // A lista fica embaixo do desenho.
        Assert.All(Screen.All<Grid>(g => g.DataContext is ShortcutItem), line => Assert.True(AreaOf(line).Y > DrawingBottom(), $"{TextsIn(line)} está em {AreaOf(line)}, e o desenho vai até {DrawingBottom()}."));
        Screen.Save("1f-teclado");
        Screen.Window.Width = 960;
        Screen.Window.Height = 600;
        Screen.Save("1g-teclado-na-janela-estreita");
        var room = AreaOf(Screen.Find<ScrollViewer>(s => s.Name == "Scroll"));
        Assert.All(Screen.All<Border>(b => b.DataContext is KeyCap), cap => Assert.InRange(AreaOf(cap).Right, room.X, room.Right));
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task Tecla_fora_do_desenho_aparece_na_lista()
    {
        // O sinal das teclas de pontuação muda de um teclado para outro: no desenho, elas ficam sem nome e sem marca.
        var keyboard = await OpenAsync("RegisterKeyBind(Key.MIDDLE_MOUSE_BUTTON, f)\nRegisterKeyBind(Key.OEM_ONE, f)\nRegisterKeyBind(Key.F13, f)\nRegisterKeyBind(Key.H, f)\nRegisterKeyBind(Key[Escolhida], f)");

        Assert.Equal(["H"], keyboard.Blocks.SelectMany(b => b.Keys).Where(k => k.Use != KeyUse.None).Select(k => k.Name));
        Assert.Equal(["botão do meio do mouse | nenhum outro mod ligado a usa", "OEM_ONE (; no teclado americano) | nenhum outro mod ligado a usa", "F13 | nenhum outro mod ligado a usa", "H | nenhum outro mod ligado a usa", "outras que o script escolhe ao rodar"], Lines());
        var absent = Screen.Find<TextBlock>(t => t.Text == "Não estão no desenho: botão do meio do mouse, OEM_ONE (; no teclado americano) e F13.");
        Assert.True(AreaOf(absent).Y > DrawingBottom(), $"A linha está em {AreaOf(absent)}, e o desenho vai até {DrawingBottom()}.");
        Screen.Find<TextBlock>(t => t.Text == "disputada: nenhuma");
        // Sem teclas de outros mods, a legenda não fala delas.
        Assert.Equal(["mine", "disputed"], Screen.All<Border>(b => b.Classes.Contains("sample")).Select(b => b.Classes[^1]));
        Screen.Save("1h-teclado-fora-do-desenho");
        Screen.AssertNoBindingErrors();
    }

    /// <summary>Uma configuração que é uma tecla a tem ao lado, desenhada; com o mesmo nome em duas seções, cada uma tem a sua.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Cada_configuracao_que_e_uma_tecla_a_tem_ao_lado()
    {
        _config = "Temperature=7500\n[Menu]\n; Abre o menu\nOpenKey=F6\n[Foto]\nOpenKey=Ctrl+F7\nHideKey=nenhuma";
        await OpenAsync("");

        Screen.Save("1i-teclas-ao-lado-da-configuracao");
        Assert.Equal(["Temperature = 7500", "[Menu] OpenKey = F6 | Abre o menu | F6", "[Foto] OpenKey = Ctrl+F7 | Ctrl | F7", "[Foto] HideKey = nenhuma"], Screen.All<Grid>(g => g.DataContext is ScriptSettingItem).Select(TextsIn));
        // Cada uma está desenhada como uma tecla, ao lado do texto, e não embaixo.
        foreach (var name in new[] { "F6", "Ctrl", "F7" })
        {
            var key = Screen.Find<Border>(b => b.Classes.Contains("key") && b.FindAncestorOfType<Grid>()?.DataContext is ScriptSettingItem && TextsIn(b) == name);
            var text = key.GetVisualAncestors().OfType<Grid>().First(g => g.DataContext is ScriptSettingItem).GetVisualDescendants().OfType<SelectableTextBlock>().Single();
            Assert.True(AreaOf(key).X > AreaOf(text).Right && AreaOf(key).Y < AreaOf(text).Bottom, $"{name} está em {AreaOf(key)}, e o texto, em {AreaOf(text)}.");
        }
        Screen.AssertNoBindingErrors();
    }

    /// <summary>Sem saber quais são, não há o que marcar num desenho, e a lista diz que o script as escolhe ao rodar.</summary>
    [AvaloniaFact(Timeout = 60000)]
    public async Task Teclas_que_o_script_escolhe_ao_rodar_aparecem_so_na_lista()
    {
        Add("LineTraceMod", "RegisterKeyBind(Key.F3, f)");
        await OpenAsync("RegisterKeyBind(Key[Escolhida], f)");

        Assert.Empty(Screen.All<Border>(b => b.DataContext is KeyCap || b.Classes.Contains("cap")));
        Assert.Equal("Teclas | teclas que o script escolhe ao rodar", TextsIn(Screen.Find<KeyboardView>()));
        Screen.Save("1i-teclas-escolhidas-ao-rodar");
        Screen.AssertNoBindingErrors();
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task Sem_teclas_nao_ha_teclado()
    {
        Add("LineTraceMod", "RegisterKeyBind(Key.F3, f)");
        Assert.Null(await FindAsync("print('sem teclas')"));
        Assert.Empty(Screen.All<KeyboardView>());
        Assert.Empty(Screen.All<Border>(b => b.DataContext is KeyCap));
        Screen.AssertNoBindingErrors();
    }

    /// <summary>O que está escrito em cada linha da lista: as teclas do atalho e o que se diz dele.</summary>
    private IEnumerable<string> Lines() => Screen.All<Grid>(g => g.DataContext is ShortcutItem).Select(TextsIn);

    private static string TextsIn(Visual visual) => string.Join(" | ", visual.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text)).Select(t => t.Text));

    private Color FaceOf(string name) => FaceOf(CapOf(name));

    private Color FaceOf(Border cap) => Contrast.ColorsAt(Screen.Window, [AreaOf(cap) is var area ? new Point(area.X + 5, area.Bottom - 6) : default]).Single();

    private Color EdgeOf(string name) => EdgeOf(CapOf(name));

    private Color EdgeOf(Border cap) => Contrast.ColorsAt(Screen.Window, [AreaOf(cap) is var area ? new Point(area.Center.X, area.Y) : default]).Single();

    /// <summary>O contorno de uma tecla livre também puxa para o azul, que é o do fundo, mas é quase cinza.</summary>
    private static bool IsBlue(Color color) => color.ToHsv() is { H: > 200 and < 220, S: > 0.5, V: > 0.5 };

    /// <summary>No canto de cima, à direita, há um ponto escuro em cima da cor da tecla.</summary>
    private bool HasDot(Border cap)
    {
        var area = AreaOf(cap);
        var colors = Contrast.ColorsAt(Screen.Window, [new Point(area.Right - 5.5, area.Y + 5.5), new Point(area.X + 5, area.Bottom - 6)]);
        return Contrast.Distance(colors[0], colors[1]) > 60;
    }

    private double DrawingBottom() => Screen.All<Border>(b => b.DataContext is KeyCap).Max(b => AreaOf(b).Bottom);

    /// <summary>O tamanho do nome escrito numa tecla, ainda que ela o corte.</summary>
    private Size LabelOf(string name)
    {
        var text = CapOf(name).GetVisualDescendants().OfType<TextBlock>().Single();
        var typeface = new Typeface(text.FontFamily, text.FontStyle, text.FontWeight);
        using var layout = new TextLayout(text.Text, typeface, text.FontSize, null);
        return new Size(layout.Width, layout.Height);
    }

    private Border CapOf(string name) => Screen.Find<Border>(b => b.DataContext is KeyCap cap && cap.Name == name);

    private Rect AreaOf(Control control) => new Rect(control.Bounds.Size).TransformToAABB(control.TransformToVisual(Screen.Window)!.Value);

    private void Add(string name, string main, bool isOn = true) => _kit.Mods.Add(Samples.Script("ue4ss/" + name) with
    {
        Name = name,
        Config = ScriptConfigReader.Read([("Scripts/main.lua", Encoding.UTF8.GetBytes(main)), .. name == Mine && _config is not null ? [("Ajustes.ini", Encoding.UTF8.GetBytes(_config))] : Array.Empty<(string, byte[])>()]),
        Enabled = isOn,
        EnabledSource = isOn ? null! : Message.Of("not in mods.txt"),
    });

    private async Task<KeyboardViewModel> OpenAsync(string main) => await FindAsync(main) ?? throw new InvalidOperationException("O script tem teclas, e o teclado não apareceu.");

    /// <summary>Abre a janela com o script escolhido.</summary>
    private async Task<KeyboardViewModel?> FindAsync(string main)
    {
        Add(Mine, main);
        var shell = new ShellViewModel(new FakePlatform(_ => _kit));
        _screen = new Screen(shell);
        await shell.StartAsync();
        var mods = (ModsViewModel)shell.Page!;
        mods.Tab = 2;
        mods.Selected = mods.Items.Single(i => i.Name == Mine);
        await Screen.WaitAsync();
        return mods.Detail!.Keyboard;
    }
}

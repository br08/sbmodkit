using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using SbModKit.App.ViewModels;
using SbModKit.App.Views;
using SbModKit.Core.Domain;
using SbModKit.Knowledge.Grouping;

namespace SbModKit.Tests.Interface;

/// <summary>O que um grupo faz, em árvore, dentro de cartões que começam recolhidos.</summary>
public class OutlineScreenTests
{
    private static OutlineNode Node(string key, params OutlineNode[] children) => new() { Key = key, Children = children };

    private static OutlineNode[] Names(int count) => [.. Enumerable.Range(1, count).Select(i => new OutlineNode { Value = $"Linha_{i}" })];

    private static List<string> Texts(OutlineViewModel outline) => [.. outline.Rows.Select(r => new string(' ', r.Depth) + (r.Node.Key ?? r.Node.Value))];

    [Fact]
    public void Arvore_pequena_abre_sozinha_e_a_grande_so_ate_onde_cabe()
    {
        Assert.Equal(["a", " b", "  Linha_1", "  Linha_2", " c"], Texts(new OutlineViewModel([Node("a", Node("b", Names(2)), Node("c"))])));

        // O nível em que há 200 nomes fica todo fechado, inclusive o irmão pequeno.
        var large = new OutlineViewModel([Node("a", Node("b", Names(200)), Node("c", Names(1)))]);
        Assert.Equal(["a", " b", " c"], Texts(large));
        Assert.Equal(["", "200 itens", "1 item"], large.Rows.Select(r => r.Note));
    }

    [Fact]
    public void Fechar_um_no_tira_tudo_o_que_esta_dentro_dele()
    {
        var outline = new OutlineViewModel([Node("a", Node("b", Names(2))), Node("z")]);

        outline.Rows[0].IsOpen = false;
        Assert.Equal(["a", "z"], Texts(outline));

        outline.Rows[0].IsOpen = true;
        Assert.Equal(["a", " b", "z"], Texts(outline));
    }

    [AvaloniaFact]
    [Triggers("OutlineView", "OnRowTapped")]
    public async Task Cartao_comeca_recolhido_e_abre_no_clique_primeiro_a_arvore_e_depois_as_mudancas()
    {
        const string Row = "P_Eve_Execution";
        Change[] changes = [Samples.Set(Samples.Skills, Row, "Damage", 100, 150), Samples.Set(Samples.Skills, Row, "Time", 1, 2), Samples.AddRow(Samples.Skills, "Nova")];
        var kit = new FakeKit();
        var mod = Samples.Mod("AiO_P", Samples.Skills);
        kit.Mods.Add(mod);
        kit.Diffs[mod.Id] = Samples.Diff(mod, Samples.Group("Dano das execuções", changes), Samples.Group("Outro", Samples.Set(Samples.Skills, "P_Eve_Dodge", "Time", 1, 2)));
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        using var screen = new Screen(shell);
        await shell.StartAsync();
        var mods = (ModsViewModel)shell.Page!;
        mods.Selected = mods.Items.Single();
        await Task.Yield();
        screen.Pump();
        var group = mods.Detail!.Groups[0];
        Assert.All(mods.Detail.Groups, g => Assert.False(g.IsOpen));
        Assert.Empty(screen.All<OutlineView>());

        screen.Click(screen.Find<ToggleButton>(t => t is not ToggleSwitch && AutomationProperties.GetName(t) == "Dano das execuções"));
        Assert.True(group.IsOpen);
        Assert.True(group.IsOn);
        var outline = Assert.Single(screen.All<OutlineView>());
        Assert.Equal(2, group.Explanation.Rows.Count);

        // A seta e o texto da linha fazem o mesmo, uma vez só por clique.
        screen.Click(screen.Find<ToggleButton>(t => t.DataContext is OutlineRow));
        Assert.Single(group.Explanation.Rows);
        screen.Click(screen.Find<SelectableTextBlock>(t => t.DataContext is OutlineRow));
        Assert.Equal(2, group.Explanation.Rows.Count);

        screen.Click(screen.Find<ToggleButton>(t => t.DataContext is GroupViewModel && t.IsEffectivelyVisible && !t.IsChecked!.Value && t is not ToggleSwitch && AutomationProperties.GetName(t) is null));
        Assert.True(group.ShowsChanges);
        // A linha só aparece na primeira mudança dela.
        Assert.Equal(["SkillResultTable / P_Eve_Execution", null, "SkillResultTable / Nova"], group.Changes.Select(c => c.Place));
        var added = Assert.Single(group.Changes[2].Outline.Rows);
        Assert.False(added.IsOpen);
        added.IsOpen = true;
        Assert.Equal("Valor", group.Changes[2].Outline.Rows[1].Node.Key);
        screen.Save("mods-arvore");
        screen.AssertNoBindingErrors();
    }

    /// <summary>O que o mod acrescenta tem um mais, azul-claro, e o que ele tira, um menos, avermelhado. O que só muda não tem sinal.</summary>
    [AvaloniaFact]
    public async Task O_que_entra_e_o_que_sai_tem_um_sinal_de_cada_cor()
    {
        var kit = new FakeKit();
        var mod = Samples.Mod("AiO_P", Samples.Skills);
        kit.Mods.Add(mod);
        kit.Diffs[mod.Id] = Samples.Diff(mod, new ChangeGroup
        {
            Title = "Dano das execuções",
            Changes = [Samples.Set(Samples.Skills, "P_Eve_Execution", "Damage", 100, 150)],
            Explanation =
            [
                new OutlineNode { Key = "nova", Mark = ChangeKind.Added },
                new OutlineNode { Key = "tirada", Mark = ChangeKind.Removed },
                new OutlineNode { Key = "mudada", Before = "100", Value = "150" },
            ],
        });
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        using var screen = new Screen(shell);
        await shell.StartAsync();
        var mods = (ModsViewModel)shell.Page!;
        mods.Selected = mods.Items.Single();
        await Task.Yield();
        screen.Pump();
        screen.Click(screen.Find<ToggleButton>(t => t is not ToggleSwitch && AutomationProperties.GetName(t) == "Dano das execuções"));

        var starts = screen.All<SelectableTextBlock>(t => t.DataContext is OutlineRow).Select(t => Screen.Drawn(t).First()).ToList();
        Assert.Equal(["+", "−", "mudada"], starts.Select(s => s.Text.Trim(' ', ':')));
        Assert.InRange(starts[0].Color.ToHsv().H, 195, 215);
        Assert.InRange(starts[1].Color.ToHsv().H, 0, 15);
        Assert.All(starts[..2], s => Assert.True(s.Color.ToHsv().S > 0.2, $"\"{s.Text}\" saiu em {s.Color}."));
        screen.AssertNoBindingErrors();
    }

    /// <summary>O laranja diz que o valor é novo, e a letra dos números, que é um número. Uma coisa não depende da outra.</summary>
    [AvaloniaFact]
    [Triggers("OutlineView", "Classes.changed", "Classes.number")]
    public async Task So_o_valor_novo_sai_em_laranja_e_so_os_numeros_na_letra_deles()
    {
        var kit = new FakeKit();
        var mod = Samples.Mod("AiO_P", Samples.Skills);
        kit.Mods.Add(mod);
        kit.Diffs[mod.Id] = Samples.Diff(mod, new ChangeGroup
        {
            Title = "Dano das execuções",
            Changes = [Samples.Set(Samples.Skills, "P_Eve_Execution", "Damage", 100, 150)],
            Explanation =
            [
                new OutlineNode { Key = "intensidade", Before = "100", Value = "150" },
                new OutlineNode { Key = "reação", Before = "nenhuma", Value = "queda" },
                new OutlineNode { Key = "duração", Value = "2.5" },
                new OutlineNode { Key = "limite", Before = "vazio", Value = "3" },
                new OutlineNode { Key = "alvo", Value = "inimigo" },
            ],
        });
        var shell = new ShellViewModel(new FakePlatform(_ => kit));
        using var screen = new Screen(shell);
        await shell.StartAsync();
        var mods = (ModsViewModel)shell.Page!;
        mods.Selected = mods.Items.Single();
        await Task.Yield();
        screen.Pump();

        screen.Click(screen.Find<ToggleButton>(t => t is not ToggleSwitch && AutomationProperties.GetName(t) == "Dano das execuções"));

        var (changed, same) = (Screen.ColorOf("HighlightBrush"), Screen.ColorOf("TextBrush"));
        var rows = screen.All<SelectableTextBlock>(t => t.DataContext is OutlineRow).Select(t => Screen.Drawn(t).ToList()).ToList();
        Assert.Equal(
            [("150", "Saira ExtraCondensed", changed), ("queda", "Rajdhani", changed), ("2.5", "Saira ExtraCondensed", same), ("3", "Saira ExtraCondensed", changed), ("inimigo", "Rajdhani", same)],
            rows.Select(r => (r[^1].Text, r[^1].Font, r[^1].Color)));
        // O valor de antes é julgado à parte: um deles pode ser um número e o outro, não.
        Assert.Contains(rows[0], run => run.Text.StartsWith("100", StringComparison.Ordinal) && run.Font == "Saira ExtraCondensed");
        Assert.Contains(rows[3], run => run.Text.StartsWith("vazio", StringComparison.Ordinal) && run.Font == "Rajdhani");
        screen.AssertNoBindingErrors();
    }
}

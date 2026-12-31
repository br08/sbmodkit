using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using SbModKit.App.ViewModels;
using SbModKit.App.Views;

namespace SbModKit.Tests.Interface;

/// <summary>O desenho dos mods escolhidos em Juntar Mods, antes de comparar.</summary>
public class DiagramScreenTests : IDisposable
{
    private readonly FakeKit _kit = new();
    private Screen? _screen;

    private Screen Screen => _screen!;

    public void Dispose() => _screen?.Dispose();

    private async Task<MergeViewModel> OpenAsync()
    {
        var shell = new ShellViewModel(new FakePlatform(_ => _kit));
        _screen = new Screen(shell);
        await shell.StartAsync();
        Screen.Pump();
        Screen.Click(Screen.Find<TabStripItem>(i => i.DataContext is MergeViewModel));
        return Assert.IsType<MergeViewModel>(shell.Page);
    }

    [AvaloniaFact(Timeout = 60000)]
    [Triggers("DiagramView", "Classes.joins")]
    [Triggers("MergeView", "Classes.chosen")]
    public async Task O_diagrama_mostra_os_mods_e_as_tabelas()
    {
        _kit.Mods.AddRange([Samples.Mod("Um_P", Samples.Effects, Samples.Skills), Samples.Mod("Dois_P", Samples.Skills), Samples.Mod("Tres_P", "/Game/Local/Data/CharacterTable")]);
        // Comparar extrai as tabelas; o desenho não pode chegar a isso.
        _kit.Plan = _ => throw new InvalidOperationException("O desenho comparou os mods.");
        var merge = await OpenAsync();
        Assert.Empty(Screen.All<DiagramView>(d => d.IsEffectivelyVisible));

        foreach (var candidate in merge.Candidates.ToList())
        {
            var box = Screen.Find<CheckBox>(b => b.DataContext == candidate);
            Assert.DoesNotContain("chosen", box.FindAncestorOfType<Border>()!.Classes);
            Screen.Click(box);
            Assert.Contains("chosen", box.FindAncestorOfType<Border>()!.Classes);
        }

        var diagram = merge.Diagram!;
        Assert.Equal(["Dois_P", "Tres_P", "Um_P"], diagram.Nodes.Where(n => n.IsChosen).Select(n => n.Title).Order());
        Assert.Equal(
            ["Dois_P > SkillResultTable", "Tres_P > CharacterTable", "Um_P > EffectTable", "Um_P > SkillResultTable"],
            diagram.Links.Where(l => l.From.IsChosen).Select(l => $"{l.From.Title} > {l.To.Title}").Order());
        Assert.Equal(["CharacterTable", "EffectTable", "SkillResultTable"], diagram.Links.Where(l => l.To.Title == "Pacote novo").Select(l => l.From.Title).Order());
        var disputed = Assert.Single(diagram.Nodes, n => n.IsDisputed);
        Assert.Equal(("SkillResultTable", "2 mods mexem nele"), (disputed.Title, disputed.Note));

        // O que se vê: cada nome uma vez, os mods em branco, e só a tabela disputada em laranja.
        var view = Screen.Find<DiagramView>(d => d.IsEffectivelyVisible);
        var texts = view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).ToList();
        Assert.All(diagram.Nodes, n => Assert.Single(texts, t => t.Text == n.Title));
        Assert.Equal(3, view.GetVisualDescendants().OfType<HexIcon>().Count(h => h.IsEffectivelyVisible && h.Classes.Contains("joins")));
        Assert.Equal([disputed.Note], texts.Where(t => Screen.Drawn(t).First().Color == Screen.ColorOf("WarnTextBrush")).Select(t => t.Text));
        Screen.AssertApart([.. texts]);
        Screen.Save("juntar-diagrama");
        Screen.AssertNoBindingErrors();
        Assert.Empty(_kit.Pending);
        Assert.Empty(_kit.Published);
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task O_que_nao_cabe_vira_uma_contagem()
    {
        _kit.Mods.AddRange(Enumerable.Range(1, 9).Select(i => Samples.Mod($"Mod{i}_P", Samples.Skills, $"/Game/Local/Data/Tabela{i}")));
        var merge = await OpenAsync();

        foreach (var candidate in merge.Candidates.ToList()) candidate.IsChosen = true;
        Screen.Pump();

        var nodes = merge.Diagram!.Nodes;
        Assert.Equal(6, nodes.Count(n => n.IsChosen));
        Assert.Contains(nodes, n => n.Title == "e mais 3 mods");
        // São dez arquivos: a tabela em que todos mexem vem primeiro.
        Assert.Equal("SkillResultTable", nodes.First(n => n.IsFile && n.HasIcon).Title);
        Assert.Contains(nodes, n => n.Title == "e mais 4 arquivos");
        Screen.Save("juntar-diagrama-cheio");
        Screen.Window.Width = 960;
        Screen.Window.Height = 600;
        Screen.Pump();
        Screen.Save("juntar-diagrama-cheio-960");
        Screen.AssertNoBindingErrors();
    }

    /// <summary>Desfazer a seleção desmarca todos, também os que a busca esconderia, e não tira nenhum da lista.</summary>
    [AvaloniaFact(Timeout = 60000)]
    [Triggers("MergeView", "UndoSelectionCommand")]
    public async Task Desfazer_a_selecao_desmarca_todos()
    {
        _kit.Mods.AddRange([Samples.Mod("Um_P", Samples.Effects, Samples.Skills), Samples.Mod("Dois_P", Samples.Skills), Samples.Mod("Tres_P", Samples.Skills)]);
        var merge = await OpenAsync();
        Assert.False(IsUndoSeen());

        Screen.Click(Screen.Find<CheckBox>(b => b.DataContext == merge.Candidates[0]));
        Assert.True(IsUndoSeen());
        Screen.Click(Screen.Find<CheckBox>(b => b.DataContext == merge.Candidates[1]));
        merge.Query = "Um";
        Screen.Pump();
        Assert.Equal(3, merge.Candidates.Count);
        Assert.Equal("2 mods escolhidos", merge.ChosenText);
        Screen.Save("juntar-desfazer");

        Screen.Click(Screen.Button("Desfazer seleção"));
        Assert.All(Screen.All<CheckBox>(b => b.DataContext is CandidateViewModel), b => Assert.False(b.IsChecked));
        Assert.Equal(3, merge.Candidates.Count);
        Assert.Equal("Escolha pelo menos dois mods", merge.ChosenText);
        Assert.Null(merge.Diagram);
        Assert.False(Screen.Button("Comparar").IsEffectivelyEnabled);
        Assert.False(IsUndoSeen());
        Screen.AssertNoBindingErrors();

        bool IsUndoSeen() => Screen.All<Button>(b => b.IsEffectivelyVisible).Any(b => b.Content is "Desfazer seleção");
    }
}

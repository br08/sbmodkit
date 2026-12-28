using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SbModKit.App.Services;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Merge;
using SbModKit.Workspace;

namespace SbModKit.App.ViewModels;

/// <summary>Um arquivo que mais de um mod traz, e o que acontece se eles forem juntados.</summary>
public sealed record SharedFile(string Path, string Summary, bool HasConflicts)
{
    public SharedFile(string path, MergeOutcome outcome)
        : this(new SharedAsset(path, [], outcome))
    {
    }

    public SharedFile(SharedAsset asset)
        : this(asset.GamePath, Describe(asset), asset.Outcome.Conflicts.Count > 0)
    {
    }

    public string Name => GamePath.ShortName(Path);

    private static string Describe(SharedAsset asset)
    {
        switch (asset.Content)
        {
            case ContentMatch.Identical: return "idêntico nos mods";
            case ContentMatch.Different: return "cada um tem a sua versão do arquivo";
            case ContentMatch.Unknown: return "não deu para comparar o conteúdo";
        }
        var outcome = asset.Outcome;
        var parts = new List<string>();
        if (outcome.Automatic > 0) parts.Add(Counted.Of(outcome.Automatic, "mudança se junta sozinha", "mudanças se juntam sozinhas"));
        if (outcome.Identical > 0) parts.Add(Counted.Of(outcome.Identical, "é igual nos mods", "são iguais nos mods"));
        parts.Add(outcome.Conflicts.Count == 0 ? "nenhum conflito" : Counted.Of(outcome.Conflicts.Count, "conflito", "conflitos"));
        return string.Join(", ", parts);
    }
}

/// <summary>Os mesmos mods costumam ter vários arquivos em comum; eles aparecem juntos.</summary>
public sealed partial class SharedGroup(IShell shell, IReadOnlyList<ModPackage> mods, IReadOnlyList<SharedAsset> assets) : ObservableObject
{
    private const int Visible = 6;

    /// <summary>Os de LogicMods levam a marca: eles só podem ser comparados, nunca juntados.</summary>
    public string Title { get; } = string.Join(" × ", mods.Select(m => m.Kind == ModKind.LogicMod ? $"{m.Label} (LogicMods)" : m.Label));

    public IReadOnlyList<SharedFile> Files { get; } = [.. assets.Take(Visible).Select(a => new SharedFile(a))];

    public string? More { get; } = assets.Count > Visible ? $"e mais {Counted.Of(assets.Count - Visible, "arquivo", "arquivos")}" : null;

    /// <summary>Todos os mods podem ir para um pacote e mudam valores, e não só arquivos inteiros, então um merge aproveita todos.</summary>
    public bool CanMerge { get; } = mods.All(m => m.IsMergeable)
        && assets.Any(a => a.Outcome.Accepted.Any(c => c.Change.Path.Export is not null) || a.Outcome.Conflicts.Any(c => c.Path.Export is not null));

    public string Verdict { get; } = Judge(assets, mods, PrecedenceOf(mods, assets));

    /// <summary>Por que a frase não diz qual deles vale; nulo quando diz.</summary>
    public string? Doubt { get; } = PrecedenceOf(mods, assets).Doubt is { } doubt ? $"Não dá para saber qual deles vale hoje: {doubt}." : null;

    /// <summary>Por que não há como juntar: algum dos mods fica em LogicMods. Nulo se nenhum fica.</summary>
    public string? Note { get; } = mods.Any(m => m.Kind == ModKind.LogicMod)
        ? "Os mods de LogicMods são carregados pelo UE4SS e não entram em pacotes: aqui eles só são comparados pelo conteúdo."
        : null;

    /// <summary>O mod que a frase diz para desligar, se o programa pode desligá-lo; nulo se não há um.</summary>
    private readonly ModPackage? _inTheWay = IsSettledByTurningOff(assets) && PrecedenceOf(mods, assets).Winner is { CanToggle: true } winner ? winner : null;

    public bool CanTurnOff => _inTheWay is not null;

    public string? TurnOffText => _inTheWay is null ? null : $"Desligar o {_inTheWay.Label}…";

    [RelayCommand]
    private Task MergeAsync() => shell.MergeAsync(mods);

    [RelayCommand(CanExecute = nameof(CanTurnOff))]
    private Task TurnOffAsync() => shell.ToggleModAsync(_inTheWay!, isOn: false);

    /// <summary>Cada mod tem a sua versão de arquivos que não se juntam: para ver a de outro, só desligando o que vale.</summary>
    private static bool IsSettledByTurningOff(IReadOnlyList<SharedAsset> assets) =>
        assets.SelectMany(a => a.Outcome.Conflicts).ToList() is { Count: > 0 } conflicts && conflicts.TrueForAll(c => c.Path.Export is null);

    private static Precedence PrecedenceOf(IReadOnlyList<ModPackage> mods, IReadOnlyList<SharedAsset> assets) =>
        LoadOrder.Of(mods, [.. assets.Select(a => a.GamePath)]);

    /// <summary>Diz qual deles vale hoje quando a regra medida no jogo responde (docs/tasks/F0_FERRAMENTAS.md).</summary>
    private static string Judge(IReadOnlyList<SharedAsset> assets, IReadOnlyList<ModPackage> mods, Precedence precedence)
    {
        var winner = precedence.Winner;
        var only = winner is null ? "só um deles" : $"só o {winner.Label}";
        var others = winner is null ? [] : mods.Where(m => m.Id != winner.Id).ToList();
        var conflicts = assets.SelectMany(a => a.Outcome.Conflicts).ToList();
        if (conflicts.Count == 0)
        {
            if (assets.Any(a => a.Outcome.Automatic > 0)) return $"Hoje {only} tem efeito nestes arquivos. Dá para juntar sem nenhum conflito.";
            return winner is null
                ? "Trazem exatamente o mesmo conteúdo: hoje tanto faz qual deles vale. Se você trocar um deles por outra versão, a cópia do outro pode continuar valendo."
                : $"Trazem exatamente o mesmo conteúdo: hoje tanto faz qual deles vale. Se você trocar {(others.Count == 1 ? $"o {others[0].Label}" : "outro deles")} por outra versão, a cópia do {winner.Label} continua valendo.";
        }
        if (conflicts.Any(c => c.Path.Export is not null))
        {
            return $"Hoje {only} tem efeito nestes arquivos. Dá para juntar decidindo {Counted.Of(conflicts.Count, "conflito", "conflitos")}.";
        }
        var unknown = assets.Any(a => a.Content == ContentMatch.Unknown);
        if (winner is null)
        {
            return unknown
                ? "Só a versão de um deles aparece no jogo, e não deu para comparar o conteúdo de todos os arquivos. Para escolher qual vale, desligue o outro."
                : "Só a versão de um deles aparece no jogo. Para escolher qual, desligue o outro.";
        }
        return $"Hoje aparece a versão do {winner.Label}{(unknown ? ", e não deu para comparar o conteúdo de todos os arquivos" : "")}. "
            + (others.Count == 1 ? $"Para usar a do {others[0].Label}, desligue o {winner.Label}." : $"Para usar a de outro, desligue o {winner.Label}.");
    }
}

/// <summary>A matriz de sobreposição: que arquivos mais de um mod ligado traz, e de que mods.</summary>
public sealed partial class SharedViewModel(IShell shell, IModKit kit) : PageViewModel(shell, kit)
{
    public override string Title => "Arquivos em comum";

    public ObservableCollection<SharedGroup> Groups { get; } = [];

    [ObservableProperty]
    public partial string Summary { get; set; } = "";

    protected override Task<bool> LoadAsync(bool refresh) => Shell.RunAsync("Comparando os mods que trazem os mesmos arquivos…", async cancellation =>
    {
        if (refresh) await Kit.ScanAsync(true, cancellation);
        var report = await Kit.FindSharedAsync(cancellation);
        var mods = report.Mods.ToDictionary(m => m.Id, StringComparer.OrdinalIgnoreCase);
        var groups = report.Assets.GroupBy(a => string.Join('|', a.Mods.Order(StringComparer.OrdinalIgnoreCase)), StringComparer.OrdinalIgnoreCase)
            .Select(g => new SharedGroup(Shell, [.. g.First().Mods.Select(m => mods[m])], [.. g]))
            .OrderByDescending(g => g.CanMerge);
        Groups.Clear();
        foreach (var group in groups) Groups.Add(group);
        Summary = Groups.Count == 0
            ? "Nenhum arquivo é trazido por mais de um mod ligado."
            : $"{Counted.Of(report.Assets.Count, "arquivo é trazido", "arquivos são trazidos")} por mais de um mod. Em cada um deles, o jogo usa só a versão de um dos mods e ignora as outras: {LoadOrder.Rule}.";
    });
}

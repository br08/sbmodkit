using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SbModKit.App.Services;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Diff;
using SbModKit.Edit;
using SbModKit.Workspace;

namespace SbModKit.App.ViewModels;

/// <summary>O que um mod muda, em grupos que dá para ligar e desligar.</summary>
public sealed partial class ModDetailViewModel : ObservableObject
{
    private readonly IShell _shell;
    private readonly IModKit _kit;
    private readonly CancellationTokenSource _stop = new();

    /// <summary>Vários grupos estão mudando de uma vez; a conta é feita só no fim.</summary>
    private bool _isChangingAll;

    public ModDetailViewModel(IShell shell, IModKit kit, ModItem item)
    {
        _shell = shell;
        _kit = kit;
        Item = item;
        PackageName = Edit.PackageName.ForEdit(item.Mod.Name);
        Warnings.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasWarnings));
            OnPropertyChanged(nameof(WarningsHeader));
        };
        foreach (var warning in item.Warnings) Warnings.Add(warning);
    }

    [ObservableProperty]
    public partial ModItem Item { get; set; }

    public string FilesHeader => $"Arquivos que o mod traz ({Item.Mod.Assets.Count})";

    public string FilesText => string.Join('\n', Item.Mod.Assets.Select(a => $"{a.GamePath}  ·  {a.AssetClass}").Order(StringComparer.OrdinalIgnoreCase));

    public bool HasFiles => Item.Mod.Assets.Count > 0;

    public ObservableCollection<GroupViewModel> Groups { get; } = [];

    /// <summary>Ficam recolhidos: num mod com muitas células malformadas, eles tomariam a tela.</summary>
    public ObservableCollection<string> Warnings { get; } = [];

    public bool HasWarnings => Warnings.Count > 0;

    public string WarningsHeader => Counted.Of(Warnings.Count, "aviso sobre os arquivos do mod", "avisos sobre os arquivos do mod");

    /// <summary>O que sai junto com o que foi desligado, com o motivo.</summary>
    public ObservableCollection<string> Dependents { get; } = [];

    [ObservableProperty]
    public partial bool HasDependents { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial string? Error { get; set; }

    /// <summary>Dá para gerar uma versão editada deste mod.</summary>
    [ObservableProperty]
    public partial bool CanEdit { get; set; }

    [ObservableProperty]
    public partial string Summary { get; set; } = "";

    /// <summary>Há algo desligado ou trocado.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GenerateCommand), nameof(UndoAllCommand))]
    public partial bool HasEdits { get; set; }

    [ObservableProperty]
    public partial string PackageName { get; set; }

    /// <summary>Outro mod foi aberto no lugar deste.</summary>
    public void Stop() => _stop.Cancel();

    public async Task LoadAsync()
    {
        if (!Item.Mod.IsMergeable)
        {
            Summary = "Este tipo de mod aparece aqui só para você saber que está instalado. O programa não compara nem edita o que ele faz.";
            return;
        }
        IsLoading = true;
        try
        {
            var result = await _kit.DiffAsync(Item.Mod, _stop.Token);
            foreach (var warning in result.Diff.Assets.SelectMany(a => a.Warnings.Select(w => $"{GamePath.ShortName(a.GamePath)}: {w}"))) Warnings.Add(warning);
            for (var i = 0; i < result.Groups.Count; i++) Groups.Add(new GroupViewModel(i + 1, result.Groups[i], Recalculate, Summarize));
            CanEdit = Groups.Count > 0;
            Recalculate();
        }
        catch (Exception) when (_stop.IsCancellationRequested)
        {
            // Ninguém está mais olhando para este mod.
        }
        catch (Exception e) when (e.IsForUser())
        {
            Error = e.Message;
        }
        catch (Exception e)
        {
            _shell.Fail(e);
        }
        finally
        {
            IsLoading = false;
        }
    }

    /// <summary>Um grupo foi ligado ou desligado: refaz a lista do que sai junto.</summary>
    private void Recalculate()
    {
        if (_isChangingAll) return;
        var dependents = _kit.FindDependents([.. ChangesWhere(isOn: true)], [.. ChangesWhere(isOn: false)]);
        Dependents.Clear();
        foreach (var dependent in dependents) Dependents.Add($"{ChangeText.Address(dependent.Change.Path)}: {dependent.Reason}");
        HasDependents = Dependents.Count > 0;
        var undone = dependents.Select(d => d.Change).ToHashSet<Change>(ReferenceEqualityComparer.Instance);
        foreach (var group in Groups) group.Undone = group.IsOn ? group.Group.Changes.Count(undone.Contains) : 0;
        Summarize();
    }

    private void Summarize()
    {
        var off = ChangesWhere(isOn: false).Count();
        var undone = Groups.Sum(g => g.Undone);
        var edited = EditedChanges.Count();
        HasEdits = off + edited > 0;
        if (Groups.Count == 0)
        {
            Summary = "Este mod não muda nada em relação ao jogo atual.";
            return;
        }
        var parts = new List<string> { Counted.Of(ChangesWhere(isOn: true).Count() - undone, "mudança ligada", "mudanças ligadas") };
        if (off > 0) parts.Add(Counted.Of(off, "desligada", "desligadas"));
        if (undone > 0) parts.Add(undone == 1 ? "1 sai junto" : $"{undone} saem junto");
        if (edited > 0) parts.Add(Counted.Of(edited, "valor trocado", "valores trocados"));
        Summary = string.Join(", ", parts);
    }

    private IEnumerable<Change> ChangesWhere(bool isOn) => Groups.Where(g => g.IsOn == isOn).SelectMany(g => g.Group.Changes);

    private IEnumerable<ChangeViewModel> EditedChanges => Groups.Where(g => g.IsOn).SelectMany(g => g.Changes).Where(c => c.IsEdited);

    /// <summary>Volta ao mod como o autor fez.</summary>
    [RelayCommand(CanExecute = nameof(HasEdits))]
    private void UndoAll()
    {
        _isChangingAll = true;
        foreach (var group in Groups)
        {
            group.IsOn = true;
            foreach (var change in group.Changes) change.Reset();
        }
        _isChangingAll = false;
        Recalculate();
    }

    [RelayCommand(CanExecute = nameof(HasEdits))]
    private Task GenerateAsync() => _shell.RunAsync("Gerando o pacote e conferindo o resultado…", async cancellation =>
    {
        var request = new EditRequest
        {
            Off = [.. ChangesWhere(isOn: false).Select(c => c.Id)],
            Set = [.. EditedChanges.Select(c => $"{c.Change.Id}={c.Text}")],
        };
        var built = await _kit.EditAsync(Item.Mod, request, PackageName, cancellation);
        _shell.Refresh();
        await _shell.InstallAsync(built.Directory);
    });
}

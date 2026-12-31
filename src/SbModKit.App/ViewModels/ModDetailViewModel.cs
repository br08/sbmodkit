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
        Rename = RenameOf(item.Mod);
        PackageName = Edit.PackageName.ForEdit(item.Mod.Name);
        Warnings.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasWarnings));
            OnPropertyChanged(nameof(WarningsHeader));
        };
        foreach (var warning in item.Warnings) Warnings.Add(warning);
    }

    /// <summary>O idioma em que os textos daqui foram escritos.</summary>
    public Language Language { get; } = Language.Current;

    /// <summary>O mod mudou de lugar: os avisos da varredura são outros, e os da comparação continuam.</summary>
    partial void OnItemChanged(ModItem oldValue, ModItem newValue)
    {
        OnPropertyChanged(nameof(ConfigFiles));
        OnPropertyChanged(nameof(HasConfig));
        OnPropertyChanged(nameof(KeysText));
        Keyboard = KeyboardViewModel.Of(newValue.Mod.Config, newValue.OtherKeys);
        ShowAsItIs();
        if (oldValue is null) return;
        Rename = RenameOf(newValue.Mod);
        foreach (var warning in oldValue.Warnings) Warnings.Remove(warning);
        for (var i = 0; i < newValue.Warnings.Count; i++) Warnings.Insert(i, newValue.Warnings[i]);
    }

    /// <summary>
    /// A chave do mod. Mudá-la liga ou desliga o mod na hora ou, se há o que avisar, abre a confirmação, e ela fica onde o
    /// usuário a pôs enquanto a janela está aberta. Se nada muda, ela volta para como o mod está.
    /// </summary>
    public bool IsOn
    {
        get => _asked ?? Item.Mod.Enabled;
        set
        {
            if (value == IsOn) return;
            _asked = value;
            OnPropertyChanged();
            _ = _shell.ToggleModAsync(Item.Mod, value, ShowAsItIs);
        }
    }

    /// <summary>O que o usuário pediu na chave e ainda não aconteceu; nulo se nada.</summary>
    private bool? _asked;

    private void ShowAsItIs()
    {
        _asked = null;
        OnPropertyChanged(nameof(IsOn));
    }

    /// <summary>Para um mod de <c>~mods_disabled</c> que o jogo ainda carrega: a chave já está em Desligado.</summary>
    [RelayCommand]
    private Task TurnOffForGoodAsync() => _shell.ToggleModAsync(Item.Mod, isOn: false);

    /// <summary>De um resultado de junção, volta aos mods de que ele foi feito.</summary>
    [RelayCommand]
    private Task UndoMergeAsync() => _shell.UndoMergeAsync(Item.Mod);

    /// <summary>Abre aqui mesmo um dos mods de que ele foi feito.</summary>
    [RelayCommand]
    private Task ShowSourceAsync(ModPackage mod) => _shell.ShowModAsync(mod);

    /// <summary>Tira da lista um mod que só foi aberto de um arquivo. O que foi desligado ou trocado nele se perde.</summary>
    [RelayCommand]
    private Task CloseAsync() => _shell.CloseModAsync(Item.Mod);

    /// <summary>A pasta em que o mod está agora, ligado ou desligado.</summary>
    [RelayCommand]
    private Task ShowFolderAsync() => _shell.ShowFolderAsync(Item.Mod.Folder);

    /// <summary>Tira o mod do jogo de vez, depois de o usuário ver o plano e confirmar.</summary>
    [RelayCommand]
    private Task DeleteAsync() => _shell.DeleteModAsync(Item.Mod);

    [ObservableProperty]
    public partial ModItem Item { get; set; }

    [ObservableProperty]
    public partial RenameViewModel Rename { get; set; }

    private RenameViewModel RenameOf(ModPackage mod) => new(_shell, mod.Name, mod.Title, mod.CustomName, mod.PageName);

    public string FilesHeader => Tr($"Files in the mod ({Item.Mod.Assets.Count})");

    public string FilesText => string.Join('\n', Item.Mod.Assets.Select(a => $"{a.GamePath}  ·  {AssetClassText.Of(a.AssetClass)}").Order(StringComparer.OrdinalIgnoreCase));

    public bool HasFiles => Item.Mod.Assets.Count > 0;

    /// <summary>Os arquivos de configuração de um script, com as configurações de cada um.</summary>
    public IReadOnlyList<ScriptFileItem> ConfigFiles => ScriptFileItem.Of(Item.Mod.Config);

    public bool HasConfig => Item.Mod.Config is { Settings.Count: > 0 };

    /// <summary>As teclas do script, num teclado e numa lista; nulo se ele não usa nenhuma.</summary>
    [ObservableProperty]
    public partial KeyboardViewModel? Keyboard { get; private set; }

    /// <summary>"Teclas: F9, Page Up e F10", para quem ouve a tela, em vez de cada tecla do desenho; nulo se o script não usa nenhuma.</summary>
    public string? KeysText => Item.Mod.Config is { Keys.Count: > 0 } config ? Tr($"Keys: {ScriptText.KeysOf(config)}.") : null;

    public ObservableCollection<GroupViewModel> Groups { get; } = [];

    public bool HasGroups => Groups.Count > 0;

    /// <summary>"28 grupos, 1.032 mudanças".</summary>
    public string GroupsNote => $"{Plural(Groups.Count, "{0} group", "{0} groups")}, {Plural(Groups.Sum(g => g.Group.Changes.Count), "{0} change", "{0} changes")}";

    /// <summary>O último grupo aberto, que uma janela larga mostra ao lado da lista; nulo enquanto nenhum foi.</summary>
    [ObservableProperty]
    public partial GroupViewModel? Shown { get; private set; }

    partial void OnShownChanged(GroupViewModel? oldValue, GroupViewModel? newValue)
    {
        oldValue?.IsShown = false;
        newValue?.IsShown = true;
    }

    /// <summary>Numa janela larga, só cabe um grupo aberto: os outros fecham.</summary>
    public void ShowOnly(GroupViewModel group)
    {
        foreach (var other in Groups.Where(g => g != group)) other.IsOpen = false;
        group.IsOpen = true;
        Shown = group;
    }

    private GroupViewModel Watched(GroupViewModel group)
    {
        group.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(GroupViewModel.IsOpen) && group.IsOpen) Shown = group;
        };
        return group;
    }

    /// <summary>Ficam recolhidos: num mod com muitas células malformadas, eles tomariam a tela.</summary>
    public ObservableCollection<string> Warnings { get; } = [];

    public bool HasWarnings => Warnings.Count > 0;

    public string WarningsHeader => Plural(Warnings.Count, "{0} warning about the mod's files", "{0} warnings about the mod's files");

    /// <summary>O que sai junto com o que foi desligado, com o motivo.</summary>
    public ObservableCollection<string> Dependents { get; } = [];

    [ObservableProperty]
    public partial bool HasDependents { get; set; }

    /// <summary>As células malformadas do mod, que o pacote conserta; nulo se ele não traz nenhuma.</summary>
    [ObservableProperty]
    public partial FixedCellsViewModel? Fixes { get; set; }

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
    public partial bool HasEdits { get; set; }

    [ObservableProperty]
    public partial string PackageName { get; set; }

    /// <summary>Outro mod foi aberto no lugar deste.</summary>
    public void Stop() => _stop.Cancel();

    public async Task LoadAsync()
    {
        if (!Item.Mod.IsMergeable)
        {
            Summary = Item.Mod.Config switch
            {
                { Settings.Count: > 0 } => Tr("What a script does can't be compared or edited. Below are the settings that the author lets you change, read without running the script, and the keys that it uses."),
                { Keys.Count: > 0 } => Tr("What a script does can't be compared or edited. This one has no settings to change; below are the keys that it uses."),
                _ => Tr("This type of mod is here just so you know that it's installed. What it does can't be compared or edited."),
            };
            return;
        }
        IsLoading = true;
        try
        {
            var result = await _kit.DiffAsync(Item.Mod, _stop.Token);
            foreach (var warning in result.Diff.Assets.SelectMany(a => a.Warnings.Select(w => $"{GamePath.ShortName(a.GamePath)}: {w}"))) Warnings.Add(warning);
            for (var i = 0; i < result.Groups.Count; i++) Groups.Add(Watched(new GroupViewModel(i + 1, result.Groups[i], Recalculate, Summarize)));
            if (result.Diff.FixedCells.Any()) Fixes = new FixedCellsViewModel(result.Diff.FixedCells.Select(f => ((string?)null, f)), isOn: true, Summarize);
            CanEdit = HasGroups;
            OnPropertyChanged(nameof(HasGroups));
            OnPropertyChanged(nameof(GroupsNote));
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

    /// <summary>Este é o mesmo mod, lido em outro idioma: continua com o que estava desligado, trocado, digitado e aberto.</summary>
    public void ContinueFrom(ModDetailViewModel before)
    {
        Rename = before.Rename;
        PackageName = before.PackageName;
        // O aviso não depende do idioma: se é o mesmo, o aceite dado para ele continua valendo.
        Replaces = before.Replaces && Clash == before.Clash;
        _isChangingAll = true;
        if (before.Fixes is { IsOn: false }) Fixes?.IsOn = false;
        var groups = before.Groups.ToDictionary(g => g.Group.Changes[0].Id);
        foreach (var group in Groups)
        {
            if (groups.TryGetValue(group.Group.Changes[0].Id, out var same)) group.ContinueFrom(same);
        }
        Shown = Groups.FirstOrDefault(g => g.Group.Changes[0].Id == before.Shown?.Group.Changes[0].Id);
        _isChangingAll = false;
        Recalculate();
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
        GenerateCommand.NotifyCanExecuteChanged();
        UndoAllCommand.NotifyCanExecuteChanged();
        if (Groups.Count == 0)
        {
            Summary = Tr("This mod changes nothing compared to the current game.");
            return;
        }
        var parts = new List<string> { Plural(ChangesWhere(isOn: true).Count() - undone, "{0} change on", "{0} changes on") };
        if (off > 0) parts.Add(Plural(off, "{0} off##changes", "{0} off##changes"));
        if (undone > 0) parts.Add(Plural(undone, "1 undone too", "{0} undone too"));
        if (edited > 0) parts.Add(Plural(edited, "{0} value replaced", "{0} values replaced"));
        if (Fixes is { IsOn: true }) parts.Add(Plural(Fixes.Count, "{0} repaired cell", "{0} repaired cells"));
        Summary = string.Join(", ", parts);
    }

    private IEnumerable<Change> ChangesWhere(bool isOn) => Groups.Where(g => g.IsOn == isOn).SelectMany(g => g.Group.Changes);

    private IEnumerable<ChangeViewModel> EditedChanges => Groups.Where(g => g.IsOn).SelectMany(g => g.Changes).Where(c => c.IsEdited);

    private bool CanUndoAll => HasEdits || Fixes is { IsOn: false };

    /// <summary>Volta ao mod como o autor fez, com o conserto ligado.</summary>
    [RelayCommand(CanExecute = nameof(CanUndoAll))]
    private void UndoAll()
    {
        _isChangingAll = true;
        Fixes?.IsOn = true;
        foreach (var group in Groups)
        {
            group.IsOn = true;
            foreach (var change in group.Changes) change.Reset();
        }
        _isChangingAll = false;
        Recalculate();
    }

    /// <summary>
    /// O que já está na pasta de saída com o nome do pacote e não é uma edição deste mod; nulo se nada. Gerar só passa
    /// por cima disso com <see cref="Replaces"/>.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasClash))]
    [NotifyCanExecuteChangedFor(nameof(GenerateCommand))]
    public partial Message? Clash { get; set; }

    public bool HasClash => Clash is not null;

    /// <summary>O usuário aceitou passar por cima do pacote que já tem este nome.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GenerateCommand))]
    public partial bool Replaces { get; set; }

    partial void OnPackageNameChanged(string value) => CheckClash();

    /// <summary>Confere o nome de novo; um aceite dado para outro nome não vale para este.</summary>
    /// <returns>Verdadeiro se o aviso mudou.</returns>
    public bool CheckClash()
    {
        var clash = ClashText.Of(_kit.FindPackageClash(PackageName, PackageKind.Edit, [Item.Mod.Id]), _kit.Names);
        if (clash == Clash) return false;
        Clash = clash;
        Replaces = false;
        return true;
    }

    /// <summary>Sem nada desligado nem trocado, ainda vale gerar o mod só com as células malformadas consertadas.</summary>
    private bool CanGenerate => (HasEdits || Fixes is { IsOn: true }) && (!HasClash || Replaces);

    [RelayCommand(CanExecute = nameof(CanGenerate))]
    private Task GenerateAsync() => _shell.RunAsync(Tr("Building the package and checking the result…"), async cancellation =>
    {
        // A pasta de saída pode ter mudado desde que o nome foi digitado: um aviso novo pede um aceite novo.
        if (CheckClash() && HasClash) return;
        var request = new EditRequest
        {
            Off = [.. ChangesWhere(isOn: false).Select(c => c.Id)],
            Set = [.. EditedChanges.Select(c => $"{c.Change.Id}={c.Text}")],
            KeepBrokenJson = Fixes is { IsOn: false },
        };
        // Nada foi gravado ainda: o pacote só vai para a pasta de saída se o usuário confirmar a instalação.
        await _shell.InstallAsync(await _kit.EditAsync(Item.Mod, request, PackageName, Replaces, cancellation));
    });
}

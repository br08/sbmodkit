using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SbModKit.App.Services;
using SbModKit.Core.Domain;

namespace SbModKit.App.ViewModels;

/// <summary>Um arquivo baixado numa lista.</summary>
public sealed record DownloadItem(InspectedDownload Inspected)
{
    private Download Download => Inspected.Download;

    /// <summary>O nome do mod na página do Nexus ou, se ela não é conhecida, o do arquivo sem a parte que o site acrescenta.</summary>
    public string Title => Download.Archive.PageName ?? Download.Title;

    /// <summary>O nome do arquivo sem a parte que o site acrescenta, embaixo do da página; nulo se o de cima já é ele.</summary>
    public string? FileTitle => Download.Archive.PageName is null || Download.Title.Equals(Title, StringComparison.OrdinalIgnoreCase) ? null : Download.Title;

    public string FileName => Path.GetFileName(Download.File);

    /// <summary>O nome inteiro, que a lista corta se é longo, e o do arquivo.</summary>
    public string Tip => Download.Archive.PageName is null ? FileName : $"{Title}\n{FileName}";

    public string Subtitle => string.Join(" · ", new[]
    {
        Inspected.Mods.Count > 0 ? DownloadText.ContentsOf(Inspected) : null,
        Download.Archive.PublishedAt is { } date ? $"de {date:dd/MM/yyyy}" : null,
        DownloadText.SizeOf(Download.Size),
    }.OfType<string>());

    /// <summary>A situação, curta o bastante para a lista; nula se não há nada instalado.</summary>
    public string? State => Inspected.Status switch
    {
        DownloadStatus.Installed => DownloadText.StateOf(Inspected),
        DownloadStatus.Partial when Inspected.Mods.Count(m => m.IsInstalled) is > 0 and var installed => $"{installed} de {Inspected.Mods.Count} {(installed == 1 ? "instalado" : "instalados")}",
        DownloadStatus.Partial => "instalado com outro conteúdo",
        DownloadStatus.NoMods => "sem mods",
        _ => null,
    };

    public bool HasRivals => Inspected.Rivals.Count > 0;

    public bool HasSharedKeys => Inspected.SharedKeys.Count > 0;

    public bool IsUnreadable => Inspected.Status == DownloadStatus.Unreadable;

    /// <summary>O trecho está no nome da página, no do download ou no de um dos mods dele.</summary>
    public bool Matches(string query) =>
        Title.Contains(query, StringComparison.OrdinalIgnoreCase) || FileName.Contains(query, StringComparison.OrdinalIgnoreCase) || Inspected.Mods.Any(m => m.Mod.Id.Contains(query, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Um dos mods de um arquivo baixado.</summary>
public sealed partial class DownloadedModItem(IShell shell, InspectedMod inspected) : ObservableObject
{
    private readonly ModPackage _mod = inspected.Mod;

    /// <summary>O nome do arquivo: o da página é o do download inteiro, e está no alto da tela.</summary>
    public string Name => _mod.Name;

    /// <summary>O caminho dentro do arquivo, que distingue dois mods de mesmo nome; nulo se não diz mais que o nome.</summary>
    public string? Location => _mod.Id.Contains('/') ? _mod.Id : null;

    public string Summary => string.Join(" · ", new[] { new ModItem(_mod).Kind, _mod.Detail }.OfType<string>());

    public string State => DownloadText.StateOf(inspected.State);

    /// <summary>Há na instalação um mod com este nome, mas não é este, ou é este com outra configuração.</summary>
    public bool IsDifferent => inspected.State is InstallState.Different or InstallState.OtherSettings;

    /// <summary>O programa pode instalá-lo como está.</summary>
    public bool CanInstall => inspected.Obstacle is null;

    /// <summary>O usuário marcou este, num download com mais de um mod.</summary>
    [ObservableProperty]
    public partial bool IsChosen { get; set; }

    /// <summary>Por que não dá para instalá-lo; nulo se dá, ou se a situação dele já o diz.</summary>
    public string? Obstacle => inspected.State is InstallState.Installed or InstallState.OtherSettings || CanTurnOn || inspected.Obstacle is not { } obstacle ? null : $"O {Name} {obstacle}";

    /// <summary>Já está instalado, só que desligado: ligá-lo é o que falta.</summary>
    public bool CanTurnOn => inspected is { State: InstallState.Disabled, Installed.CanToggle: true };

    [RelayCommand]
    private Task TurnOnAsync() => shell.ToggleModAsync(inspected.Installed!, true);

    public string Id => _mod.Id;

    public string? Difference => inspected.State switch
    {
        InstallState.Different => $"O {inspected.Installed!.Label} que está instalado tem outro conteúdo: é outra versão, ou é esta com algum arquivo mudado.",
        InstallState.OtherSettings => $"O {inspected.Installed!.Label} que está instalado tem os mesmos arquivos; {ScriptText.ChangesOf(inspected.Changes)}. O programa não o instala por cima, porque trocaria esses valores pelos do download."
            + string.Concat(inspected.Changes.Select(c => $"\n    {c.Text}")),
        _ => null,
    };

    /// <summary>"Teclas: F6 e F7."; nulo se ele não usa nenhuma.</summary>
    public string? Keys => _mod.Config is { Keys.Count: > 0 } config ? $"Teclas: {ScriptText.KeysOf(config)}." : null;

    /// <summary>As teclas dele que um mod ligado também usa, uma por linha; nulo se não há nenhuma.</summary>
    public string? SharedKeys => inspected.SharedKeys.Count == 0 ? null : string.Join('\n', inspected.SharedKeys.Select(s => $"A tecla {ScriptText.SharedOf(s)}."));

    /// <summary>"13 configurações em CharacterLight.cfg"; nulo se ele não tem nenhuma.</summary>
    public string? ConfigHeader => _mod.Config is { Settings.Count: > 0 } config ? ScriptText.SummaryOf(config) : null;

    public string ConfigText => _mod.Config is { } config ? ScriptFileItem.TextOf(config) : "";

    [ObservableProperty]
    public partial bool IsConfigOpen { get; set; }

    /// <summary>Os mods ligados que trazem algum dos arquivos dele, um por linha; nulo se não há nenhum.</summary>
    public string? Rivals => inspected.Rivals.Count == 0 ? null
        : string.Join('\n', inspected.Rivals.Select(r => $"{Counted.Of(r.Count, "arquivo", "arquivos")} em comum com o {r.Mod.Label}, que está ligado."));

    public string? Siblings => inspected.Siblings.Count == 0 ? null
        : $"Neste download, {DownloadText.NamesOf(inspected.Siblings, samePage: true)} também {(inspected.Siblings.Count == 1 ? "traz" : "trazem")} arquivos dele.";

    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    /// <summary>De um mod em pak, o que importa são os arquivos do jogo que ele traz; dos outros, os próprios arquivos.</summary>
    private IReadOnlyList<string> Files => _mod.Assets.Count > 0 ? [.. _mod.Assets.Select(a => $"{a.GamePath}  ·  {a.AssetClass}").Order(StringComparer.OrdinalIgnoreCase)] : _mod.Files;

    public string FilesHeader => Counted.Of(_mod.Assets.Count > 0 ? _mod.Assets.Count : _mod.Files.Count, "arquivo", "arquivos");

    public string FilesText => string.Join('\n', Files);

    /// <summary>Dá para comparar com o jogo e gerar uma versão editada dele.</summary>
    public bool CanShow => _mod.IsMergeable;

    /// <summary>Um que já está instalado é mostrado onde está, com o que vale hoje em cada arquivo dele.</summary>
    [RelayCommand]
    private Task ShowAsync() => shell.ShowModAsync(inspected.IsInstalled ? inspected.Installed! : _mod);
}

/// <summary>O que há dentro de um arquivo baixado.</summary>
public sealed partial class DownloadDetailViewModel : ObservableObject
{
    private readonly IShell _shell;

    public DownloadDetailViewModel(IShell shell, DownloadItem item)
    {
        _shell = shell;
        Item = item;
        Mods = [.. item.Inspected.Mods.Select(m => new DownloadedModItem(shell, m))];
        foreach (var mod in Mods)
        {
            mod.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(DownloadedModItem.IsChosen)) return;
                OnPropertyChanged(nameof(InstallText));
                OnPropertyChanged(nameof(ChoosesAll));
                InstallCommand.NotifyCanExecuteChanged();
            };
        }
    }

    public DownloadItem Item { get; }

    private Download Download => Item.Inspected.Download;

    public string Facts => string.Join(" · ", new[]
    {
        DownloadText.SizeOf(Download.Size),
        Download.Archive.PublishedAt is { } published ? $"publicado em {published:dd/MM/yyyy}" : null,
        $"baixado em {Download.SavedAt.ToLocalTime():dd/MM/yyyy}",
        Download.Archive.NexusId is { } id ? $"mod {id} do Nexus" : null,
    }.OfType<string>());

    /// <summary>"Nenhum instalado."; nulo se não há mais de um mod: a situação de um só já está no cartão dele.</summary>
    public string? State => Item.Inspected.Mods.Count > 1 && DownloadText.StateOf(Item.Inspected) is var state ? $"{char.ToUpperInvariant(state[0])}{state[1..]}." : null;

    /// <summary>Há algum mod que o programa pode instalar.</summary>
    public bool CanInstall => Mods.Any(m => m.CanInstall);

    /// <summary>Com mais de um mod no download, o usuário marca os que quer: muitos trazem versões do mesmo traje, e só uma vale.</summary>
    public bool Chooses => CanInstall && Mods.Count > 1;

    /// <summary>Todos os que dá para instalar estão marcados.</summary>
    public bool ChoosesAll
    {
        get => CanInstall && Mods.Where(m => m.CanInstall).All(m => m.IsChosen);
        set
        {
            foreach (var mod in Mods.Where(m => m.CanInstall)) mod.IsChosen = value;
        }
    }

    private IReadOnlyList<DownloadedModItem> Chosen => [.. Mods.Where(m => m.CanInstall && (m.IsChosen || !Chooses))];

    public string InstallText => !Chooses ? "Instalar…" : Chosen.Count == 0 ? "Instalar os marcados…" : $"Instalar {Counted.Of(Chosen.Count, "marcado", "marcados")}…";

    private bool HasChosen => Chosen.Count > 0;

    [RelayCommand(CanExecute = nameof(HasChosen))]
    private Task InstallAsync() => _shell.InstallDownloadAsync(Download.File, [.. Chosen.Select(m => m.Id)]);

    /// <summary>Para onde vai o que dá para instalar; nulo se não há nada.</summary>
    public string? Destinations => Item.Inspected.Mods.Where(m => m.Obstacle is null).Select(m => m.Mod.Kind).Distinct().Select(k => DownloadText.DestinationOf(k)).Distinct().ToList() is { Count: > 0 } places
        ? $"Ao instalar, {string.Join("; ", places)}."
        : null;

    public string? Problem => Download.Problem is { } problem ? $"Não deu para ler: {problem}" : null;

    public string? Note => Download.Note is { } note ? $"Não traz nenhum mod: {note}" : null;

    /// <summary>O que a disputa por um arquivo quer dizer; nulo se nenhum mod dele disputa nada.</summary>
    public string? RivalsNote => Item.HasRivals
        ? $"Em cada arquivo em comum, o jogo usa só a versão de um dos mods: {LoadOrder.Rule}."
        : null;

    public IReadOnlyList<DownloadedModItem> Mods { get; }

    /// <summary>Outro arquivo compactado dentro deste; nulo se não há, ou se a <see cref="Note"/> já fala dele.</summary>
    public string? Inner => Mods.Count > 0 && Download.Others.FirstOrDefault(f => f.IsArchive) is { } inner
        ? $"{inner.Name} é outro arquivo compactado, e o programa não olhou o que há dentro dele. Para ver, extraia-o para a pasta de downloads."
        : null;

    public bool HasOthers => Download.Others.Count > 0;

    public string OthersHeader => Mods.Count == 0 ? $"Arquivos dentro dele ({Download.Others.Count})" : $"Outros arquivos, que não são parte de nenhum mod ({Download.Others.Count})";

    public string OthersText => string.Join('\n', Download.Others.Select(f => $"{f.Path}  ·  {DownloadText.SizeOf(f.Size)}"));
}

/// <summary>O que há em cada arquivo baixado, e a instalação dele.</summary>
public sealed partial class DownloadsViewModel(IShell shell, IModKit kit) : PageViewModel(shell, kit)
{
    private List<DownloadItem> _all = [];

    public override string Title => "Downloads";

    public IReadOnlyList<string> Filters { get; } =
        ["Todos", "Não instalados", "Instalados em parte, ou com outro conteúdo", "Instalados", "Com arquivos que um mod ligado também traz", "Sem mods, ou que não deu para ler"];

    [ObservableProperty]
    public partial int Filter { get; set; }

    [ObservableProperty]
    public partial string Query { get; set; } = "";

    public ObservableCollection<DownloadItem> Items { get; } = [];

    [ObservableProperty]
    public partial DownloadItem? Selected { get; set; }

    /// <summary>O download aberto. Continua na tela quando um filtro o tira da lista.</summary>
    [ObservableProperty]
    public partial DownloadDetailViewModel? Detail { get; set; }

    [ObservableProperty]
    public partial string Summary { get; set; } = "";

    /// <summary>O que há na pasta e não é um arquivo compactado; nulo se não há nada.</summary>
    [ObservableProperty]
    public partial string? Ignored { get; set; }

    /// <summary>Não se sabe onde ficam os downloads: o usuário tem de dizer.</summary>
    [ObservableProperty]
    public partial bool NeedsFolder { get; set; }

    protected override Task<bool> LoadAsync(bool refresh)
    {
        NeedsFolder = Kit.DownloadsFolder is null;
        if (NeedsFolder)
        {
            Show(new DownloadReport("", [], []));
            return Task.FromResult(true);
        }
        return Shell.RunAsync("Olhando dentro dos arquivos baixados…", async cancellation => Show(await Kit.FindDownloadsAsync(refresh, cancellation)));
    }

    private void Show(DownloadReport report)
    {
        // Quem acabou de baixar algo quer ver isso primeiro.
        _all = [.. report.Downloads.OrderByDescending(d => d.Download.SavedAt).ThenBy(d => d.Download.Archive.PageName ?? d.Download.Title, StringComparer.OrdinalIgnoreCase).Select(d => new DownloadItem(d))];
        var absent = _all.Count(d => d.Inspected.Status == DownloadStatus.Absent);
        var unreadable = _all.Count(d => d.IsUnreadable);
        Summary = NeedsFolder ? "" : $"{Counted.Of(_all.Count, "arquivo", "arquivos")} em {report.Folder}"
            + (absent == 0 ? "" : $"; {Counted.Of(absent, "não instalado", "não instalados")}")
            + (unreadable == 0 ? "" : $"; {unreadable} que não deu para ler");
        Ignored = report.Ignored.Count == 0 ? null : $"O programa não olhou, porque não são zip, 7z nem rar: {string.Join(", ", report.Ignored)}";
        var open = _all.Find(d => d.FileName == Detail?.Item.FileName);
        Detail = open is null ? null : new DownloadDetailViewModel(Shell, open);
        Apply();
    }

    partial void OnQueryChanged(string value) => Apply();

    partial void OnFilterChanged(int value) => Apply();

    private void Apply()
    {
        Items.Clear();
        foreach (var item in _all.Where(d => d.Matches(Query.Trim()) && IsIn(d))) Items.Add(item);
        Selected = Items.FirstOrDefault(d => d == Detail?.Item);
    }

    private bool IsIn(DownloadItem item) => (Filter, item.Inspected.Status) switch
    {
        (1, var status) => status == DownloadStatus.Absent,
        (2, var status) => status == DownloadStatus.Partial,
        (3, var status) => status == DownloadStatus.Installed,
        (4, _) => item.HasRivals,
        (5, var status) => status is DownloadStatus.NoMods or DownloadStatus.Unreadable,
        _ => true,
    };

    partial void OnSelectedChanged(DownloadItem? value)
    {
        if (value is not null && value != Detail?.Item) Detail = new DownloadDetailViewModel(Shell, value);
    }

    [RelayCommand]
    private Task ShowFolderAsync() => Shell.ShowFolderAsync(Kit.DownloadsFolder!);

    [RelayCommand]
    private Task ChangeFolderAsync() => Shell.ChangeDownloadsFolderAsync();
}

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
        Download.Archive.PublishedAt is { } date ? Tr($"from {date:d}") : null,
        DownloadText.SizeOf(Download.Size),
    }.OfType<string>());

    /// <summary>A linha embaixo do nome na lista: o nome do arquivo com a data ou, se ele já está em cima, o que há dentro.</summary>
    public string Line => FileTitle is null ? Subtitle : string.Join(" · ", new[] { FileTitle, Download.Archive.PublishedAt is { } date ? Tr($"from {date:d}") : null }.OfType<string>());

    /// <summary>O desenho do tipo dos mods dele, pelo nome no <c>App.axaml</c>; uma caixa se há mais de um tipo, ou nenhum mod.</summary>
    public string Icon => Inspected.Mods.Select(m => new ModItem(m.Mod).Icon).Distinct().ToList() is [var icon] ? icon : "BoxIcon";

    /// <summary>A situação, curta o bastante para a lista; nula se não há nada instalado.</summary>
    public string? State => Inspected.Status switch
    {
        DownloadStatus.Installed => DownloadText.StateOf(Inspected),
        DownloadStatus.Partial when IsDifferent => Tr("installed with other content"),
        DownloadStatus.Partial => Plural(Inspected.Mods.Count(m => m.IsInstalled), "{0} of {1} installed", "{0} of {1} installed", Inspected.Mods.Count),
        DownloadStatus.NoMods => Tr("no mods inside"),
        _ => null,
    };

    /// <summary>A <see cref="State"/> diz que o que está no jogo não é igual ao que há aqui: muda o conteúdo ou a configuração.</summary>
    public bool IsDifferent => Inspected.Status switch
    {
        DownloadStatus.Installed => Inspected.Mods.Any(m => m.State == InstallState.OtherSettings),
        DownloadStatus.Partial => !Inspected.Mods.Any(m => m.IsInstalled),
        _ => false,
    };

    public bool HasRivals => Inspected.Rivals.Count > 0;

    public bool HasSharedKeys => Inspected.SharedKeys.Count > 0;

    public bool IsUnreadable => Inspected.Status == DownloadStatus.Unreadable;

    /// <summary>O trecho está no nome da página, no do download ou no de um dos mods dele.</summary>
    public bool Matches(string query) =>
        Title.Contains(query, StringComparison.OrdinalIgnoreCase) || FileName.Contains(query, StringComparison.OrdinalIgnoreCase) || Inspected.Mods.Any(m => m.Mod.Id.Contains(query, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Um dos filtros da lista, com quantos downloads ele deixa.</summary>
/// <param name="text">Escrito de novo a cada vez que a tela se refaz, no idioma dela.</param>
public sealed partial class DownloadFilter(Func<string> text) : ObservableObject
{
    public string Text => text();

    [ObservableProperty]
    public partial string Count { get; set; } = "";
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

    /// <summary>O que ele é e, se diz mais que o nome, onde ele está no download.</summary>
    public string Line => Location is null ? Summary : $"{Summary} · {Location}";

    /// <summary>Não há o que marcar: ele já está instalado, ou não dá para instalá-lo.</summary>
    public bool IsInPlace => inspected.IsInstalled && !CanInstall;

    public string State => DownloadText.StateOf(inspected.State);

    /// <summary>Há na instalação um mod com este nome, mas não é este, ou é este com outra configuração.</summary>
    public bool IsDifferent => inspected.State is InstallState.Different or InstallState.OtherSettings;

    /// <summary>O programa pode instalá-lo como está.</summary>
    public bool CanInstall => inspected.Obstacle is null;

    /// <summary>O usuário marcou este, num download com mais de um mod.</summary>
    [ObservableProperty]
    public partial bool IsChosen { get; set; }

    /// <summary>Por que não dá para instalá-lo; nulo se dá, ou se a situação dele já o diz.</summary>
    public string? Obstacle => inspected.State is InstallState.Installed or InstallState.OtherSettings || CanTurnOn || inspected.Obstacle is not { } obstacle ? null : obstacle;

    /// <summary>Já está instalado, só que desligado: ligá-lo é o que falta.</summary>
    public bool CanTurnOn => inspected is { State: InstallState.Disabled, Installed.CanToggle: true };

    [RelayCommand]
    private Task TurnOnAsync() => shell.ToggleModAsync(inspected.Installed!, true);

    public string Id => _mod.Id;

    public string? Difference => inspected.State switch
    {
        InstallState.Different => Tr($"The installed {inspected.Installed!.Label} has other content: it's another version, or this one with a changed file."),
        InstallState.OtherSettings => Tr($"The installed {inspected.Installed!.Label} has the same files; {ScriptText.ChangesOf(inspected.Changes)}. This one can't be installed over it: those values would be replaced by the ones from the download.")
            + string.Concat(inspected.Changes.Select(c => $"\n    {c.Text}")),
        _ => null,
    };

    /// <summary>"Teclas: F6 e F7."; nulo se ele não usa nenhuma.</summary>
    public string? Keys => _mod.Config is { Keys.Count: > 0 } config ? Tr($"Keys: {ScriptText.KeysOf(config)}.") : null;

    /// <summary>As teclas dele que um mod ligado também usa, uma por linha; nulo se não há nenhuma.</summary>
    public string? SharedKeys => inspected.SharedKeys.Count == 0 ? null : string.Join('\n', inspected.SharedKeys.Select(s => Tr($"The key {ScriptText.SharedOf(s)}.")));

    /// <summary>"13 configurações em CharacterLight.cfg"; nulo se ele não tem nenhuma.</summary>
    public string? ConfigHeader => _mod.Config is { Settings.Count: > 0 } config ? ScriptText.SummaryOf(config) : null;

    public string ConfigText => _mod.Config is { } config ? ScriptFileItem.TextOf(config) : "";

    [ObservableProperty]
    public partial bool IsConfigOpen { get; set; }

    /// <summary>Os mods ligados que trazem algum dos arquivos dele, um por linha; nulo se não há nenhum.</summary>
    public string? Rivals => inspected.Rivals.Count == 0 ? null
        : string.Join('\n', inspected.Rivals.Select(r => Plural(r.Count, "{0} file in common with {1}, which is on.", "{0} files in common with {1}, which is on.", r.Mod.Label)));

    public string? Siblings => inspected.Siblings.Count == 0 ? null
        : Plural(inspected.Siblings.Count, "In this download, {1} also has some of its files.", "In this download, {1} also have some of its files.", DownloadText.NamesOf(inspected.Siblings, samePage: true));

    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    /// <summary>De um mod em pak, o que importa são os arquivos do jogo que ele traz; dos outros, os próprios arquivos.</summary>
    private IReadOnlyList<string> Files => _mod.Assets.Count > 0 ? [.. _mod.Assets.Select(a => $"{a.GamePath}  ·  {AssetClassText.Of(a.AssetClass)}").Order(StringComparer.OrdinalIgnoreCase)] : _mod.Files;

    public string FilesHeader => Plural(_mod.Assets.Count > 0 ? _mod.Assets.Count : _mod.Files.Count, "{0} file", "{0} files");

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

    /// <summary>O idioma em que a tela o mostrou.</summary>
    public Language Language { get; } = Language.Current;

    /// <summary>Este é o mesmo download, lido em outro idioma: continua com os mods marcados e com o que estava aberto.</summary>
    public void ContinueFrom(DownloadDetailViewModel before)
    {
        foreach (var (mod, same) in Mods.Join(before.Mods, m => m.Id, m => m.Id, (mod, same) => (mod, same)))
        {
            mod.IsChosen = same.IsChosen;
            mod.IsOpen = same.IsOpen;
            mod.IsConfigOpen = same.IsConfigOpen;
        }
    }

    private Download Download => Item.Inspected.Download;

    public string Facts => string.Join(" · ", new[]
    {
        DownloadText.SizeOf(Download.Size),
        Download.Archive.PublishedAt is { } published ? Tr($"published on {published:d}") : null,
        Tr($"downloaded on {Download.SavedAt.ToLocalTime():d}"),
        Download.Archive.NexusId is { } id ? Tr($"mod {id} on Nexus") : null,
    }.OfType<string>());

    /// <summary>"Nenhum instalado."; nulo se não há mais de um mod: a situação de um só já está no cartão dele.</summary>
    public string? State => Item.Inspected.Mods.Count > 1 && DownloadText.StateOf(Item.Inspected) is var state ? $"{char.ToUpperInvariant(state[0])}{state[1..]}." : null;

    /// <summary>"12 mods em pak · 3 de 12 instalados".</summary>
    public string Contents => string.Join(" · ", new[] { DownloadText.ContentsOf(Item.Inspected), DownloadText.StateOf(Item.Inspected) }.Where(t => t.Length > 0));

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

    public string InstallText => !Chooses ? Tr("Install…") : Chosen.Count == 0 ? Tr("Install the checked ones…") : Plural(Chosen.Count, "Install the checked one…", "Install the {0} checked ones…");

    private bool HasChosen => Chosen.Count > 0;

    [RelayCommand(CanExecute = nameof(HasChosen))]
    private Task InstallAsync() => _shell.InstallDownloadAsync(Download.File, [.. Chosen.Select(m => m.Id)]);

    /// <summary>Para onde vai o que dá para instalar; nulo se não há nada.</summary>
    public string? Destinations => Item.Inspected.Mods.Where(m => m.Obstacle is null).Select(m => m.Mod.Kind).Distinct().Select(k => DownloadText.DestinationOf(k)).Distinct().ToList() is { Count: > 0 } places
        ? Tr($"When installing, {string.Join("; ", places)}.")
        : null;

    public string? Problem => Download.Problem is { } problem ? Tr($"Couldn't read it: {problem}##download") : null;

    public string? Note => Download.Note is { } note ? Tr($"It has no mods: {note}") : null;

    /// <summary>O que a disputa por um arquivo quer dizer; nulo se nenhum mod dele disputa nada.</summary>
    public string? RivalsNote => Item.HasRivals
        ? Tr($"For each file in common, the game only uses the version from one of the mods: {LoadOrder.Rule}.")
        : null;

    public IReadOnlyList<DownloadedModItem> Mods { get; }

    /// <summary>Outro arquivo compactado dentro deste; nulo se não há, ou se a <see cref="Note"/> já fala dele.</summary>
    public string? Inner => Mods.Count > 0 && Download.Others.FirstOrDefault(f => f.IsArchive) is { } inner
        ? Tr($"{inner.Name} is another compressed file. To see what's inside it, extract it to the downloads folder.")
        : null;

    public bool HasOthers => Download.Others.Count > 0;

    public string OthersHeader => Mods.Count == 0 ? Tr($"Files inside it ({Download.Others.Count})") : Tr($"Other files, which aren't part of any mod ({Download.Others.Count})");

    public string OthersText => string.Join('\n', Download.Others.Select(f => $"{f.Path}  ·  {DownloadText.SizeOf(f.Size)}"));
}

/// <summary>O que há em cada arquivo baixado, e a instalação dele.</summary>
public sealed partial class DownloadsViewModel(IShell shell, IModKit kit) : PageViewModel(shell, kit)
{
    private List<DownloadItem> _all = [];

    public override string Title => Tr("Downloads");

    public IReadOnlyList<DownloadFilter> Filters { get; } =
    [
        new(() => Tr("All")), new(() => Tr("Not installed##filter")), new(() => Tr("Partly installed, or with other content")), new(() => Tr("Installed##filter")),
        new(() => Tr("Sharing files with an active mod")), new(() => Tr("No mods, or couldn't be read")),
    ];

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
            // Sem downloads para ler, o topo da janela ainda diz quantos mods estão ligados.
            return refresh ? Shell.RunAsync(Tr("Reading the installed mods…"), cancellation => Kit.ScanAsync(true, cancellation)) : Task.FromResult(true);
        }
        return Shell.RunAsync(Tr("Looking inside the downloaded files…"), async cancellation => Show(await Kit.FindDownloadsAsync(refresh, cancellation)));
    }

    private void Show(DownloadReport report)
    {
        // Quem acabou de baixar algo quer ver isso primeiro.
        _all = [.. report.Downloads.OrderByDescending(d => d.Download.SavedAt).ThenBy(d => d.Download.Archive.PageName ?? d.Download.Title, StringComparer.OrdinalIgnoreCase).Select(d => new DownloadItem(d))];
        var absent = _all.Count(d => d.Inspected.Status == DownloadStatus.Absent);
        var unreadable = _all.Count(d => d.IsUnreadable);
        Summary = NeedsFolder ? "" : string.Join("; ", new[]
        {
            Plural(_all.Count, "{0} file in {1}", "{0} files in {1}", report.Folder),
            absent == 0 ? null : Plural(absent, "{0} not installed", "{0} not installed"),
            unreadable == 0 ? null : Plural(unreadable, "{0} couldn't be read", "{0} couldn't be read"),
        }.OfType<string>());
        for (var i = 0; i < Filters.Count; i++) Filters[i].Count = $"{_all.Count(d => IsIn(d, i))}";
        Ignored = report.Ignored.Count == 0 ? null : Tr($"Left out, because they aren't zip, 7z or rar: {string.Join(", ", report.Ignored)}");
        var before = Detail;
        var open = _all.Find(d => d.FileName == before?.Item.FileName);
        Detail = open is null ? null : new DownloadDetailViewModel(Shell, open);
        if (before is not null && before.Language != Language.Current) Detail?.ContinueFrom(before);
        Apply();
    }

    partial void OnQueryChanged(string value) => Apply();

    partial void OnFilterChanged(int value) => Apply();

    private void Apply()
    {
        Items.Clear();
        foreach (var item in _all.Where(d => d.Matches(Query.Trim()) && IsIn(d, Filter))) Items.Add(item);
        Selected = Items.FirstOrDefault(d => d == Detail?.Item);
    }

    private static bool IsIn(DownloadItem item, int filter) => (filter, item.Inspected.Status) switch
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

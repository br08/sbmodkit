using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SbModKit.App.Services;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Merge;
using SbModKit.Workspace;

namespace SbModKit.App.ViewModels;

/// <summary>Acha na instalação o mod de um item da tela.</summary>
internal static class InstalledMod
{
    /// <param name="find">Escolhe o mod entre os da instalação; nulo se ele não está lá.</param>
    public static async Task<ModPackage?> FindAsync(IShell shell, IModKit kit, Func<IReadOnlyList<ModPackage>, ModPackage?> find, CancellationToken cancellation)
    {
        if (find((await kit.ScanAsync(false, cancellation)).Mods) is { } known) return known;
        // A pasta pode ter mudado fora do programa depois da última leitura. A tela Mods também precisa ler de novo.
        var found = find((await kit.ScanAsync(true, cancellation)).Mods);
        if (found is not null) shell.Refresh();
        return found;
    }
}

/// <summary>Um pacote gerado pelo programa.</summary>
public sealed partial class PackageItem : ObservableObject
{
    private readonly IShell _shell;
    private readonly IModKit _kit;
    private readonly GeneratedPackage? _ready;
    private readonly GeneratedPackage? _installed;

    /// <param name="ready">A cópia na pasta de saída; nula se não há.</param>
    /// <param name="installed">A cópia em <c>~mods</c>; nula se não há.</param>
    public PackageItem(IShell shell, IModKit kit, GeneratedPackage? ready, GeneratedPackage? installed)
    {
        _shell = shell;
        _kit = kit;
        _ready = ready;
        _installed = installed;
        Rename = new RenameViewModel(shell, File, Name, kit.Names.GivenTo(File));
    }

    private GeneratedPackage Latest => _ready is null || _installed?.Manifest.CreatedAt > _ready.Manifest.CreatedAt ? _installed! : _ready;

    private BuildManifest Manifest => Latest.Manifest;

    /// <summary>O nome dos arquivos dele. É o que identifica o pacote ao gerar de novo e ao instalar.</summary>
    private string File => Manifest.Package;

    /// <summary>O nome que o usuário deu ou, sem ele, o do arquivo.</summary>
    public string Name => _kit.Names.OfPackage(File);

    /// <summary>O nome do arquivo, embaixo do outro; nulo se o de cima já é ele.</summary>
    public string? FileName => Name == File ? null : File;

    public RenameViewModel Rename { get; }

    public string Contents => (Manifest.Kind == PackageKind.Edit ? "Versão editada de " : "Junta ") + string.Join(", ", _kit.Names.ListOf(Manifest.Inputs.Select(i => i.Mod)));

    public string Created => $"feito em {Manifest.CreatedAt.ToLocalTime():dd/MM/yyyy HH:mm}";

    public string State => (_ready, _installed) switch
    {
        (_, null) => "Não instalado",
        (null, _) => "Instalado",
        _ => HasNews ? "Instalado, e há uma versão mais nova para instalar" : "Instalado",
    };

    public bool IsInstalled => _installed is not null;

    private bool HasNews => _ready is not null && !Outputs(_ready).SetEquals(_installed is null ? [] : Outputs(_installed)) && _ready == Latest;

    /// <summary>Foi feito para outra versão do jogo e precisa ser refeito.</summary>
    public bool IsOutdated => !Latest.IsCurrent;

    public string? OutdatedText => IsOutdated ? $"Feito para a versão do jogo de {Manifest.Game.CompiledAt:dd/MM/yyyy}. Refaça-o para a atual." : null;

    public bool CanInstall => HasNews && !IsOutdated;

    private static HashSet<string> Outputs(GeneratedPackage package) => [.. package.Manifest.Outputs.Select(o => o.Sha256)];

    [RelayCommand]
    private Task InstallAsync() => _shell.InstallAsync(_ready!.Directory);

    [RelayCommand]
    private Task ShowFolderAsync() => _shell.ShowFolderAsync(Latest.Directory);

    /// <summary>Abre o pacote na tela Mods. Um que não está no jogo entra na lista como um mod aberto de um arquivo.</summary>
    [RelayCommand]
    private async Task ShowModAsync()
    {
        ModPackage? mod = null;
        if (await _shell.RunAsync("Abrindo o pacote…", async cancellation => mod = await FindModAsync(cancellation))) await _shell.ShowModAsync(mod!);
    }

    private async Task<ModPackage> FindModAsync(CancellationToken cancellation)
    {
        if (_installed is not null)
        {
            var installed = await InstalledMod.FindAsync(_shell, _kit, mods => Named(mods).OrderByDescending(m => m.Folder == _installed.Directory).ThenByDescending(m => m.Enabled).FirstOrDefault(), cancellation);
            if (installed is not null) return installed;
        }
        var opened = await _kit.OpenAsync(Latest.Directory, cancellation);
        // Se ele está na instalação, só que desligado, é esse que a lista mostra, com a chave para ligá-lo.
        return Named((await _kit.ScanAsync(false, cancellation)).Mods).FirstOrDefault(m => m.Fingerprint == opened.Fingerprint) ?? opened;
    }

    private IEnumerable<ModPackage> Named(IEnumerable<ModPackage> mods) => mods.Where(m => m.IsMergeable && m.Name.Equals(File, StringComparison.OrdinalIgnoreCase));

    /// <summary>Uma edição é refeita direto; um merge passa pela revisão, porque pode ter conflitos novos.</summary>
    [RelayCommand]
    private Task RebaseAsync() => _shell.RunAsync("Refazendo o pacote para a versão atual do jogo…", async cancellation =>
    {
        var plan = await _kit.PlanRebaseAsync(Latest.Directory, cancellation);
        var notes = plan.Notes.ToList();
        if (plan.Reverted.Count > 0) notes.Insert(0, $"{Counted.Of(plan.Reverted.Count, "mudança ficou de fora porque só desfaria", "mudanças ficaram de fora porque só desfariam")} a atualização do jogo.");
        if (plan.Merge is { } merge)
        {
            _shell.ReviewMerge(merge, plan.Choices, File);
            _shell.Tell(string.Join(' ', ["Confira o merge refeito e gere o pacote.", .. notes]));
            return;
        }
        // Refazer é gerar de novo este mesmo pacote, ainda que o mod dele tenha mudado de nome. Uma cópia que o usuário
        // guardou com o mesmo nome fica: sem o pedido dele, a geração recusa e diz por quê.
        var isBackup = _kit.FindPackageClash(File, PackageKind.Edit, [plan.Edit!.Mod.Id])?.SavedAt is not null;
        if (plan.Edit.FixedCells.Count > 0) notes.Add($"{Counted.Of(plan.Edit.FixedCells.Count, "célula malformada do mod saiu consertada", "células malformadas do mod saíram consertadas")}.");
        await _shell.InstallAsync(await _kit.BuildEditAsync(plan.Edit!, File, replace: !isBackup, cancellation), notes);
    });
}

/// <summary>Uma instalação feita pelo programa que ainda pode ser desfeita.</summary>
public sealed partial class InstallationItem(IShell shell, IModKit kit, string path, InstallRecord record) : ObservableObject
{
    private readonly ModNames _names = kit.Names;

    /// <summary>O pacote instalado, com o nome que o usuário deu a ele, ou o arquivo baixado de onde vieram os mods.</summary>
    public string Package => record.Archive is null ? _names.OfPackage(record.Package) : record.Package;

    public string Text => $"{record.StartedAt.ToLocalTime():dd/MM/yyyy HH:mm}" + (record.Archive is null ? "" : " · mods baixados") + (record.Disabled.Count == 0 ? "" : $" · tirou {string.Join(", ", _names.ListOf(record.Disabled))}");

    public string State => record.FinishedAt is null ? "Interrompida" : "Feita";

    [RelayCommand]
    private Task UndoAsync() => shell.RollbackAsync(path);

    /// <summary>Abre na tela Mods o que foi instalado. De um download com vários mods, abre o primeiro da lista.</summary>
    [RelayCommand]
    private async Task ShowModAsync()
    {
        ModPackage? mod = null;
        if (!await shell.RunAsync("Procurando o mod…", async cancellation => mod = await InstalledMod.FindAsync(shell, kit, FindIn, cancellation))) return;
        if (mod is null) shell.Tell($"Não achei no jogo nenhum mod desta instalação de {Package}.");
        else await shell.ShowModAsync(mod);
    }

    private ModPackage? FindIn(IReadOnlyList<ModPackage> mods)
    {
        var files = record.Steps.Where(s => s.Kind == StepKind.Copy).Select(s => s.Target).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (mods.FirstOrDefault(m => m.Files.Any(files.Contains)) is { } inPlace) return inPlace;
        // Desligado ou renomeado depois, o mod está em outra pasta, e os arquivos dele continuam com o mesmo nome.
        var names = files.Where(f => Path.GetExtension(f).ToLowerInvariant() is ".pak" or ".ucas" or ".utoc").Select(Path.GetFileNameWithoutExtension).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (record.Archive is null) names.Add(record.Package);
        return mods.Where(m => names.Contains(m.Name)).OrderByDescending(m => m.Enabled).FirstOrDefault();
    }
}

/// <summary>Pacotes gerados e instalações que ainda podem ser desfeitas.</summary>
public sealed partial class PackagesViewModel(IShell shell, IModKit kit) : PageViewModel(shell, kit)
{
    public override string Title => "Pacotes";

    public ObservableCollection<PackageItem> Packages { get; } = [];

    public ObservableCollection<InstallationItem> Installations { get; } = [];

    public string FolderText => $"Os pacotes gerados ficam em {Kit.OutputFolder}. Nenhum vai para o jogo sem você ver o que muda e confirmar.";

    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    [ObservableProperty]
    public partial bool HasInstallations { get; set; }

    [RelayCommand]
    private Task ShowFolderAsync()
    {
        Directory.CreateDirectory(Kit.OutputFolder);
        return Shell.ShowFolderAsync(Kit.OutputFolder);
    }

    [RelayCommand]
    private Task ChangeFolderAsync() => Shell.ChangeOutputFolderAsync();

    protected override Task<bool> LoadAsync(bool refresh) => Shell.RunAsync("Lendo os pacotes…", async cancellation =>
    {
        var packages = await Kit.FindPackagesAsync(cancellation);
        var installations = await Kit.FindInstallationsAsync(cancellation);
        Packages.Clear();
        foreach (var same in packages.GroupBy(p => p.Manifest.Package, StringComparer.OrdinalIgnoreCase)) Packages.Add(new PackageItem(Shell, Kit, same.FirstOrDefault(p => !p.IsInstalled), same.FirstOrDefault(p => p.IsInstalled)));
        Installations.Clear();
        // Numa já desfeita não há mais nada a fazer. O registro dela continua guardado: é ele que diz onde há cópias.
        foreach (var (path, record) in installations.Where(i => i.Record.UndoneAt is null)) Installations.Add(new InstallationItem(Shell, Kit, path, record));
        IsEmpty = Packages.Count == 0;
        HasInstallations = Installations.Count > 0;
        // A pasta pode ter mudado desde a última leitura.
        OnPropertyChanged(nameof(FolderText));
    });
}

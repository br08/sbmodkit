using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SbModKit.App.Services;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Merge;
using SbModKit.Workspace;

namespace SbModKit.App.ViewModels;

/// <summary>Um recado para o usuário no alto da janela.</summary>
public sealed record Notice(string Text, bool IsError);

/// <summary>A janela: abre o jogo, guarda as telas e executa o que é demorado.</summary>
public sealed partial class ShellViewModel : ObservableObject, IShell
{
    private readonly IPlatform _platform;
    private readonly Progress<string> _progress;
    private readonly List<ModPackage> _looseMods = [];

    /// <summary>O que está em andamento; a mais nova é a que aparece na tela.</summary>
    private readonly List<Operation> _operations = [];

    private IModKit? _kit;
    private CancellationTokenSource? _running;

    public ShellViewModel(IPlatform platform)
    {
        _platform = platform;
        // Criado na thread da interface, é nela que ele entrega os textos.
        _progress = new Progress<string>(text =>
        {
            if (IsBusy) BusyDetail = text;
        });
    }

    public ObservableCollection<PageViewModel> Pages { get; } = [];

    [ObservableProperty]
    public partial PageViewModel? Page { get; set; }

    /// <summary>Por que o jogo não pôde ser aberto; nulo se está tudo certo.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFree))]
    public partial string? StartError { get; set; }

    /// <summary>Nada cobre as telas: dá para usá-las.</summary>
    public bool IsFree => !IsBusy && Dialog is null && SwitchDialog is null && MissingDialog is null && DeleteDialog is null && StartError is null;

    [ObservableProperty]
    public partial string GameText { get; set; } = "";

    /// <summary>O que está sendo feito; nulo quando a janela está livre.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBusy), nameof(IsFree))]
    public partial string? BusyText { get; set; }

    public bool IsBusy => BusyText is not null;

    /// <summary>A etapa da operação, quando ela avisa.</summary>
    [ObservableProperty]
    public partial string? BusyDetail { get; set; }

    [ObservableProperty]
    public partial bool CanCancel { get; set; }

    /// <summary>Arquivos estão sendo movidos na pasta do jogo; fechar agora a deixaria pela metade.</summary>
    public bool IsWritingGame { get; private set; }

    /// <summary>A janela vai fechar. Falso se ela deve continuar aberta.</summary>
    public bool CanClose()
    {
        if (IsWritingGame) Tell("Espere terminar: fechar agora deixaria a pasta de mods pela metade.");
        return !IsWritingGame;
    }

    /// <summary>Como estava tudo quando o usuário foi para outra janela; nulo enquanto ele está nesta.</summary>
    private Task<string>? _left;

    /// <summary>O usuário foi para outra janela, como a de um terminal.</summary>
    public void Left() => _left ??= _kit?.MarkAsync();

    /// <summary>
    /// O usuário voltou. Se algo foi instalado, trocado ou renomeado enquanto isso, como pela linha de comando, as telas são
    /// lidas de novo. Com algo em andamento ou uma confirmação aberta, isso fica para a próxima volta.
    /// </summary>
    public async Task ReturnedAsync()
    {
        if (_left is not { } left || !IsFree) return;
        _left = null;
        var hasChanged = false;
        try
        {
            hasChanged = await left != await _kit!.MarkAsync();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Uma pasta que sumiu ou não abre: a leitura da tela diz qual.
            hasChanged = true;
        }
        if (!hasChanged || !IsFree) return;
        Refresh();
        await RunAsync("Lendo os mods instalados…", cancellation => _kit!.ScanAsync(true, cancellation));
        if (Page is not null) await Page.ShowAsync();
    }

    /// <summary>A janela fechou. Com a confirmação de uma instalação aberta, é o mesmo que desistir dela.</summary>
    public void Closed() => Dialog = null;

    /// <summary>
    /// Executa o plano que o usuário confirmou. Com o jogo aberto, nada é feito: a janela de confirmação continua aberta e
    /// diz por quê, e confirmar de novo olha outra vez.
    /// </summary>
    /// <param name="failed">O que fazer se a mudança começou e não terminou.</param>
    /// <returns>Verdadeiro se terminou.</returns>
    private async Task<bool> WriteGameAsync(string text, Func<Task> action, Func<Task>? failed = null)
    {
        // O recado da tentativa anterior já não vale. O do jogo aberto só está na janela de confirmação.
        Notice = null;
        TellDialog(null);
        var isOpen = false;
        var isDone = false;
        IsWritingGame = true;
        try
        {
            isDone = await RunAsync(
                text,
                async _ =>
                {
                    isOpen = await _platform.IsGameRunningAsync();
                    if (!isOpen) await action();
                },
                canCancel: false);
        }
        finally
        {
            IsWritingGame = false;
        }
        if (isOpen)
        {
            // Só na janela de confirmação: se o usuário desistir da mudança, o aviso sai junto com ela.
            TellDialog(new Notice("O Stellar Blade está aberto, e nada foi mudado. Feche o jogo e confirme de novo.", IsError: true));
            return false;
        }
        if (!isDone && failed is not null) await failed();
        return isDone;
    }

    private void ShowBusy()
    {
        BusyText = _operations.LastOrDefault()?.Text;
        CanCancel = _operations.LastOrDefault()?.CanCancel ?? false;
        BusyDetail = null;
    }

    [ObservableProperty]
    public partial Notice? Notice { get; set; }

    /// <summary>Com a confirmação aberta, a faixa do alto fica apagada atrás dela; o recado aparece também na janela.</summary>
    partial void OnNoticeChanged(Notice? value) => TellDialog(value);

    private void TellDialog(Notice? notice)
    {
        Dialog?.Notice = notice;
        SwitchDialog?.Notice = notice;
        MissingDialog?.Notice = notice;
        DeleteDialog?.Notice = notice;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFree))]
    public partial InstallViewModel? Dialog { get; set; }

    /// <summary>Fechada a janela, o pacote que esperava por ela já foi instalado ou não vai ser.</summary>
    partial void OnDialogChanged(InstallViewModel? oldValue, InstallViewModel? newValue) => oldValue?.Pending?.Dispose();

    /// <summary>A confirmação de uma troca de perfil, ou de ligar ou desligar um mod. Nunca está aberta junto com a de uma instalação.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFree))]
    public partial SwitchViewModel? SwitchDialog { get; set; }

    /// <summary>A pergunta sobre os mods que faltam no perfil para o qual se quer trocar. Nunca está aberta junto com as outras.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFree))]
    public partial MissingViewModel? MissingDialog { get; set; }

    /// <summary>A confirmação de apagar um mod. Nunca está aberta junto com as outras.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFree))]
    public partial DeleteViewModel? DeleteDialog { get; set; }

    public IReadOnlyList<ModPackage> LooseMods => _looseMods;

    private T PageOf<T>()
        where T : PageViewModel => Pages.OfType<T>().Single();

    /// <summary>Abre o jogo e mostra a primeira tela.</summary>
    /// <param name="folder">Pasta escolhida pelo usuário; nula para detectar.</param>
    public async Task StartAsync(string? folder = null)
    {
        StartError = null;
        var opening = Begin("Procurando o jogo…", canCancel: false);
        try
        {
            _kit = await _platform.OpenGameAsync(folder, _progress, CancellationToken.None);
            if (folder is not null) _platform.SaveGameFolder(folder);
        }
        catch (Exception e)
        {
            StartError = e.IsForUser() ? e.Message : Describe(e);
            return;
        }
        finally
        {
            End(opening);
        }
        GameText = $"Jogo de {_kit.GameDate:dd/MM/yyyy}";
        Pages.Add(new ModsViewModel(this, _kit));
        Pages.Add(new DownloadsViewModel(this, _kit));
        Pages.Add(new SharedViewModel(this, _kit));
        Pages.Add(new MergeViewModel(this, _kit));
        Pages.Add(new PackagesViewModel(this, _kit));
        Pages.Add(new ProfilesViewModel(this, _kit));
        Page = Pages[0];
        await Pages[0].ShowAsync();
        await RunAsync("Lendo os pacotes…", async cancellation =>
        {
            var outdated = (await _kit.FindPackagesAsync(cancellation)).Where(p => !p.IsCurrent).Select(p => p.Manifest.Package).Distinct().Count();
            if (outdated > 0) Tell($"O jogo foi atualizado, e {Counted.Of(outdated, "pacote foi feito", "pacotes foram feitos")} para uma versão anterior. Refaça {(outdated == 1 ? "esse pacote" : "esses pacotes")} na tela Pacotes.");
        });
    }

    public async Task ChangeOutputFolderAsync()
    {
        if (await _platform.PickFolderAsync("Escolha onde gravar os pacotes gerados") is not { } folder) return;
        var previous = _kit!.OutputFolder;
        if (!await RunAsync("Mudando a pasta dos pacotes…", cancellation => _kit.ChangeOutputFolderAsync(folder, cancellation))) return;
        if (string.Equals(_kit.OutputFolder, previous, StringComparison.OrdinalIgnoreCase)) return;
        _platform.SaveOutputFolder(_kit.OutputFolder);
        Refresh();
        if (Page is not null) await Page.ShowAsync();
        Tell($"Os pacotes novos vão para {_kit.OutputFolder}. Os que já estavam em {previous} ficam lá, e a tela Pacotes só os mostra se estiverem instalados.");
    }

    public async Task ChangeDownloadsFolderAsync()
    {
        if (await _platform.PickFolderAsync("Escolha a pasta dos mods que você baixa") is not { } folder) return;
        if (!await RunAsync("Mudando a pasta dos downloads…", cancellation => _kit!.ChangeDownloadsFolderAsync(folder, cancellation))) return;
        _platform.SaveDownloadsFolder(_kit!.DownloadsFolder!);
        Refresh();
        if (Page is not null) await Page.ShowAsync();
    }

    [RelayCommand]
    private async Task ChooseGameAsync()
    {
        if (await _platform.PickFolderAsync("Escolha a pasta do Stellar Blade") is { } folder) await StartAsync(folder);
    }

    partial void OnPageChanged(PageViewModel? oldValue, PageViewModel? newValue)
    {
        oldValue?.IsCurrent = false;
        if (newValue is null) return;
        newValue.IsCurrent = true;
        _ = newValue.ShowAsync();
    }

    public async Task<bool> RunAsync(string text, Func<CancellationToken, Task> action, bool canCancel = true)
    {
        // Uma operação pode chamar outra, como gerar o pacote e depois planejar a instalação dele; cancelar vale para todas.
        var running = _running ??= new CancellationTokenSource();
        var operation = Begin(text, canCancel);
        try
        {
            await action(running.Token);
            return true;
        }
        catch (Exception) when (running.IsCancellationRequested)
        {
            Tell("Cancelado.");
        }
        catch (Exception e) when (e.IsForUser())
        {
            Notice = new Notice(e.Message, IsError: true);
        }
        catch (Exception e)
        {
            Fail(e);
        }
        finally
        {
            End(operation);
            if (_operations.Count == 0)
            {
                _running = null;
                running.Dispose();
            }
        }
        return false;
    }

    private Operation Begin(string text, bool canCancel)
    {
        var operation = new Operation(text, canCancel);
        _operations.Add(operation);
        ShowBusy();
        return operation;
    }

    private void End(Operation operation)
    {
        _operations.Remove(operation);
        ShowBusy();
    }

    [RelayCommand]
    private void CancelRunning() => _running?.Cancel();

    [RelayCommand]
    private void CloseNotice() => Notice = null;

    public void Tell(string text) => Notice = new Notice(text, IsError: false);

    public void Fail(Exception error) => Notice = new Notice(Describe(error), IsError: true);

    private string Describe(Exception error) => $"Algo deu errado e eu não sei explicar: {error.Message} Os detalhes estão em {_platform.Log(error)}.";

    public Task ShowFolderAsync(string folder) => _platform.ShowFolderAsync(folder);

    public void Refresh()
    {
        foreach (var page in Pages) page.Invalidate();
    }

    public async Task<ModPackage?> OpenModAsync()
    {
        if (await _platform.PickModAsync() is not { } path) return null;
        ModPackage? mod = null;
        await RunAsync("Abrindo o arquivo…", async cancellation =>
        {
            mod = await _kit!.OpenAsync(path, cancellation);
            // Escolher um arquivo que já está instalado, ligado ou não, só mostra o mod que está lá.
            if (mod.EnabledSource == ModPackage.NotInstalled) AddLoose(mod);
        });
        return mod;
    }

    private void AddLoose(ModPackage mod)
    {
        _looseMods.RemoveAll(m => m.Id == mod.Id);
        _looseMods.Insert(0, mod);
        LooseModsChanged();
    }

    public async Task CloseModAsync(ModPackage mod)
    {
        if (_looseMods.RemoveAll(m => ModItem.KeyOf(m) == ModItem.KeyOf(mod)) == 0) return;
        LooseModsChanged();
        if (Page is not null) await Page.ShowAsync();
    }

    public void ForgetInstalled(IReadOnlyList<ModPackage> mods)
    {
        // De um mod com .disabled no nome, que o programa nunca leu, não se sabe o que há nele: o aberto ainda faz falta.
        var known = mods.Where(m => m.Assets.Count > 0).Select(m => m.Fingerprint).ToHashSet();
        _looseMods.RemoveAll(m => known.Contains(m.Fingerprint));
    }

    /// <summary>Só estas duas telas os mostram; as outras continuam como estão.</summary>
    private void LooseModsChanged()
    {
        PageOf<ModsViewModel>().Invalidate();
        PageOf<MergeViewModel>().Invalidate();
    }

    public Task ShowModAsync(ModPackage mod)
    {
        if (mod.EnabledSource == ModPackage.NotInstalled) AddLoose(mod);
        var mods = PageOf<ModsViewModel>();
        Page = mods;
        return mods.SelectAsync(mod);
    }

    public async Task<bool> RenameAsync(string file, string? name)
    {
        SwitchPreview? preview = null;
        if (!await RunAsync("Vendo o que muda…", async cancellation => preview = await _kit!.PlanRenameAsync(file, name, cancellation))) return false;
        if (preview is not null)
        {
            Confirm(preview, "Mudando o nome…", $"O mod agora se chama {preview.NewName}, e a pasta dele também. Para voltar atrás, use Desfazer na tela Perfis.", () => NameLooseMods(file));
            return false;
        }
        if (!await RunAsync("Mudando o nome…", cancellation => _kit!.RenameAsync(file, name, cancellation))) return false;
        NameLooseMods(file);
        Refresh();
        if (Page is not null) await Page.ShowAsync();
        return true;
    }

    private void NameLooseMods(string file)
    {
        // Os abertos de um arquivo não vêm da leitura da instalação.
        for (var i = 0; i < _looseMods.Count; i++)
        {
            if (_looseMods[i].Name.Equals(file, StringComparison.OrdinalIgnoreCase)) _looseMods[i] = _looseMods[i] with { CustomName = _kit!.Names.GivenTo(file) };
        }
    }

    public Task NameFoldersAsync() => RunAsync("Vendo o que muda…", async cancellation =>
    {
        var preview = await _kit!.PlanFoldersAsync(cancellation);
        if (preview.Plan.Steps.Count == 0)
        {
            // A pasta mudou depois que a lista foi lida.
            Refresh();
            if (Page is not null) await Page.ShowAsync();
            Tell("Não há nada a mover: a pasta de cada mod já tem o nome dele.");
            return;
        }
        Confirm(preview, "Mudando o nome das pastas…", "A pasta de cada mod agora tem o nome dele. Para voltar atrás, use Desfazer na tela Perfis.");
    });

    public async Task InstallAsync(string packageDirectory, IReadOnlyList<string>? notes = null) => await ShowInstallAsync(
        (alsoDisable, method, backupFolder, cancellation) => _kit!.PlanInstallAsync(packageDirectory, alsoDisable, method, backupFolder, cancellation),
        plan => _kit!.InstallAsync(plan),
        notes);

    public async Task InstallAsync(PendingPackage package, IReadOnlyList<string>? notes = null)
    {
        var isShown = await ShowInstallAsync(
            (alsoDisable, method, backupFolder, cancellation) => _kit!.PlanInstallAsync(package, alsoDisable, method, backupFolder, cancellation),
            plan => _kit!.InstallAsync(package, plan),
            notes,
            package);
        if (!isShown) package.Dispose();
    }

    /// <param name="pending">O pacote, se ele ainda não está na pasta de saída; sai com a janela.</param>
    /// <returns>Verdadeiro se a janela abriu.</returns>
    private async Task<bool> ShowInstallAsync(
        Func<IReadOnlyList<ModPackage>, DisableMethod, string?, CancellationToken, Task<InstallPreview>> makePlan, Func<InstallPlan, Task> install, IReadOnlyList<string>? notes, PendingPackage? pending = null)
    {
        var dialog = new InstallViewModel("Instalar no jogo", "Instalar", _kit!.GameFolder, ConfirmAsync, () => Dialog = null) { Method = _platform.DisableMethod, Pending = pending };
        dialog.MethodChanged = ChangeMethodAsync;
        OfferBackup(dialog, "Escolha onde guardar a versão anterior do pacote", PlanAsync);
        foreach (var note in notes ?? []) dialog.Notes.Add(note);
        InstallPreview? preview = null;
        if (!await PlanAsync()) return false;
        foreach (var mod in preview!.NotInstalled) dialog.Notes.Add($"{_kit.Names.Of(mod)} não está em ~mods, então não há o que tirar.");
        foreach (var mod in preview.Overlapping) dialog.Rivals.Add(RivalViewModel.OfPackage(mod, preview.Against(mod), ReplanAsync));
        // Logo depois de gerar, a janela de instalar é onde o usuário fica sabendo de que mods o pacote precisa.
        foreach (var note in preview.MissingNeeds.Count > 0 ? preview.MissingNeeds : PackageNeeds.Describe(preview.Manifest, _kit.Names)) dialog.Notes.Add(note);
        Dialog = dialog;
        return true;

        Task<bool> PlanAsync() => RunAsync("Planejando a instalação…", async cancellation =>
        {
            preview = await makePlan([.. dialog.Rivals.Where(r => r.IsLeaving).Select(r => r.Mod)], dialog.Method, dialog.BackupFolder, cancellation);
            // O nome de um pacote novo só é guardado com a instalação, mas a janela já o mostra.
            dialog.Names = preview.NewName is { } name ? _kit.Names.With(preview.Manifest.Package, name) : _kit.Names;
            dialog.Show(preview.Plan);
        });

        // A escolha fica guardada para a próxima instalação.
        async Task ChangeMethodAsync()
        {
            _platform.DisableMethod = dialog.Method;
            await ReplanAsync();
        }

        async Task ReplanAsync()
        {
            // Sem um plano novo, a janela mostraria um plano diferente do que o usuário marcou.
            if (!await PlanAsync()) Dialog = null;
        }

        async Task ConfirmAsync(InstallPlan plan)
        {
            if (!await WriteGameAsync("Instalando…", () => install(plan))) return;
            // A tela em que o pacote foi gerado continuaria igual à de antes, como se nada tivesse acontecido.
            var packages = pending is null ? null : PageOf<PackagesViewModel>();
            await FinishAsync(Installed(plan, _kit!.Names), packages);
            packages?.ShowNewest();
        }
    }

    public async Task InstallDownloadAsync(string archive, IReadOnlyCollection<string> mods)
    {
        DownloadPreview? preview = null;
        var dialog = new InstallViewModel("Instalar no jogo", "Instalar", _kit!.GameFolder, ConfirmAsync, () => Dialog = null) { Method = _platform.DisableMethod };
        dialog.MethodChanged = ChangeMethodAsync;
        if (!await PlanAsync()) return;
        foreach (var rival in preview!.Rivals) dialog.Rivals.Add(RivalViewModel.OfDownload(rival, ReplanAsync));
        Dialog = dialog;

        Task<bool> PlanAsync() => RunAsync("Planejando a instalação…", async cancellation =>
        {
            preview = await _kit!.PlanDownloadAsync(archive, mods, [.. dialog.Rivals.Where(r => r.IsLeaving).Select(r => r.Mod)], dialog.Method, cancellation);
            dialog.Names = preview.Names;
            dialog.Show(preview.Plan);
            // Desligar um mod pode fazer falta a outro: os avisos são os do plano que está na tela.
            dialog.Notes.Clear();
            foreach (var note in preview.Notes) dialog.Notes.Add(note);
        });

        // A escolha fica guardada para a próxima instalação.
        async Task ChangeMethodAsync()
        {
            _platform.DisableMethod = dialog.Method;
            await ReplanAsync();
        }

        async Task ReplanAsync()
        {
            // Sem um plano novo, a janela mostraria um plano diferente do que o usuário marcou.
            if (!await PlanAsync()) Dialog = null;
        }

        async Task ConfirmAsync(InstallPlan plan)
        {
            if (!await WriteGameAsync("Instalando…", () => _kit!.InstallAsync(plan))) return;
            var what = preview!.Mods is [var only] ? $"O {only.Label} foi instalado." : $"{preview.Mods.Count} mods de {plan.Package} foram instalados.";
            await FinishAsync($"{what} Para voltar atrás, use Desfazer em {plan.Package}, na tela Pacotes.");
        }
    }

    /// <summary>
    /// Liga a oferta de guardar uma cópia do que sai do pacote: pede a pasta e refaz o plano com ela. Se a escolha não
    /// vale, a janela diz por quê, e o plano na tela continua o de antes.
    /// </summary>
    /// <param name="title">O título da caixa de escolher a pasta.</param>
    /// <param name="plan">Refaz o plano com <see cref="InstallViewModel.BackupFolder"/>; falso se não conseguiu.</param>
    private void OfferBackup(InstallViewModel dialog, string title, Func<Task<bool>> plan)
    {
        dialog.ChooseBackup = async () =>
        {
            Notice = null;
            if (await _platform.PickFolderAsync(title) is { } folder) await UseAsync(folder);
            else Tell("Nenhuma pasta foi escolhida: por enquanto, nenhuma cópia vai ser guardada.");
        };
        dialog.ClearBackup = () => UseAsync(null);

        async Task UseAsync(string? folder)
        {
            var previous = dialog.BackupFolder;
            dialog.BackupFolder = folder;
            if (!await plan()) dialog.BackupFolder = previous;
        }
    }

    /// <summary>O recado do fim da instalação. Numa reinstalação, diz o que foi feito da versão anterior.</summary>
    private static string Installed(InstallPlan plan, ModNames names)
    {
        var previous = plan switch
        {
            { BackupDirectory: { } backup } => $" A versão anterior ficou guardada em {backup}.",
            { UniqueFiles.Count: > 0 } => " A versão anterior foi apagada, sem cópia.",
            _ => "",
        };
        return $"{names.OfPackage(plan.Package)} foi instalado.{previous} Para voltar atrás, use Desfazer na tela Pacotes.";
    }

    public Task RollbackAsync(string record) => RunAsync("Vendo o que há para desfazer…", async cancellation =>
    {
        var dialog = new InstallViewModel("Desfazer a instalação", "Desfazer", _kit!.GameFolder, ConfirmAsync, () => Dialog = null) { Names = _kit.Names };
        dialog.DeletePackageChanged = ReplanAsync;
        OfferBackup(dialog, "Escolha onde guardar a cópia do que foi instalado", PlanAsync);
        dialog.Show(await _kit.PlanRollbackAsync(record, deletePackage: false, backupFolder: null, cancellation));
        Dialog = dialog;

        Task<bool> PlanAsync() => RunAsync("Planejando…", async c => dialog.Show(await _kit!.PlanRollbackAsync(record, dialog.DeletesPackage, dialog.BackupFolder, c)));

        async Task ReplanAsync()
        {
            // Sem um plano novo, a janela mostraria um plano diferente do que o usuário marcou.
            if (!await PlanAsync()) Dialog = null;
        }

        async Task ConfirmAsync(InstallPlan plan)
        {
            RollbackResult? result = null;
            if (!await WriteGameAsync("Desfazendo a instalação…", async () => result = await _kit!.RollbackAsync(record, plan))) return;
            await FinishAsync(RolledBack(plan, result!, _kit!.Names));
        }
    });

    private static string RolledBack(InstallPlan plan, RollbackResult result, ModNames names)
    {
        var text = $"A instalação de {(plan.Archive is null ? names.OfPackage(plan.Package) : plan.Package)} foi desfeita.";
        if (plan.IsSameVersion) text += " O pacote continua no jogo, porque a versão anterior tem os mesmos arquivos de jogo.";
        if (plan.MissingFiles.Count > 0) text += " A versão anterior não voltou, porque não ficou uma cópia dela, e o pacote saiu do jogo.";
        if (plan.BackupDirectory is not null) text += $" A cópia {(plan.Archive is null ? "da versão instalada" : "do que foi instalado")} ficou em {plan.BackupDirectory}.";
        return result.UndeletedFiles.Count switch
        {
            0 when plan.PackageFiles.Count > 0 => $"{text} O pacote também foi apagado de {plan.PackageFolder}.",
            0 => text,
            _ => $"{text} {Undeleted(result.UndeletedFiles, "que mudou depois do plano ou está em uso", "que mudaram depois do plano ou estão em uso")}",
        };
    }

    public Task SwitchProfileAsync(string name) => RunAsync("Vendo o que muda…", async cancellation =>
    {
        var preview = await _kit!.PlanSwitchAsync(name, searchDownloads: false, cancellation);
        if (preview.Missing.Count == 0)
        {
            await ConfirmSwitchAsync(preview);
            return;
        }
        Notice = null;
        MissingDialog = new MissingViewModel(preview, _kit.DownloadsFolder, _kit.Names, SearchAsync, () => ConfirmSwitchAsync(preview), () => MissingDialog = null);

        async Task SearchAsync()
        {
            Notice = null;
            if (_kit.DownloadsFolder is null) await ChangeDownloadsFolderAsync();
            // Sem escolher a pasta, a pergunta continua na tela.
            if (_kit.DownloadsFolder is null) return;
            SwitchPreview? found = null;
            if (await RunAsync("Procurando nos downloads…", async c => found = await _kit.PlanSwitchAsync(name, searchDownloads: true, c))) await ConfirmSwitchAsync(found!);
        }
    });

    private async Task ConfirmSwitchAsync(SwitchPreview preview)
    {
        MissingDialog = null;
        if (preview.Plan.Steps.Count > 0)
        {
            Confirm(preview, "Trocando os mods…", $"Os mods ligados agora são os do perfil {preview.Plan.Profile}. Para voltar atrás, use Desfazer na tela Perfis.");
            return;
        }
        // A pasta mudou depois que a lista foi lida, ou não se achou nada do que faltava.
        Refresh();
        if (Page is not null) await Page.ShowAsync();
        Tell(preview.Search is { } search
            ? string.Join(' ', [$"Não achei o que falta do perfil {preview.Plan.Profile} em {search.Folder}, e nada mudou.", .. MissingText.NotesOf(search, _kit!.Names)])
            : $"Não há nada a mover: os mods ligados já são os do perfil {preview.Plan.Profile}.");
    }

    public async Task ToggleModAsync(ModPackage mod, bool isOn, Action? givenUp = null)
    {
        var isAsking = false;
        await RunAsync("Vendo o que muda…", async cancellation =>
        {
            var preview = await _kit!.PlanToggleAsync(mod, isOn, cancellation);
            if (preview.Plan.Steps.Count == 0)
            {
                // A pasta mudou depois que a lista foi lida.
                Refresh();
                if (Page is not null) await Page.ShowAsync();
                Tell($"O {mod.Label} já está {(isOn ? "ligado" : "desligado")}.");
                return;
            }
            Confirm(preview, isOn ? "Ligando o mod…" : "Desligando o mod…", $"{ToggleText.Done(preview.Plan.Mods, _kit.Names)}. Para voltar atrás, {(isOn ? "desligue-o" : "ligue-o")} na tela Mods, ou use Desfazer na tela Perfis.", givenUp: givenUp);
            isAsking = true;
        });
        if (!isAsking) givenUp?.Invoke();
    }

    public Task UndoMergeAsync(ModPackage package) => RunAsync("Vendo o que muda…", async cancellation =>
    {
        var preview = await _kit!.PlanUnmergeAsync(package, cancellation);
        if (preview.Plan.Steps.Count == 0)
        {
            // A pasta mudou depois que a lista foi lida.
            Refresh();
            if (Page is not null) await Page.ShowAsync();
            Tell($"A junção do {package.Label} já está desfeita.");
            return;
        }
        Confirm(preview, "Desfazendo a junção…", $"{UnmergeText.Done(preview, _kit.Names)}. Para voltar atrás, use Desfazer na tela Perfis.");
    });

    public Task DeleteModAsync(ModPackage mod) => AskToDeleteAsync(mod, backupFolder: null);

    /// <param name="backupFolder">Onde guardar uma cópia antes; nula para não guardar. Se ela não serve, a janela que já estava aberta diz por quê.</param>
    private Task AskToDeleteAsync(ModPackage mod, string? backupFolder) => RunAsync("Vendo o que muda…", async cancellation =>
    {
        var preview = await _kit!.PlanDeleteAsync(mod, backupFolder, cancellation);
        Notice = null;
        DeleteDialog = new DeleteViewModel(preview, new GameLayout(_kit.GameFolder), ConfirmAsync, ChooseBackupAsync, () => AskToDeleteAsync(mod, backupFolder: null), () => DeleteDialog = null);

        async Task ChooseBackupAsync()
        {
            Notice = null;
            if (await _platform.PickFolderAsync("Escolha onde guardar a cópia do mod") is { } folder) await AskToDeleteAsync(mod, folder);
            else Tell("Nenhuma pasta foi escolhida: por enquanto, nenhuma cópia vai ser guardada.");
        }

        async Task ConfirmAsync()
        {
            IReadOnlyList<string> left = [];
            if (!await WriteGameAsync("Apagando o mod…", async () => left = await _kit!.DeleteAsync(preview.Plan), ShowFolderAsItIsAsync)) return;
            await FinishAsync(Deleted(preview.Plan, left));
        }
    });

    private static string Deleted(DeletePlan plan, IReadOnlyList<string> left)
    {
        var text = $"O {plan.Label} foi apagado." + (plan.BackupDirectory is { } backup ? $" A cópia ficou em {backup}." : "");
        return left.Count == 0 ? text : $"{text} {Undeleted(left, "que está em uso", "que estão em uso")}";
    }

    /// <summary>O que dizer dos arquivos que o sistema não deixou apagar.</summary>
    private static string Undeleted(IReadOnlyList<string> files, string whyOne, string whyMany) => files.Count == 1
        ? $"Não consegui apagar {files[0]}, {whyOne}. O jogo não o lê; apague-o à mão, se quiser."
        : $"Não consegui apagar {files.Count} arquivos, {whyMany}: {string.Join(", ", files)}. O jogo não os lê; apague-os à mão, se quiser.";

    public Task UndoSwitchAsync() => RunAsync("Vendo o que há para desfazer…", async cancellation =>
    {
        var preview = await _kit!.PlanSwitchBackAsync(cancellation);
        var what = preview.Plan is { IsToggle: false, IsFolders: false } ? "troca" : "mudança";
        Confirm(preview, $"Desfazendo a {what}…", $"A {what} foi desfeita: os mods estão como antes dela.", () =>
        {
            if (preview.Plan.Rename is { } rename) NameLooseMods(rename.File);
        });
    });

    /// <param name="writing">O que aparece enquanto os arquivos são movidos.</param>
    /// <param name="done">O recado do fim.</param>
    /// <param name="finished">O que fazer antes de ler os mods de novo.</param>
    /// <param name="givenUp">O que fazer se o usuário fechar a janela sem a mudança.</param>
    private void Confirm(SwitchPreview preview, string writing, string done, Action? finished = null, Action? givenUp = null)
    {
        Notice = null;
        SwitchDialog = new SwitchViewModel(preview, new GameLayout(_kit!.GameFolder), ConfirmAsync, SaveAsync, Close, _kit.Names);

        void Close()
        {
            SwitchDialog = null;
            givenUp?.Invoke();
        }

        async Task ConfirmAsync()
        {
            if (!await WriteGameAsync(writing, () => _kit!.SwitchAsync(preview), ShowFolderAsItIsAsync)) return;
            finished?.Invoke();
            await FinishAsync(done);
        }

        async Task<bool> SaveAsync(string name)
        {
            if (!await RunAsync("Guardando o perfil…", async cancellation => name = (await _kit!.SaveProfileAsync(name, replace: false, cancellation)).Name)) return false;
            // Se o usuário desistir da troca, a tela Perfis já mostra o perfil novo.
            PageOf<ProfilesViewModel>().Invalidate();
            if (Page is ProfilesViewModel page) await page.ShowAsync();
            Tell($"O conjunto de agora está guardado no perfil {name}.");
            return true;
        }
    }

    /// <summary>
    /// Depois de uma mudança que falhou, a janela continua aberta com o motivo. Atrás dela, a lista já mostra como a pasta
    /// ficou: se nem a volta de uma troca deu certo, é lá que ela pode ser desfeita.
    /// </summary>
    private async Task ShowFolderAsItIsAsync()
    {
        Refresh();
        await RunAsync("Lendo os mods instalados…", cancellation => _kit!.ScanAsync(true, cancellation));
        if (Page is not null) await Page.ShowAsync();
    }

    /// <summary>A pasta de mods mudou: fecha a janela de confirmação e lê tudo de novo.</summary>
    /// <param name="next">A tela que mostra o resultado; nula para continuar na de agora.</param>
    private async Task FinishAsync(string text, PageViewModel? next = null)
    {
        Dialog = null;
        SwitchDialog = null;
        MissingDialog = null;
        DeleteDialog = null;
        Refresh();
        await RunAsync("Lendo os mods instalados…", cancellation => _kit!.ScanAsync(true, cancellation));
        // Só depois da leitura: a tela seguinte já aparece com o que mudou.
        if (next is not null) Page = next;
        if (Page is not null) await Page.ShowAsync();
        Tell(text);
    }

    public Task MergeAsync(IReadOnlyList<ModPackage> mods)
    {
        var merge = PageOf<MergeViewModel>();
        Page = merge;
        return merge.StartAsync(mods);
    }

    public void ReviewMerge(MergePlan plan, IReadOnlyDictionary<string, Choice> choices, string name)
    {
        var merge = PageOf<MergeViewModel>();
        merge.Review(plan, choices, name);
        Page = merge;
    }

    private sealed record Operation(string Text, bool CanCancel);
}

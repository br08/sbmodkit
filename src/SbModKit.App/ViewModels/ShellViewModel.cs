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

    /// <summary>A pasta com que se tentou abrir o jogo por último; nula para detectar.</summary>
    private string? _folder;

    /// <summary>Quantos pacotes, na última leitura, são de antes da última atualização do jogo.</summary>
    private int _outdated;

    /// <summary>Algo mudou desde que o topo foi lido.</summary>
    private bool _isStatusOld;

    /// <summary>O recado da abertura, como ficou no alto da janela.</summary>
    private Notice? _news;

    public ShellViewModel(IPlatform platform)
    {
        _platform = platform;
        // Criado na thread da interface, é nela que ele entrega os textos.
        _progress = new Progress<string>(text =>
        {
            if (IsBusy) BusyDetail = text;
        });
    }

    /// <summary>As telas, na ordem das abas; vazia enquanto o jogo não abre. Entram juntas: as abas escolhem a primeira assim que há uma.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<PageViewModel> Pages { get; private set; } = [];

    [ObservableProperty]
    public partial PageViewModel? Page { get; set; }

    /// <summary>Os mods ligados e o perfil; nulo enquanto não se sabe, como depois de uma leitura que não terminou.</summary>
    [ObservableProperty]
    public partial ModsStatus? Status { get; set; }

    /// <summary>Por que o jogo não pôde ser aberto; nulo se está tudo certo.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFree))]
    public partial string? StartError { get; set; }

    /// <summary>Nada cobre as telas: dá para usá-las.</summary>
    public bool IsFree => !IsBusy && !HasDialog && StartError is null;

    private bool HasDialog => Dialog is not null || SwitchDialog is not null || MissingDialog is not null || DeleteDialog is not null;

    /// <summary>A versão do jogo; vazio enquanto ele não abre.</summary>
    public string GameText => _kit is null ? "" : Tr($"Game version: {_kit.GameDate:d}");

    /// <summary>O arquivo que o usuário escolheu para iniciar o jogo; nulo para o da pasta do jogo.</summary>
    private string? _launcher;

    private string Starter => _launcher ?? new GameLayout(_kit!.GameFolder).Starter;

    /// <summary>O que o botão de iniciar o jogo abre.</summary>
    public string StartTip => _kit is null ? "" : Tr($"Opens {Path.GetFileName(Starter)}");

    public string LauncherTip => _kit is null ? "" : Tr($"Choose the file that starts the game. Now it's {Path.GetFileName(Starter)}.");

    /// <summary>Quanto se espera o jogo aparecer, antes de o botão valer de novo. Um arquivo do usuário pode fazer outra coisa antes.</summary>
    private static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(30);

    /// <summary>Abre o jogo, se ele não está aberto. Até ele aparecer, o botão fica bloqueado: outro clique abriria dois.</summary>
    [RelayCommand]
    private async Task StartGameAsync()
    {
        Notice = null;
        var isOpen = false;
        var isStarted = false;
        await RunQuicklyAsync(async () => isStarted = await RunAsync(
            Tr("Starting the game…"),
            async _ =>
            {
                isOpen = await _platform.IsGameRunningAsync();
                if (!isOpen) await _platform.StartGameAsync(Starter);
            },
            canCancel: false));
        if (!isStarted) return;
        if (isOpen)
        {
            Tell(Tr("Stellar Blade is already open."));
            return;
        }
        var starting = Notice = new Notice(Tr("Stellar Blade is starting…"), IsError: false);
        var start = TimeProvider.System.GetTimestamp();
        try
        {
            while (!await _platform.IsGameRunningAsync() && TimeProvider.System.GetElapsedTime(start) < StartLimit) await Task.Delay(GameCheckInterval);
        }
        catch (Exception)
        {
            // Ele já foi aberto: não saber se apareceu só faz o botão valer antes.
        }
        if (ReferenceEquals(Notice, starting)) Notice = null;
    }

    /// <summary>Pede ao usuário outro arquivo para iniciar o jogo, como um .bat que faz algo antes. Escolher o da pasta do jogo volta ao padrão.</summary>
    [RelayCommand]
    private async Task ChooseLauncherAsync()
    {
        var usual = new GameLayout(_kit!.GameFolder);
        if (await _platform.PickLauncherAsync(usual.Root) is not { } file) return;
        var chosen = Path.GetFullPath(file).Equals(Path.GetFullPath(usual.Starter), StringComparison.OrdinalIgnoreCase) ? null : file;
        var isSaved = await RunAsync(
            Tr("Saving the choice…"),
            _ =>
            {
                _platform.Launcher = chosen;
                return Task.CompletedTask;
            },
            canCancel: false);
        if (!isSaved) return;
        _launcher = chosen;
        LauncherChanged();
        Tell(Tr($"Start the game now opens {file}."));
    }

    private void LauncherChanged()
    {
        OnPropertyChanged(nameof(StartTip));
        OnPropertyChanged(nameof(LauncherTip));
    }

    /// <summary>Os idiomas que há, cada um com o nome escrito nele mesmo.</summary>
    public IReadOnlyList<Language> Languages => _platform.Languages.All;

    /// <summary>O idioma da janela. Escolher outro na lista vale na hora; nulo é só a lista saindo da tela.</summary>
    public Language? Language
    {
        get => Core.Localization.Language.Current;
        set
        {
            if (value is not null && value != Language.Current) _ = ChangeLanguageAsync(value);
        }
    }

    /// <summary>O idioma mudou, e os textos dos layouts só são lidos quando eles são criados: é preciso criar todos de novo.</summary>
    public event Action? LanguageChanged;

    /// <summary>O que está sendo feito; nulo quando a janela está livre.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBusy), nameof(IsFree), nameof(ShowsBusy))]
    public partial string? BusyText { get; set; }

    public bool IsBusy => BusyText is not null;

    /// <summary>O que está sendo feito costuma acabar num instante: a tela já não aceita cliques, mas o andamento só aparece se demorar.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsBusy))]
    public partial bool IsQuick { get; set; }

    /// <summary>O andamento cobre as telas.</summary>
    public bool ShowsBusy => IsBusy && !IsQuick;

    /// <summary>A partir de quanto tempo o andamento aparece.</summary>
    private static readonly TimeSpan QuickLimit = TimeSpan.FromMilliseconds(500);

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
        if (IsWritingGame) Tell(Tr("Wait for it to finish: closing now would leave the mods folder half changed."));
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
        await RunAsync(Tr("Reading the installed mods…"), cancellation => _kit!.ScanAsync(true, cancellation));
        if (Page is not null) await Page.ShowAsync();
    }

    /// <summary>A janela fechou. Com uma confirmação aberta, é o mesmo que desistir dela.</summary>
    public void Closed()
    {
        StopStatusReading();
        Dialog = null;
        SwitchDialog = null;
        DeleteDialog = null;
    }

    /// <summary>De quanto em quanto tempo se olha se o jogo está aberto, com uma confirmação na tela.</summary>
    public TimeSpan GameCheckInterval { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>A confirmação aberta; nula se nenhuma. A pergunta sobre os mods que faltam não é uma: ela não muda nada.</summary>
    private IConfirmation? Confirmation => (IConfirmation?)Dialog ?? (IConfirmation?)SwitchDialog ?? DeleteDialog;

    /// <summary>
    /// Enquanto a confirmação está aberta, ela diz se o jogo também está: o usuário não precisa segurar o botão para descobrir.
    /// É só um aviso. Quem decide se a mudança acontece é a conferência feita ao confirmar.
    /// </summary>
    private async Task WatchGameAsync(IConfirmation? dialog)
    {
        while (dialog is not null && Confirmation == dialog)
        {
            bool isOpen;
            try
            {
                isOpen = await _platform.IsGameRunningAsync();
            }
            catch (Exception)
            {
                // Ao confirmar, olha-se de novo, e aí o motivo aparece.
                return;
            }
            // O aviso de quem já segurou o botão diz mais, e continua.
            dialog.GameNotice = isOpen ? dialog.GameNotice ?? new Notice(Tr("Stellar Blade is open. Close the game before confirming."), IsError: true) : null;
            await Task.Delay(GameCheckInterval);
        }
    }

    /// <summary>
    /// Executa o plano que o usuário confirmou, ou o de uma mudança que não precisa de confirmação. Com o jogo aberto, nada é
    /// feito: a janela de confirmação continua aberta e diz por quê, e confirmar de novo olha outra vez.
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
            // Só na janela de confirmação: se o usuário desistir da mudança, o aviso sai junto com ela. Uma mudança que não
            // passou por uma janela avisa no alto da tela.
            if (Confirmation is { } dialog) dialog.GameNotice = new Notice(Tr("Stellar Blade is open, and nothing was changed. Close the game and confirm again."), IsError: true);
            else Notice = new Notice(Tr("Stellar Blade is open, and nothing was changed. Close the game and try again."), IsError: true);
            return false;
        }
        // O jogo pode ter sido fechado depois da última vez que se olhou.
        Confirmation?.GameNotice = null;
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
    partial void OnDialogChanged(InstallViewModel? oldValue, InstallViewModel? newValue)
    {
        oldValue?.Pending?.Dispose();
        _ = WatchGameAsync(newValue);
    }

    /// <summary>A confirmação de uma troca de perfil, ou de ligar ou desligar um mod. Nunca está aberta junto com a de uma instalação.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFree))]
    public partial SwitchViewModel? SwitchDialog { get; set; }

    partial void OnSwitchDialogChanged(SwitchViewModel? value) => _ = WatchGameAsync(value);

    /// <summary>A pergunta sobre os mods que faltam no perfil para o qual se quer trocar. Nunca está aberta junto com as outras.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFree))]
    public partial MissingViewModel? MissingDialog { get; set; }

    /// <summary>A confirmação de apagar um mod. Nunca está aberta junto com as outras.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFree))]
    public partial DeleteViewModel? DeleteDialog { get; set; }

    partial void OnDeleteDialogChanged(DeleteViewModel? value) => _ = WatchGameAsync(value);

    public IReadOnlyList<ModPackage> LooseMods => _looseMods;

    private T PageOf<T>()
        where T : PageViewModel => Pages.OfType<T>().Single();

    /// <summary>
    /// Passa a janela para outro idioma e guarda a escolha. O que estava aberto, desligado ou digitado nas telas continua, e as
    /// que não estão aparecendo são lidas de novo quando aparecerem. Se a escolha não pode ser guardada, ela vale até fechar.
    /// </summary>
    public async Task ChangeLanguageAsync(Language language)
    {
        // Quem chama é a lista de idiomas, que ainda está se fechando e vai sair junto com o resto do que está na janela.
        await Task.Yield();
        Language.Current = language;
        // O recado que estava no alto ficaria no idioma anterior. O da abertura, que talvez ainda não tenha sido lido, é dito de novo no fim.
        var hasNews = Notice is not null && Notice == _news;
        Notice = null;
        LanguageChanged?.Invoke();
        string? warning = null;
        var isSaved = await RunAsync(
            Tr("Saving the choice…"),
            _ =>
            {
                warning = _platform.Languages.Save(language);
                return Task.CompletedTask;
            },
            canCancel: false);
        // A causa já está no alto. Falta o que ela muda para quem acabou de escolher. Com esta janela aberta, escolher de novo
        // não adianta: o idioma já está em uso, e a lista nem avisa que clicaram nele.
        if (!isSaved) TellAlso(Tr("The language you chose wasn't saved, and only lasts until you close this window. Fix this and choose it again the next time you open the window."));
        if (warning is not null) TellAlso(warning);
        if (StartError is not null)
        {
            // Não há telas, só o motivo de o jogo não ter aberto, que também sai no idioma novo.
            await StartAsync(_folder);
            return;
        }
        var before = Notice;
        Refresh();
        if (Page is not null) await Page.ShowAsync();
        TellAgain(before);
        if (hasNews) TellNews();
    }

    /// <summary>Abre o jogo e mostra a primeira tela.</summary>
    /// <param name="folder">Pasta escolhida pelo usuário; nula para detectar.</param>
    public async Task StartAsync(string? folder = null)
    {
        _folder = folder;
        StartError = null;
        var opening = Begin(Tr("Looking for the game…"), canCancel: false);
        try
        {
            _kit = await _platform.OpenGameAsync(folder, _progress, CancellationToken.None);
            if (folder is not null) _platform.SaveGameFolder(folder);
            _launcher = _platform.Launcher;
        }
        catch (Exception e)
        {
            // O cartão do motivo cobre o alto da janela: o que foi dito lá, como a escolha do idioma que não pôde ser guardada, vai junto.
            StartError = string.Join("\n\n", new[] { e.IsForUser() ? e.Message : Describe(e) }.Concat(Notice?.Text.Split('\n') ?? []).Concat(LanguageProblems).Distinct());
            return;
        }
        finally
        {
            End(opening);
        }
        OnPropertyChanged(nameof(GameText));
        LauncherChanged();
        // Antes de a primeira tela aparecer, porque é aí que ela começa a ser lida.
        var before = Notice;
        Pages = [new ModsViewModel(this, _kit), new DownloadsViewModel(this, _kit), new SharedViewModel(this, _kit), new MergeViewModel(this, _kit), new PackagesViewModel(this, _kit), new ProfilesViewModel(this, _kit)];
        Page = Pages[0];
        await Pages[0].ShowAsync();
        // Com a leitura da tela cancelada, o aviso sobre os pacotes ainda pode ser dado.
        if (Status is null) await RunAsync(Tr("Reading the packages…"), ReadPackagesAsync);
        TellAgain(before);
        TellNews();
    }

    /// <summary>Diz o que o usuário precisa saber ao abrir, junto com o que já foi dito.</summary>
    private void TellNews()
    {
        if (_outdated > 0)
        {
            TellAlso(Plural(_outdated, "The game was updated, and {0} package was made for an earlier version. Rebuild that package on the Packages screen.",
                "The game was updated, and {0} packages were made for an earlier version. Rebuild those packages on the Packages screen."));
        }
        foreach (var problem in LanguageProblems) TellAlso(problem);
        _news = Notice;
    }

    /// <summary>O que há de errado com as traduções, para dizer ao abrir.</summary>
    private IEnumerable<string> LanguageProblems => _platform.Languages.Problems.Select(p => p.ToString());

    public async Task ChangeOutputFolderAsync()
    {
        if (await _platform.PickFolderAsync(Tr("Choose where to save the packages you build")) is not { } folder) return;
        var previous = _kit!.OutputFolder;
        if (!await RunAsync(Tr("Changing the packages folder…"), cancellation => _kit.ChangeOutputFolderAsync(folder, cancellation))) return;
        if (string.Equals(_kit.OutputFolder, previous, StringComparison.OrdinalIgnoreCase)) return;
        _platform.SaveOutputFolder(_kit.OutputFolder);
        Refresh();
        if (Page is not null) await Page.ShowAsync();
        Tell(Tr($"New packages go to {_kit.OutputFolder}. The ones that were already in {previous} stay there, and the Packages screen only shows them if they're installed."));
    }

    public async Task ChangeDownloadsFolderAsync()
    {
        if (await _platform.PickFolderAsync(Tr("Choose the folder with the mods you download")) is not { } folder) return;
        if (!await RunAsync(Tr("Changing the downloads folder…"), cancellation => _kit!.ChangeDownloadsFolderAsync(folder, cancellation))) return;
        _platform.SaveDownloadsFolder(_kit!.DownloadsFolder!);
        Refresh();
        if (Page is not null) await Page.ShowAsync();
    }

    [RelayCommand]
    private async Task ChooseGameAsync()
    {
        if (await _platform.PickFolderAsync(Tr("Choose the Stellar Blade folder")) is { } folder) await StartAsync(folder);
    }

    public async Task PageReadAsync(bool isRead, bool isAgain, ProfileOverview? profiles)
    {
        if (Status is not null && !_isStatusOld && !isAgain) return;
        _isStatusOld = false;
        if (isRead && _readsStatusLater)
        {
            StartStatusReading();
            return;
        }
        if (isRead && await RunAsync(Tr("Reading the profiles…"), cancellation => ReadStatusAsync(profiles, cancellation))) return;
        ForgetStatus();
    }

    /// <summary>Um número velho enganaria mais do que nenhum.</summary>
    private void ForgetStatus()
    {
        Status = null;
        foreach (var page in Pages) page.Attention = null;
    }

    /// <summary>
    /// A leitura do topo que não cobre a tela, depois de um mod ligado ou desligado na hora. Até ela terminar, o topo diz o de
    /// antes. Terminada, se nenhuma está em andamento.
    /// </summary>
    public Task StatusReading { get; private set; } = Task.CompletedTask;

    /// <summary>A mudança em andamento deixa o topo para depois.</summary>
    private bool _readsStatusLater;

    /// <summary>Interrompe a <see cref="StatusReading"/>; nulo se não há o que interromper.</summary>
    private CancellationTokenSource? _statusReading;

    /// <summary>Uma operação interrompeu a <see cref="StatusReading"/>, que recomeça quando a janela ficar livre.</summary>
    private bool _isStatusWaiting;

    /// <summary>Nunca há duas ao mesmo tempo: a de antes seguraria a vez do kit, e ninguém mais teria como interrompê-la.</summary>
    private void StartStatusReading()
    {
        StopStatusReading();
        _isStatusWaiting = false;
        StatusReading = ReadStatusLaterAsync();
    }

    private async Task ReadStatusLaterAsync()
    {
        using var reading = new CancellationTokenSource();
        _statusReading = reading;
        try
        {
            // Uma mudança são várias operações em seguida, e o kit só faz uma por vez: começar entre duas atrasaria a segunda.
            await Task.Delay(100, reading.Token);
            await ReadStatusAsync(profiles: null, reading.Token);
        }
        catch (Exception) when (reading.IsCancellationRequested)
        {
            // Quem interrompeu cuida de recomeçar.
        }
        catch (Exception e)
        {
            ForgetStatus();
            if (!e.IsForUser()) Fail(e);
        }
        finally
        {
            if (_statusReading == reading) _statusReading = null;
        }
    }

    private void StopStatusReading()
    {
        if (_statusReading is not { } reading) return;
        _statusReading = null;
        _isStatusWaiting = true;
        reading.Cancel();
    }

    /// <param name="profiles">Os perfis, se a tela aberta já os leu: cada leitura planeja uma troca para cada um, e leva um ou dois segundos.</param>
    private async Task ReadStatusAsync(ProfileOverview? profiles, CancellationToken cancellation)
    {
        var view = profiles ?? await _kit!.FindProfilesAsync(false, cancellation);
        await ReadPackagesAsync(cancellation);
        PageOf<ProfilesViewModel>().Attention = ProfilesViewModel.ProblemsOf(view, _kit!.Names).ToList() is { Count: > 0 } problems ? string.Join(' ', problems) : null;
        Status = new ModsStatus(view);
        _isStatusWaiting = false;
    }

    private async Task ReadPackagesAsync(CancellationToken cancellation)
    {
        _outdated = PackagesViewModel.CountOutdated(await _kit!.FindPackagesAsync(cancellation));
        PageOf<PackagesViewModel>().Attention = PackagesViewModel.AttentionOf(_outdated, (await _kit.FindInstallationsAsync(cancellation)).Select(i => i.Record));
    }

    public void ShowProfiles() => Page = PageOf<ProfilesViewModel>();

    /// <summary>Vai à aba ao lado. Depois da última vem a primeira, e o contrário.</summary>
    /// <param name="step">1 para a seguinte, -1 para a anterior.</param>
    public void TurnPage(int step) => Page = Pages[(Pages.Index().Single(p => p.Item == Page).Index + step + Pages.Count) % Pages.Count];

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
        StopStatusReading();
        var operation = Begin(text, canCancel);
        try
        {
            await action(running.Token);
            return true;
        }
        catch (Exception) when (running.IsCancellationRequested)
        {
            Tell(Tr("Canceled."));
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
                if (_isStatusWaiting) StartStatusReading();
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

    /// <summary>Diz mais uma coisa junto com o que já está no alto, sem deixar um erro parecer um aviso.</summary>
    private void TellAlso(string text, bool isError = false) => Notice = Notice is { } said ? new Notice($"{said.Text}\n{text}", said.IsError || isError) : new Notice(text, isError);

    /// <summary>
    /// Diz de novo o que estava no alto antes de as telas serem lidas, como o que houve com a escolha do idioma. Uma leitura
    /// cancelada ou com erro põe o recado dela no lugar, e os dois precisam aparecer.
    /// </summary>
    private void TellAgain(Notice? before)
    {
        if (before is not null && before != Notice) TellAlso(before.Text, before.IsError);
    }

    public void Fail(Exception error) => Notice = new Notice(Describe(error), IsError: true);

    private string Describe(Exception error) => Tr($"Something unexpected went wrong: {error.Message} The details are in {_platform.Log(error)}.");

    public Task ShowFolderAsync(string folder) => _platform.ShowFolderAsync(folder);

    public void Refresh()
    {
        foreach (var page in Pages) page.Invalidate();
        _isStatusOld = true;
    }

    public void ProfilesChanged()
    {
        PageOf<ProfilesViewModel>().Invalidate();
        _isStatusOld = true;
    }

    public async Task<ModPackage?> OpenModAsync()
    {
        if (await _platform.PickModAsync() is not { } path) return null;
        ModPackage? mod = null;
        await RunAsync(Tr("Opening the file…"), async cancellation =>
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
        if (!await RunAsync(Tr("Checking what changes…"), async cancellation => preview = await _kit!.PlanRenameAsync(file, name, cancellation))) return false;
        if (preview is not null)
        {
            Confirm(preview, Tr("Renaming…"), Tr($"The mod is now called {preview.NewName}, and so is its folder. To go back, use Undo on the Profiles screen."), () => NameLooseMods(file));
            return false;
        }
        if (!await RunAsync(Tr("Renaming…"), cancellation => _kit!.RenameAsync(file, name, cancellation))) return false;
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

    public Task NameFoldersAsync() => RunAsync(Tr("Checking what changes…"), async cancellation =>
    {
        var preview = await _kit!.PlanFoldersAsync(cancellation);
        if (preview.Plan.Steps.Count == 0)
        {
            // A pasta mudou depois que a lista foi lida.
            Refresh();
            if (Page is not null) await Page.ShowAsync();
            Tell(Tr("There's nothing to move: each mod's folder already has its name."));
            return;
        }
        Confirm(preview, Tr("Renaming the folders…"), Tr("Each mod's folder now has its name. To go back, use Undo on the Profiles screen."));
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
        var dialog = new InstallViewModel(Tr("Install in the game"), Tr("Install"), Tr("Hold to install"), _kit!.GameFolder, ConfirmAsync, () => Dialog = null) { Method = _platform.DisableMethod, Pending = pending };
        dialog.MethodChanged = ChangeMethodAsync;
        OfferBackup(dialog, Tr("Choose where to save the previous version of the package"), PlanAsync);
        foreach (var note in notes ?? []) dialog.Notes.Add(note);
        InstallPreview? preview = null;
        if (!await PlanAsync()) return false;
        foreach (var mod in preview!.NotInstalled) dialog.Notes.Add(Tr($"{_kit.Names.Of(mod)} isn't in ~mods, so there's nothing to take out."));
        foreach (var mod in preview.Overlapping) dialog.Rivals.Add(RivalViewModel.OfPackage(mod, preview.Against(mod), ReplanAsync));
        // Logo depois de gerar, a janela de instalar é onde o usuário fica sabendo de que mods o pacote precisa.
        foreach (var note in preview.MissingNeeds.Count > 0 ? preview.MissingNeeds : PackageNeeds.Describe(preview.Manifest, _kit.Names)) dialog.Notes.Add(note);
        Dialog = dialog;
        return true;

        Task<bool> PlanAsync() => RunAsync(Tr("Planning the installation…"), async cancellation =>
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
            if (!await WriteGameAsync(Tr("Installing…"), () => install(plan))) return;
            // A tela em que o pacote foi gerado continuaria igual à de antes, como se nada tivesse acontecido.
            var packages = pending is null ? null : PageOf<PackagesViewModel>();
            await FinishAsync(Installed(plan, _kit!.Names), packages);
            packages?.ShowNewest();
        }
    }

    public async Task InstallDownloadAsync(string archive, IReadOnlyCollection<string> mods)
    {
        DownloadPreview? preview = null;
        var dialog = new InstallViewModel(Tr("Install in the game"), Tr("Install"), Tr("Hold to install"), _kit!.GameFolder, ConfirmAsync, () => Dialog = null) { Method = _platform.DisableMethod };
        dialog.MethodChanged = ChangeMethodAsync;
        if (!await PlanAsync()) return;
        foreach (var rival in preview!.Rivals) dialog.Rivals.Add(RivalViewModel.OfDownload(rival, ReplanAsync));
        Dialog = dialog;

        Task<bool> PlanAsync() => RunAsync(Tr("Planning the installation…"), async cancellation =>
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
            if (!await WriteGameAsync(Tr("Installing…"), () => _kit!.InstallAsync(plan))) return;
            var what = preview!.Mods is [var only] ? Tr($"{only.Label} was installed.") : Tr($"{preview.Mods.Count} mods from {plan.Package} were installed.");
            await FinishAsync($"{what} {Tr($"To go back, use Undo on {plan.Package}, on the Packages screen.")}");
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
            else Tell(Tr("No folder was chosen: for now, no copy will be saved."));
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
            { BackupDirectory: { } backup } => Tr($"The previous version was saved in {backup}."),
            { UniqueFiles.Count: > 0 } => Tr("The previous version was deleted, without a copy."),
            _ => null,
        };
        return string.Join(' ', new[] { Tr($"{names.OfPackage(plan.Package)} was installed.##package"), previous, Tr("To go back, use Undo on the Packages screen.") }.OfType<string>());
    }

    public Task RollbackAsync(string record) => RunAsync(Tr("Checking what there is to undo…"), async cancellation =>
    {
        var dialog = new InstallViewModel(Tr("Undo the installation"), Tr("Undo"), Tr("Hold to undo"), _kit!.GameFolder, ConfirmAsync, () => Dialog = null) { Names = _kit.Names };
        dialog.DeletePackageChanged = ReplanAsync;
        OfferBackup(dialog, Tr("Choose where to save the copy of what was installed"), PlanAsync);
        dialog.Show(await _kit.PlanRollbackAsync(record, deletePackage: false, backupFolder: null, cancellation));
        Dialog = dialog;

        Task<bool> PlanAsync() => RunAsync(Tr("Planning…"), async c => dialog.Show(await _kit!.PlanRollbackAsync(record, dialog.DeletesPackage, dialog.BackupFolder, c)));

        async Task ReplanAsync()
        {
            // Sem um plano novo, a janela mostraria um plano diferente do que o usuário marcou.
            if (!await PlanAsync()) Dialog = null;
        }

        async Task ConfirmAsync(InstallPlan plan)
        {
            RollbackResult? result = null;
            if (!await WriteGameAsync(Tr("Undoing the installation…"), async () => result = await _kit!.RollbackAsync(record, plan))) return;
            await FinishAsync(RolledBack(plan, result!, _kit!.Names));
        }
    });

    private static string RolledBack(InstallPlan plan, RollbackResult result, ModNames names)
    {
        var text = new List<string> { Tr($"The installation of {(plan.Archive is null ? names.OfPackage(plan.Package) : plan.Package)} was undone.") };
        if (plan.IsSameVersion) text.Add(Tr("The package is still in the game, because the previous version has the same game files."));
        if (plan.MissingFiles.Count > 0) text.Add(Tr("The previous version didn't come back, because no copy of it was kept, and the package is no longer in the game."));
        if (plan.BackupDirectory is { } backup) text.Add(plan.Archive is null ? Tr($"The copy of the installed version is in {backup}.") : Tr($"The copy of what was installed is in {backup}."));
        if (result.UndeletedFiles is { Count: > 0 } left)
        {
            text.Add(Plural(left.Count, "Couldn't delete {1}, which changed after the plan or is in use. The game doesn't read it; delete it by hand, if you want.",
                "Couldn't delete {0} files, which changed after the plan or are in use: {1}. The game doesn't read them; delete them by hand, if you want.", string.Join(", ", left)));
        }
        else if (plan.PackageFiles.Count > 0) text.Add(Tr($"The package was also deleted from {plan.PackageFolder}."));
        return string.Join(' ', text);
    }

    public Task SwitchProfileAsync(string name) => RunAsync(Tr("Checking what changes…"), async cancellation =>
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
            if (await RunAsync(Tr("Searching the downloads…"), async c => found = await _kit.PlanSwitchAsync(name, searchDownloads: true, c))) await ConfirmSwitchAsync(found!);
        }
    });

    private async Task ConfirmSwitchAsync(SwitchPreview preview)
    {
        MissingDialog = null;
        if (preview.Plan.Steps.Count > 0)
        {
            Confirm(preview, Tr("Switching the mods…"), Tr($"The active mods are now the ones in the profile {preview.Plan.Profile}. To go back, use Undo on the Profiles screen."));
            return;
        }
        // A pasta mudou depois que a lista foi lida, ou não se achou nada do que faltava.
        Refresh();
        if (Page is not null) await Page.ShowAsync();
        Tell(preview.Search is { } search
            ? string.Join(' ', [Tr($"Couldn't find what's missing from the profile {preview.Plan.Profile} in {search.Folder}, and nothing changed."), .. MissingText.NotesOf(search, _kit!.Names)])
            : Tr($"There's nothing to move: the active mods are already the ones in the profile {preview.Plan.Profile}."));
    }

    public Task ToggleModAsync(ModPackage mod, bool isOn, Action? givenUp = null) => RunQuicklyAsync(() => ToggleAsync(mod, isOn, givenUp));

    /// <summary>Executa algo que costuma acabar num instante: o andamento só cobre a tela se demorar.</summary>
    private async Task RunQuicklyAsync(Func<Task> action)
    {
        using var over = new CancellationTokenSource();
        IsQuick = true;
        _ = ShowIfSlowAsync(over.Token);
        try
        {
            await action();
        }
        finally
        {
            over.Cancel();
            IsQuick = false;
        }

        async Task ShowIfSlowAsync(CancellationToken cancellation)
        {
            await Task.Delay(QuickLimit, cancellation).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
            if (!cancellation.IsCancellationRequested) IsQuick = false;
        }
    }

    private async Task ToggleAsync(ModPackage mod, bool isOn, Action? givenUp)
    {
        SwitchPreview? ready = null;
        var isAsking = false;
        var writing = isOn ? Tr("Turning the mod on…") : Tr("Turning the mod off…");
        await RunAsync(Tr("Checking what changes…"), async cancellation =>
        {
            var preview = await _kit!.PlanToggleAsync(mod, isOn, cancellation);
            if (preview.Plan.Steps.Count == 0)
            {
                // A pasta mudou depois que a lista foi lida.
                Refresh();
                if (Page is not null) await Page.ShowAsync();
                Tell(isOn ? Tr($"{mod.Label} is already on.") : Tr($"{mod.Label} is already off."));
                return;
            }
            if (!preview.NeedsConfirmation)
            {
                ready = preview;
                return;
            }
            Confirm(preview, writing, DoneText(preview), givenUp: givenUp);
            isAsking = true;
        });
        if (ready is not null && await WriteGameAsync(writing, () => _kit!.SwitchAsync(ready), ShowFolderAsItIsAsync))
        {
            _readsStatusLater = true;
            try
            {
                await FinishAsync(DoneText(ready));
            }
            finally
            {
                _readsStatusLater = false;
            }
            return;
        }
        if (!isAsking) givenUp?.Invoke();

        string DoneText(SwitchPreview preview)
        {
            var done = ToggleText.Done(preview.Plan.Mods, _kit!.Names);
            return isOn ? Tr($"{done}. To go back, turn it off on the Mods screen, or use Undo on the Profiles screen.") : Tr($"{done}. To go back, turn it on again on the Mods screen, or use Undo on the Profiles screen.");
        }
    }

    public Task UndoMergeAsync(ModPackage package) => RunAsync(Tr("Checking what changes…"), async cancellation =>
    {
        var preview = await _kit!.PlanUnmergeAsync(package, cancellation);
        if (preview.Plan.Steps.Count == 0)
        {
            // A pasta mudou depois que a lista foi lida.
            Refresh();
            if (Page is not null) await Page.ShowAsync();
            Tell(Tr($"The merge of {package.Label} is already undone."));
            return;
        }
        Confirm(preview, Tr("Undoing the merge…"), Tr($"{UnmergeText.Done(preview, _kit.Names)}. To go back, use Undo on the Profiles screen."));
    });

    public Task DeleteModAsync(ModPackage mod) => AskToDeleteAsync(mod, backupFolder: null);

    /// <param name="backupFolder">Onde guardar uma cópia antes; nula para não guardar. Se ela não serve, a janela que já estava aberta diz por quê.</param>
    private Task AskToDeleteAsync(ModPackage mod, string? backupFolder) => RunAsync(Tr("Checking what changes…"), async cancellation =>
    {
        var preview = await _kit!.PlanDeleteAsync(mod, backupFolder, cancellation);
        Notice = null;
        DeleteDialog = new DeleteViewModel(preview, new GameLayout(_kit.GameFolder), ConfirmAsync, TurnOffAsync, ChooseBackupAsync, () => AskToDeleteAsync(mod, backupFolder: null), () => DeleteDialog = null);

        Task TurnOffAsync()
        {
            DeleteDialog = null;
            return ToggleModAsync(mod, isOn: false);
        }

        async Task ChooseBackupAsync()
        {
            Notice = null;
            if (await _platform.PickFolderAsync(Tr("Choose where to save the copy of the mod")) is { } folder) await AskToDeleteAsync(mod, folder);
            else Tell(Tr("No folder was chosen: for now, no copy will be saved."));
        }

        async Task ConfirmAsync()
        {
            IReadOnlyList<string> left = [];
            if (!await WriteGameAsync(Tr("Deleting the mod…"), async () => left = await _kit!.DeleteAsync(preview.Plan), ShowFolderAsItIsAsync)) return;
            await FinishAsync(Deleted(preview.Plan, left));
        }
    });

    private static string Deleted(DeletePlan plan, IReadOnlyList<string> left)
    {
        var text = new List<string> { Tr($"{plan.Label} was deleted.") };
        if (plan.BackupDirectory is { } backup) text.Add(Tr($"The copy is in {backup}."));
        if (left.Count > 0)
        {
            text.Add(Plural(left.Count, "Couldn't delete {1}, which is in use. The game doesn't read it; delete it by hand, if you want.",
                "Couldn't delete {0} files, which are in use: {1}. The game doesn't read them; delete them by hand, if you want.", string.Join(", ", left)));
        }
        return string.Join(' ', text);
    }

    public Task UndoSwitchAsync() => RunAsync(Tr("Checking what there is to undo…"), async cancellation =>
    {
        var preview = await _kit!.PlanSwitchBackAsync(cancellation);
        var isSwitch = preview.Plan is { IsToggle: false, IsFolders: false };
        Confirm(
            preview,
            isSwitch ? Tr("Undoing the switch…") : Tr("Undoing the change…"),
            isSwitch ? Tr("The switch was undone: the mods are as they were before it.") : Tr("The change was undone: the mods are as they were before it."),
            () =>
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
            if (!await RunAsync(Tr("Saving the profile…"), async cancellation => name = (await _kit!.SaveProfileAsync(name, replace: false, cancellation)).Name)) return false;
            // Se o usuário desistir da troca, a tela Perfis já mostra o perfil novo.
            ProfilesChanged();
            if (Page is ProfilesViewModel page) await page.ShowAsync();
            else await PageReadAsync(isRead: true, isAgain: false, profiles: null);
            Tell(Tr($"The current set is saved in the profile {name}."));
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
        await RunAsync(Tr("Reading the installed mods…"), cancellation => _kit!.ScanAsync(true, cancellation));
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
        await RunAsync(Tr("Reading the installed mods…"), cancellation => _kit!.ScanAsync(true, cancellation));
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

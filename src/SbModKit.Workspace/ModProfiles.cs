using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Merge;

namespace SbModKit.Workspace;

/// <summary>Um perfil guardado e o que trocar para ele faria agora.</summary>
/// <param name="Plan">Nulo se não dá para trocar para ele; o motivo está em <paramref name="Problem"/>.</param>
public sealed record ProfileState(ModProfile Profile, SwitchPlan? Plan, string? Problem = null)
{
    /// <summary><c>~mods</c> está exatamente como o perfil foi guardado.</summary>
    public bool IsCurrent => Plan?.IsCurrent == true;

    /// <summary>Nada a mover, mas falta um mod do perfil, ou um deles foi atualizado.</summary>
    public bool IsCurrentWithChanges => Plan is { Steps.Count: 0, IsCurrent: false };
}

/// <summary>A última mudança dos mods ligados que não foi desfeita: uma troca de perfil, ou mods ligados e desligados à parte.</summary>
/// <param name="Problem">Por que ela não pode ser desfeita; nulo se pode.</param>
public sealed record LastSwitch(string Path, SwitchRecord Record, string? Problem);

/// <param name="ModsOn">Quantos mods em pak estão ligados em <c>~mods</c>.</param>
/// <param name="Unreadable">O motivo de cada arquivo da pasta dos perfis que não pôde ser lido.</param>
/// <param name="Interruption">Algo foi interrompido no meio e precisa ser desfeito antes de qualquer troca; nulo se não.</param>
public sealed record ProfileOverview(IReadOnlyList<ProfileState> Profiles, int ModsOn, LastSwitch? LastSwitch, IReadOnlyList<string> Unreadable, string? Interruption)
{
    /// <summary>Quantos mods em pak há na instalação, ligados ou não.</summary>
    public int ModsTotal { get; init; }

    /// <summary>
    /// Os mods de <c>~mods_disabled</c> sem <c>.disabled</c> no nome. O jogo procura <c>.pak</c> em todas as subpastas de
    /// <c>Paks</c> e provavelmente ainda os carrega, qualquer que seja o perfil.
    /// </summary>
    public IReadOnlyList<string> StillLoaded { get; init; } = [];

    /// <summary>O conjunto ligado é o de um perfil, mas faltam mods dele ou alguns foram atualizados.</summary>
    public bool IsAlmostSaved => !IsSaved && Profiles.Any(p => p.IsCurrentWithChanges);

    /// <summary>O conjunto ligado agora está guardado em algum perfil.</summary>
    public bool IsSaved => Profiles.Any(p => p.IsCurrent);

    /// <summary>O perfil do conjunto ligado agora, ou o que só tem diferenças para ele; nulo se nenhum.</summary>
    public ProfileState? InUse => Profiles.FirstOrDefault(p => p.IsCurrent) ?? Profiles.FirstOrDefault(p => p.IsCurrentWithChanges);
}

/// <param name="Archives">Arquivos compactados com o nome do mod, em <c>~mods</c> ou <c>~mods_disabled</c>. A troca não os extrai.</param>
public sealed record MissingMod(string Mod, IReadOnlyList<string> Archives);

/// <summary>Uma troca de perfil, mods que o usuário liga ou desliga, ou o desfazer de uma dessas mudanças, antes da confirmação.</summary>
public sealed record SwitchPreview(SwitchPlan Plan)
{
    /// <summary>Os mods do perfil que faltam no jogo. Depois de procurar nos downloads, só os que não foram achados.</summary>
    public IReadOnlyList<MissingMod> Missing { get; init; } = [];

    /// <summary>O que se achou nos downloads; nulo se o usuário não mandou procurar, ou se não faltava nada.</summary>
    public MissingSearch? Search { get; init; }

    /// <summary>O conjunto de agora está guardado em algum perfil: dá para voltar a ele quando quiser.</summary>
    public bool IsSaved { get; init; } = true;

    /// <summary>Ao ligar e desligar mods ou mudar as pastas deles, o que o usuário deve saber antes de confirmar.</summary>
    public IReadOnlyList<string> Notes { get; init; } = [];

    /// <summary>Ao ligar ou desligar, um dos mods e outro que o jogo carrega trazem o mesmo arquivo com outro conteúdo.</summary>
    public bool HasConflict { get; init; }

    /// <summary>
    /// Ligar ou desligar mods muda algo além deles, e o usuário precisa ver o plano antes. Sem isso, quem mexeu na chave já
    /// disse tudo, e a mudança pode ser feita na hora.
    /// </summary>
    public bool NeedsConfirmation => Notes.Count > 0 || HasConflict;

    /// <summary>Ao mudar o nome de um mod, o nome com que ele vai aparecer.</summary>
    public string? NewName { get; init; }

    /// <summary>Ao desfazer a junção de um pacote, o ID dele.</summary>
    public string? Unmerged { get; init; }

    /// <summary>Ao desfazer, o registro da mudança.</summary>
    public string? Record { get; init; }
}

/// <summary>
/// Os mods ligados, para a linha de comando e a interface: guardar o conjunto num perfil, ver o que cada troca faria, trocar,
/// ligar e desligar mods avulsos, dar às pastas o nome deles e desfazer. Todo plano é feito com a pasta lida na hora.
/// </summary>
/// <param name="scan">Todos os mods da instalação; com verdadeiro, lidos de novo.</param>
/// <param name="advisor">O que avisar antes de ligar e desligar mods; nulo para não avisar nada.</param>
/// <param name="setName">Guarda o nome dado a um mod, pelo do arquivo, ou o tira, se é nulo. Só é usado ao mudar a pasta junto.</param>
/// <param name="findElsewhere">Onde mais há uma cópia de um mod que não está na instalação, numa frase inteira; nulo se não se sabe.</param>
/// <param name="given">Os nomes que o usuário deu, que valem também para um pacote que não está mais na instalação.</param>
/// <param name="search">Procura nos downloads os mods que faltam num perfil e extrai os achados.</param>
/// <param name="forget">Apaga do cache o que foi extraído para um plano que já foi executado.</param>
public sealed class ModProfiles(
    GameLayout game, Installer installer, ProfileStore store, Func<bool, CancellationToken, Task<IReadOnlyList<ModPackage>>> scan, ToggleAdvisor? advisor = null, Action<string, string?>? setName = null,
    Func<PackageInput, string?>? findElsewhere = null, Func<GivenNames>? given = null,
    Func<IReadOnlyList<ProfileMod>, CancellationToken, Task<MissingSearch>>? search = null, Action<SwitchPlan>? forget = null)
{
    /// <param name="refresh">Lê de novo a pasta do jogo.</param>
    public async Task<ProfileOverview> ViewAsync(bool refresh = false, CancellationToken cancellation = default)
    {
        var mods = await scan(refresh, cancellation);
        var unreadable = new List<string>();
        var interruption = installer.FindInterruption();
        var states = new List<ProfileState>();
        foreach (var profile in store.All(unreadable))
        {
            cancellation.ThrowIfCancellationRequested();
            states.Add(interruption is null ? StateOf(profile, mods) : new ProfileState(profile, Plan: null));
        }
        return new ProfileOverview(states, mods.Count(m => m.IsMergeable && m.Enabled), CanReadSwitches() ? FindLastSwitch() : null, unreadable, interruption)
        {
            ModsTotal = mods.Count(m => m.IsMergeable),
            StillLoaded = [.. mods.Where(m => m.IsStillLoaded).Select(m => m.Id)],
        };

        // O motivo de um registro ilegível já está em Interruption.
        bool CanReadSwitches()
        {
            try
            {
                installer.Switches();
                return true;
            }
            catch (InstallException)
            {
                return false;
            }
        }
    }

    /// <summary>O nome, como está guardado, do perfil que já usa este nome; nulo se ele está livre.</summary>
    public string? FindName(string name) => store.FindName(name);

    /// <summary>Guarda os mods ligados agora.</summary>
    /// <param name="replace">Passa por cima de um perfil com o mesmo nome.</param>
    public async Task<ModProfile> SaveAsync(string name, bool replace = false, CancellationToken cancellation = default)
    {
        var profile = installer.Capture(name, await scan(true, cancellation));
        store.Save(profile, replace);
        return profile;
    }

    /// <returns>O nome como ficou.</returns>
    public string Rename(string name, string newName) => store.Rename(name, newName);

    /// <summary>Apaga só o perfil; os mods ficam onde estão.</summary>
    /// <returns>O nome do perfil, como estava guardado.</returns>
    public string Delete(string name) => store.Delete(name);

    /// <summary>O que trocar para o perfil faria. Não toca em nada.</summary>
    /// <param name="searchDownloads">Procura na pasta de downloads os mods do perfil que faltam no jogo e põe os achados na troca.</param>
    public async Task<SwitchPreview> PlanAsync(string name, CancellationToken cancellation = default, bool searchDownloads = false)
    {
        var profile = store.Get(name);
        var mods = await scan(true, cancellation);
        var plan = installer.PlanSwitch(profile, mods);
        MissingSearch? found = null;
        if (searchDownloads && search is not null && plan.Missing.Count > 0)
        {
            found = await search([.. profile.Mods.Where(m => m.IsOn && plan.Missing.Contains(m.Id))], cancellation);
            plan = installer.PlanSwitch(profile, mods, found.Found);
        }
        return new SwitchPreview(plan)
        {
            Search = found,
            Missing = [.. plan.Missing.Select(m => new MissingMod(m, [.. Rebaser.ZippedCopies(game, ModReference.NameOf(m))]))],
            IsSaved = plan.IsCurrent || store.All().Any(p => StateOf(p, mods).IsCurrent),
        };
    }

    /// <summary>O que ligar e desligar estes mods faria, com os avisos. Não toca em nada.</summary>
    /// <exception cref="InstallException">Um deles não é um pak de <c>~mods</c>, mudou de lugar, ou há outro no lugar dele.</exception>
    public async Task<SwitchPreview> PlanToggleAsync(IReadOnlyList<ModToggle> toggles, CancellationToken cancellation = default)
    {
        var mods = await scan(true, cancellation);
        var plan = installer.PlanToggle([.. toggles.Select(t => t with { Mod = Now(t.Mod, mods) })]);
        var advice = await AdviseAsync(plan, mods, cancellation);
        return new SwitchPreview(plan) { Notes = advice.Notes, HasConflict = advice.HasConflict };
    }

    /// <summary>
    /// O que desfazer a junção de um pacote faria, com os avisos: ele é desligado, e os mods de que foi feito são ligados,
    /// numa mudança só. Não depende da instalação do pacote: ele pode ter sido gerado e instalado de novo, e os mods podem ter
    /// mudado de pasta. Não toca em nada.
    /// </summary>
    /// <exception cref="InstallException">
    /// O mod não é resultado de uma junção, nenhum dos mods dele está na instalação, ou há outro arquivo no lugar de um deles.
    /// </exception>
    public async Task<SwitchPreview> PlanUnmergeAsync(ModPackage package, CancellationToken cancellation = default)
    {
        var mods = await scan(true, cancellation);
        package = Now(package, mods);
        if (package.GeneratedAs != PackageKind.Merge) throw new InstallException(Tr($"{package.Label} isn't the result of a merge made here."));
        var sources = PackageSource.Find(package, mods);
        IReadOnlyList<string> notes = [.. UnmergeText.NotesOf(sources, new ModNames(mods.OrderByDescending(m => m.Enabled), given?.Invoke()), FindElsewhere)];
        if (sources.All(s => s.Mod is null)) throw UnmergeText.NothingToRestore(package, notes);
        var plan = installer.PlanToggle([new ModToggle(package, IsOn: false), .. sources.Where(s => s.Mod is not null).Select(s => new ModToggle(s.Mod!, IsOn: true))]);
        return new SwitchPreview(plan) { Unmerged = package.Id, Notes = [.. notes, .. (await AdviseAsync(plan, mods, cancellation)).Notes] };
    }

    /// <summary>O mod como está agora. A tela pode tê-lo lido antes; se ele não está mais lá, o plano diz isso.</summary>
    internal static ModPackage Now(ModPackage mod, IReadOnlyList<ModPackage> mods) => mods.FirstOrDefault(m => m.Files.Intersect(mod.Files, StringComparer.OrdinalIgnoreCase).Any()) ?? mod;

    private async Task<ToggleAdvice> AdviseAsync(SwitchPlan plan, IReadOnlyList<ModPackage> mods, CancellationToken cancellation) =>
        advisor is null || plan.Steps.Count == 0 ? new ToggleAdvice([], HasConflict: false) : await advisor.AdviseAsync(plan, mods, cancellation);

    /// <summary>Uma cópia compactada na própria pasta de mods, como a que a instalação faz se o usuário escolheu zip, ou uma fora dela.</summary>
    private string? FindElsewhere(PackageInput input) => Rebaser.ZippedCopies(game, ModReference.NameOf(input.Mod)).FirstOrDefault() is { } zip
        ? Tr($"It's compressed in {Path.GetRelativePath(game.Paks, zip)}: extract it first. If installing the package is what compressed it, undoing the installation brings it back by itself.")
        : findElsewhere?.Invoke(input);

    /// <summary>O que dar à pasta de cada mod o nome dele faria, com os avisos. Não toca em nada.</summary>
    public async Task<SwitchPreview> PlanFoldersAsync(CancellationToken cancellation = default)
    {
        var mods = await scan(true, cancellation);
        var plan = installer.PlanFolders(mods);
        return new SwitchPreview(plan) { Notes = ToggleAdvisor.FindFolderNotes(game, plan, mods) };
    }

    /// <summary>O que mudar o nome de um mod faria com a pasta dele, com os avisos. Não toca em nada.</summary>
    /// <param name="names">Todos os nomes dados, já com a mudança.</param>
    public async Task<SwitchPreview> PlanRenameAsync(NameChange rename, GivenNames names, CancellationToken cancellation = default)
    {
        var mods = names.ApplyTo(await scan(true, cancellation));
        var plan = installer.PlanFolders(mods, rename);
        return new SwitchPreview(plan)
        {
            Notes = ToggleAdvisor.FindFolderNotes(game, plan, mods),
            NewName = mods.FirstOrDefault(m => m.Name.Equals(rename.File, StringComparison.OrdinalIgnoreCase))?.Title,
        };
    }

    /// <summary>O que desfazer a última mudança faria. Não toca em nada.</summary>
    /// <exception cref="InstallException">Não há o que desfazer, ou os mods mudaram de lugar depois.</exception>
    public SwitchPreview PlanUndo()
    {
        var path = installer.LastSwitch()?.Path ?? throw new InstallException(Tr("There's no profile switch to undo, and no mod was turned on or off here."));
        return new SwitchPreview(installer.PlanSwitchBack(path)) { Record = path };
    }

    /// <summary>Executa um plano que o usuário viu e confirmou. Escreve na pasta do jogo.</summary>
    /// <param name="confirmation">O código do plano.</param>
    public void Execute(SwitchPreview preview, string confirmation)
    {
        var rename = confirmation == preview.Plan.Code ? preview.Plan.Rename : null;
        // O nome antes da pasta: se ele não puder ser guardado, nada se moveu.
        if (rename is not null) setName?.Invoke(rename.File, rename.To);
        try
        {
            if (preview.Record is { } record) installer.SwitchBack(record, confirmation);
            else installer.Switch(preview.Plan, confirmation);
            if (preview.Search is not null) forget?.Invoke(preview.Plan);
        }
        catch (InstallException) when (rename is not null)
        {
            setName?.Invoke(rename.File, rename.From);
            throw;
        }
    }

    private ProfileState StateOf(ModProfile profile, IReadOnlyList<ModPackage> mods)
    {
        try
        {
            return new ProfileState(profile, installer.PlanSwitch(profile, mods));
        }
        catch (InstallException e)
        {
            // Um perfil que não pode ser usado agora não esconde os outros.
            return new ProfileState(profile, Plan: null, e.Message);
        }
    }

    private LastSwitch? FindLastSwitch()
    {
        if (installer.LastSwitch() is not var (path, record)) return null;
        try
        {
            installer.PlanSwitchBack(path, readsArchives: false);
            return new LastSwitch(path, record, Problem: null);
        }
        catch (InstallException e)
        {
            return new LastSwitch(path, record, e.Message);
        }
    }
}

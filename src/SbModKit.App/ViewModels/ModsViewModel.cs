using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SbModKit.App.Services;
using SbModKit.Core.Domain;
using SbModKit.Install;

namespace SbModKit.App.ViewModels;

/// <summary>Inventário da instalação, com o que cada mod muda ao lado.</summary>
public sealed partial class ModsViewModel(IShell shell, IModKit kit) : PageViewModel(shell, kit)
{
    private List<ModItem> _all = [];

    public override string Title => Tr("Mods");

    public IReadOnlyList<string> Filters => [Tr("All"), Tr("Change tables or shows"), Tr("With files in common"), Tr("No effect now"), Tr("With warnings"), Tr("Off##filter")];

    /// <summary>
    /// A aba da lista: 0 mostra os mods em pak de <c>~mods</c>; 1, os Blueprints de <c>LogicMods</c>; e 2, os scripts do
    /// UE4SS, os plugins do CPS e as DLLs.
    /// </summary>
    [ObservableProperty]
    public partial int Tab { get; set; }

    /// <summary>O nome de cada aba, com quantos mods dela passam pela busca e pelo filtro: o que se procura pode estar em outra.</summary>
    [ObservableProperty]
    public partial string PaksTab { get; set; } = "";

    [ObservableProperty]
    public partial string LogicModsTab { get; set; } = "";

    [ObservableProperty]
    public partial string ScriptsTab { get; set; } = "";

    [ObservableProperty]
    public partial int Filter { get; set; }

    [ObservableProperty]
    public partial string Query { get; set; } = "";

    public ObservableCollection<ModItem> Items { get; } = [];

    [ObservableProperty]
    public partial ModItem? Selected { get; set; }

    /// <summary>O mod aberto. Continua na tela quando um filtro o tira da lista, para não perder o que foi desligado nele.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Shortcuts))]
    public partial ModDetailViewModel? Detail { get; set; }

    public override IReadOnlyList<Shortcut> Shortcuts => Detail is null ? base.Shortcuts : [new("F2", Tr("Rename"), RenameCommand), .. base.Shortcuts];

    /// <summary>Abre o campo do nome do mod aberto. Com ele já aberto, o que foi digitado continua.</summary>
    [RelayCommand]
    private void Rename()
    {
        if (Detail is { Rename: { IsOpen: false } rename }) rename.StartCommand.Execute(null);
    }

    [ObservableProperty]
    public partial string Summary { get; set; } = "";

    /// <summary>Quantos mods estão numa pasta com outro nome; nulo se nenhum.</summary>
    [ObservableProperty]
    public partial string? FoldersText { get; set; }

    protected override Task<bool> LoadAsync(bool refresh) => Shell.RunAsync(Tr("Reading the installed mods…"), async cancellation =>
    {
        var inventory = await Kit.ScanAsync(refresh, cancellation);
        Shell.ForgetInstalled(inventory.Mods);
        var overlaps = inventory.Overlaps();
        var shared = overlaps.SelectMany(o => o.ProvidedBy).CountBy(m => m.Id).ToDictionary();
        var losses = LoadOrder.LossesOf(overlaps);
        var warnings = inventory.Warnings.ToLookup(w => Path.ChangeExtension(w.Subject, null), w => w.Message.ToString(), StringComparer.OrdinalIgnoreCase);
        var keys = inventory.KeyClashes()
            .SelectMany(c => c.Mods.Select(m => (m.Id, Text: KeyText(c.Key, [.. c.Mods.Where(o => o.Id != m.Id).Select(o => o.Label)]))))
            .ToLookup(x => x.Id, x => x.Text);
        _all =
        [
            .. Shell.LooseMods.Select(m => new ModItem(m).Among(inventory.Mods, Kit.Names)),
            .. inventory.Mods.OrderBy(m => m.Title, StringComparer.OrdinalIgnoreCase).ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase).Select(m => (m.Enabled
                ? new ModItem(m, shared.GetValueOrDefault(m.Id), [.. warnings[m.Id]], losses.GetValueOrDefault(m.Id)) { SharedKeys = [.. keys[m.Id]] }
                : new ModItem(m, 0, [.. warnings[m.Id]])).Among(inventory.Mods, Kit.Names)),
        ];
        var sharing = _all.Count(m => m.SharedFiles > 0);
        var idle = _all.Count(m => m.HasNoEffect);
        Summary = string.Join("; ", new[]
        {
            Plural(inventory.Mods.Count, "{0} mod", "{0} mods"),
            sharing == 0 ? null : Plural(sharing, "{0} shares files with another one", "{0} share files with others"),
            idle == 0 ? null : Plural(idle, "{0} has no effect now", "{0} have no effect now"),
        }.OfType<string>());
        var misplaced = inventory.Mods.Count(Installer.IsInOtherFolder);
        FoldersText = misplaced == 0 ? null : Plural(misplaced, "{0} mod is in a folder with a different name.", "{0} mods are in folders with a different name.");
        if (Detail is { } open)
        {
            // Uma instalação pode ter mudado o mod de pasta, sem mudar o que há nele.
            var now = _all.Where(i => i.Mod.Fingerprint == open.Item.Mod.Fingerprint).OrderByDescending(i => i.Mod.Id == open.Item.Mod.Id).FirstOrDefault();
            if (now is null) Open(null);
            else if (open.Language != Language.Current) await TranslateAsync(open, now, cancellation);
            else
            {
                open.Item = now;
                // Uma instalação põe o pacote na pasta de saída, e ela pode ter sido trocada por outra.
                open.CheckClash();
            }
        }
        Apply();
    });

    partial void OnQueryChanged(string value) => Apply();

    partial void OnFilterChanged(int value) => Apply();

    partial void OnTabChanged(int value) => Apply();

    private void Apply()
    {
        var tabs = _all.Where(Matches).ToLookup(TabOf);
        PaksTab = Tr($"Mods ({tabs[0].Count()})");
        LogicModsTab = Tr($"Logical Mods ({tabs[1].Count()})");
        ScriptsTab = Tr($"Scripts and plugins ({tabs[2].Count()})");
        Items.Clear();
        foreach (var item in tabs[Tab]) Items.Add(item);
        Selected = Items.FirstOrDefault(i => i == Detail?.Item);
    }

    /// <summary>"F9 também é usada pelo Azul, que está ligado."</summary>
    private static string KeyText(ScriptKey key, IReadOnlyList<string> mods) =>
        Plural(mods.Count, "{1} is also used by {2}, which is on.", "{1} is also used by {2}, which are on.", key.Text, ListOf(mods));

    private static int TabOf(ModItem item) => item.Mod.IsMergeable ? 0 : item.Mod.Kind == ModKind.LogicMod ? 1 : 2;

    private bool Matches(ModItem item) =>
        item.Matches(Query.Trim())
        && Filter switch { 1 => item.HasValues, 2 => item.SharedFiles > 0, 3 => item.HasNoEffect, 4 => item.HasWarnings, 5 => item.IsTurnedOff, _ => true };

    partial void OnSelectedChanged(ModItem? value)
    {
        if (value is not null && value != Detail?.Item) Open(value);
    }

    private void Open(ModItem? item)
    {
        Detail?.Stop();
        Detail = item is null ? null : new ModDetailViewModel(Shell, Kit, item);
        _ = Detail?.LoadAsync();
    }

    /// <summary>O idioma mudou: o mod aberto é lido de novo, e a edição que estava em andamento continua nele.</summary>
    private async Task TranslateAsync(ModDetailViewModel open, ModItem item, CancellationToken cancellation)
    {
        var detail = new ModDetailViewModel(Shell, Kit, item);
        using var registration = cancellation.Register(detail.Stop);
        await detail.LoadAsync();
        // Se o usuário cancelou, fica na tela o que estava, com a edição; a próxima leitura tenta de novo.
        cancellation.ThrowIfCancellationRequested();
        detail.ContinueFrom(open);
        open.Stop();
        Detail = detail;
    }

    /// <summary>Dá à pasta de cada mod o nome dele, depois de o usuário ver o plano e confirmar.</summary>
    [RelayCommand]
    private Task NameFoldersAsync() => Shell.NameFoldersAsync();

    /// <summary>Abre um mod que não está instalado.</summary>
    [RelayCommand]
    private async Task OpenFileAsync()
    {
        if (await Shell.OpenModAsync() is { } mod) await SelectAsync(mod);
    }

    /// <summary>Escolhe um mod da lista, instalado ou não, e mostra o que ele muda.</summary>
    public async Task SelectAsync(ModPackage mod)
    {
        Query = "";
        Filter = 0;
        await ShowAsync();
        // Um aberto de um arquivo que já está no jogo com o mesmo conteúdo dá lugar ao instalado.
        var item = _all.FirstOrDefault(i => ModItem.KeyOf(i.Mod) == ModItem.KeyOf(mod))
            ?? _all.Where(i => i.Mod.Fingerprint == mod.Fingerprint).OrderByDescending(i => i.Mod.Enabled).FirstOrDefault();
        if (item is not null) Tab = TabOf(item);
        Selected = item;
    }
}

namespace SbModKit.Core.Domain;

/// <summary>As frases sobre os downloads que a linha de comando e a janela dizem igual.</summary>
public static class DownloadText
{
    /// <summary>"7 mods em pak, 1 plugin do CPS"; vazio se não há nenhum mod.</summary>
    public static string ContentsOf(InspectedDownload download) =>
        string.Join(", ", download.Mods.GroupBy(m => m.Mod.Kind is ModKind.LogicMod or ModKind.Ue4ssLua or ModKind.CpsPlugin or ModKind.DllProxy ? m.Mod.Kind : ModKind.Zen).Select(g => CountOf(g.Key, g.Count())));

    /// <summary>"mod em pak", "plugin do CPS".</summary>
    public static string KindOf(ModKind kind) => kind switch
    {
        ModKind.LogicMod => Tr("LogicMods Blueprint"),
        ModKind.Ue4ssLua => Tr("UE4SS mod"),
        ModKind.CpsPlugin => Tr("CPS plugin"),
        ModKind.DllProxy => Tr("loader DLL"),
        _ => Tr("pak mod"),
    };

    /// <summary>"mods em pak vão em SB\Content\Paks\~mods".</summary>
    public static string DestinationOf(ModKind kind) => kind switch
    {
        ModKind.LogicMod => Tr("LogicMods Blueprints go in SB\\Content\\Paks\\LogicMods"),
        ModKind.Ue4ssLua => Tr("UE4SS mods go in SB\\Binaries\\Win64\\ue4ss\\Mods"),
        ModKind.CpsPlugin => Tr("CPS plugins go in SB\\Binaries\\Win64\\CPS\\Plugins"),
        ModKind.DllProxy => Tr("loader DLLs go in SB\\Binaries\\Win64"),
        _ => Tr("pak mods go in SB\\Content\\Paks\\~mods"),
    };

    public static string StateOf(InstallState state) => state switch
    {
        InstallState.Installed => Tr("installed"),
        InstallState.Disabled => Tr("installed, but off"),
        InstallState.Different => Tr("installed with other content"),
        InstallState.OtherSettings => Tr("installed, with other settings"),
        _ => Tr("not installed"),
    };

    /// <summary>A situação do download inteiro: "instalado", "nenhum instalado", "2 de 7 instalados"; vazio se não há nenhum mod.</summary>
    public static string StateOf(InspectedDownload download)
    {
        var total = download.Mods.Count;
        if (total == 0) return "";
        if (total == 1) return StateOf(download.Mods[0].State);
        var installed = download.Mods.Count(m => m.IsInstalled);
        var off = download.Mods.Count(m => m.State == InstallState.Disabled);
        var different = download.Mods.Count(m => m.State == InstallState.Different);
        var settings = download.Mods.Count(m => m.State == InstallState.OtherSettings);
        if (installed + different == 0) return Tr("none installed");
        var parts = new List<string>();
        if (installed == total) parts.Add(off == total ? Tr("all installed, but off") : Tr("all installed"));
        else if (installed > 0) parts.Add(Plural(installed, "{0} of {1} installed", "{0} of {1} installed", total));
        if (off > 0 && off < total) parts.Add(Plural(off, "{0} off", "{0} off"));
        if (settings > 0) parts.Add(Tr($"{settings} with other settings"));
        if (different > 0) parts.Add(Plural(different, "{0} installed with other content", "{0} installed with other content"));
        return string.Join(", ", parts);
    }

    /// <summary>"A_P", "A_P e B_P", "A_P, B_P (×6) e mais 3": os de mesmo nome, em pastas diferentes, contam como um.</summary>
    /// <param name="samePage">São todos do mesmo download: o nome da página não diz qual é qual, e só o dos arquivos aparece.</param>
    public static string NamesOf(IReadOnlyList<SharedFiles> shared, bool samePage = false, int limit = 3)
    {
        var names = shared.GroupBy(s => samePage ? s.Mod.Name : s.Mod.Label, StringComparer.OrdinalIgnoreCase).Select(g => g.Count() == 1 ? g.Key : $"{g.Key} (×{g.Count()})").ToList();
        return names.Count > limit ? Tr($"{string.Join(", ", names.Take(limit))} and {names.Count - limit} more") : ListOf(names);
    }

    /// <summary>"340 KB", "1,2 MB".</summary>
    public static string SizeOf(long bytes)
    {
        if (bytes < 1000) return Plural((int)bytes, "{0} byte", "{0} bytes");
        string[] units = ["KB", "MB", "GB"];
        var value = bytes / 1024.0;
        var unit = 0;
        while (value >= 1000 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return value.ToString(value >= 100 ? "0" : "0.#", Language.Current.Culture) + " " + units[unit];
    }

    private static string CountOf(ModKind kind, int count) => kind switch
    {
        ModKind.LogicMod => Plural(count, "{0} LogicMods Blueprint", "{0} LogicMods Blueprints"),
        ModKind.Ue4ssLua => Plural(count, "{0} UE4SS mod", "{0} UE4SS mods"),
        ModKind.CpsPlugin => Plural(count, "{0} CPS plugin", "{0} CPS plugins"),
        ModKind.DllProxy => Plural(count, "{0} loader DLL", "{0} loader DLLs"),
        _ => Plural(count, "{0} pak mod", "{0} pak mods"),
    };
}

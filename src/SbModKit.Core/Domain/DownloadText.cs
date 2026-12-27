using System.Globalization;

namespace SbModKit.Core.Domain;

/// <summary>As frases sobre os downloads que a linha de comando e a janela dizem igual.</summary>
public static class DownloadText
{
    /// <summary>"7 mods em pak, 1 plugin do CPS"; vazio se não há nenhum mod.</summary>
    public static string ContentsOf(InspectedDownload download) =>
        string.Join(", ", download.Mods.GroupBy(m => NameOf(m.Mod.Kind)).Select(g => $"{g.Count()} {(g.Count() == 1 ? g.Key.One : g.Key.Many)}"));

    /// <summary>"mod em pak", "plugin do CPS".</summary>
    public static string KindOf(ModKind kind) => NameOf(kind).One;

    /// <summary>"mods em pak vão em SB\Content\Paks\~mods".</summary>
    public static string DestinationOf(ModKind kind) => $"{NameOf(kind).Many} vão em {kind switch
    {
        ModKind.LogicMod => @"SB\Content\Paks\LogicMods",
        ModKind.Ue4ssLua => @"SB\Binaries\Win64\ue4ss\Mods",
        ModKind.CpsPlugin => @"SB\Binaries\Win64\CPS\Plugins",
        ModKind.DllProxy => @"SB\Binaries\Win64",
        _ => @"SB\Content\Paks\~mods",
    }}";

    public static string StateOf(InstallState state) => state switch
    {
        InstallState.Installed => "instalado",
        InstallState.Disabled => "instalado, mas desligado",
        InstallState.Different => "instalado com outro conteúdo",
        InstallState.OtherSettings => "instalado, com outra configuração",
        _ => "não instalado",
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
        if (installed + different == 0) return "nenhum instalado";
        var parts = new List<string>();
        if (installed == total) parts.Add(off == total ? "todos instalados, mas desligados" : "todos instalados");
        else if (installed > 0) parts.Add($"{installed} de {total} {(installed == 1 ? "instalado" : "instalados")}");
        if (off > 0 && off < total) parts.Add(off == 1 ? "1 desligado" : $"{off} desligados");
        if (settings > 0) parts.Add(settings == 1 ? "1 com outra configuração" : $"{settings} com outra configuração");
        if (different > 0) parts.Add(different == 1 ? "1 instalado com outro conteúdo" : $"{different} instalados com outro conteúdo");
        return string.Join(", ", parts);
    }

    /// <summary>"A_P", "A_P e B_P", "A_P, B_P (×6) e mais 3": os de mesmo nome, em pastas diferentes, contam como um.</summary>
    /// <param name="samePage">São todos do mesmo download: o nome da página não diz qual é qual, e só o dos arquivos aparece.</param>
    public static string NamesOf(IReadOnlyList<SharedFiles> shared, bool samePage = false, int limit = 3)
    {
        var names = shared.GroupBy(s => samePage ? s.Mod.Name : s.Mod.Label, StringComparer.OrdinalIgnoreCase).Select(g => g.Count() == 1 ? g.Key : $"{g.Key} (×{g.Count()})").ToList();
        if (names.Count > limit) return $"{string.Join(", ", names.Take(limit))} e mais {names.Count - limit}";
        return names.Count <= 1 ? string.Concat(names) : $"{string.Join(", ", names.Take(names.Count - 1))} e {names[^1]}";
    }

    /// <summary>"340 KB", "1,2 MB".</summary>
    public static string SizeOf(long bytes)
    {
        string[] units = ["bytes", "KB", "MB", "GB"];
        var value = (double)bytes;
        var unit = 0;
        while (value >= 1000 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return value.ToString(unit == 0 || value >= 100 ? "0" : "0.#", CultureInfo.InvariantCulture).Replace('.', ',') + " " + units[unit];
    }

    private static (string One, string Many) NameOf(ModKind kind) => kind switch
    {
        ModKind.LogicMod => ("Blueprint de LogicMods", "Blueprints de LogicMods"),
        ModKind.Ue4ssLua => ("mod do UE4SS", "mods do UE4SS"),
        ModKind.CpsPlugin => ("plugin do CPS", "plugins do CPS"),
        ModKind.DllProxy => ("DLL carregadora", "DLLs carregadoras"),
        _ => ("mod em pak", "mods em pak"),
    };
}
